using System;
using System.Linq;
using System.Reflection;
using BotPlacementSystemClient.Utils;
using Comfort.Common;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;
using Il2CppSystems.Effects;

namespace BotPlacementSystemClient.Patches;

using JsonType;

internal class NonWavesSpawnSystemPatch : ModulePatch
{
    private static NonWavesSpawnScenario _currentScenario;
    private static float? _nextWindowTime;
    private static float _nextSpawnLogTime;
    private static float _nextDespawnCheckTime = 0f;
        
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(NonWavesSpawnScenario), nameof(NonWavesSpawnScenario.Update));
    }

    [PatchPrefix]
    private static bool PatchPrefix(NonWavesSpawnScenario __instance)
    {
        if (__instance == null) return true;
        if (_currentScenario != __instance || !__instance._started)
        {
            _currentScenario = __instance;
            _nextWindowTime = null;
        }

        if (Plugin.DebugLogging && Time.realtimeSinceStartup >= _nextSpawnLogTime)
        {
            _nextSpawnLogTime = Time.realtimeSinceStartup + 30f;
            Plugin.LogSource.LogInfo($"Scav wave update | Started={__instance._started} | Elapsed={__instance._game?.PastTime} | Window={__instance._location?.BotStart}-{__instance._location?.BotStop}s | Active={__instance._isSpawnTime} | Next switch={_nextWindowTime?.ToString("F1") ?? "pending"} | Spawned per player={Utility.BotsSpawnedPerPlayer}");
        }
        if (!__instance._started) return true;

        if (__instance._game.PastTime < (float)__instance._location.BotStart || __instance._game.PastTime > (float)__instance._location.BotStop)
            return false;

        var elapsed = __instance._game.PastTime;
        if (!_nextWindowTime.HasValue || elapsed >= _nextWindowTime.Value)
        {
            __instance._isSpawnTime = !_nextWindowTime.HasValue || !__instance._isSpawnTime;
            var duration = __instance._isSpawnTime
                ? MyExtensions.Random((float)__instance._location.BotSpawnTimeOnMin, (float)__instance._location.BotSpawnTimeOnMax)
                : MyExtensions.Random((float)__instance._location.BotSpawnTimeOffMin, (float)__instance._location.BotSpawnTimeOffMax);
            _nextWindowTime = elapsed + duration;

            if (Plugin.DebugLogging)
                Plugin.LogSource.LogInfo($"Scav wave window | Active={__instance._isSpawnTime} | Elapsed={elapsed:F1}s | Duration={duration:F1}s | Next switch={_nextWindowTime.Value:F1}s");
        }

        if (!__instance._isSpawnTime)
        {
            return false;
        }

        if (__instance._game.PastTime - __instance._lastCheckTime < __instance._botSpawnPeriodCheck)
        {
            return false;
        }
        __instance._lastCheckTime = __instance._game.PastTime;

        var freeSlots = (__instance._botsController._maxCount - Plugin.SoftCap) - __instance._botsController.AliveLoadingDelayedBotsCount;

        if (__instance._maxWasReached)
        {
            if (freeSlots < __instance._location.BotSpawnCountStep)
            {
                return false;
            }
            __instance._botSpawnPeriodCheck = 15f;
            __instance._maxWasReached = false;
        }
        else if (freeSlots <= 0)
        {
            __instance._botSpawnPeriodCheck = Math.Max((float)__instance._location.BotSpawnPeriodCheck, 15f);
            __instance._maxWasReached = __instance._botsController._maxCount - __instance._botsController.AliveAndLoadingBotsCount <= 0;
            return false;
        }
            
        if (Utility.BotsSpawnedPerPlayer >= __instance._botsController.BotLocationModifier.NonWaveSpawnBotsLimitPerPlayerPvE)
        {
            return false;
        }

        if (!Utility.RefreshConnectedPlayers())
        {
            if (Plugin.DebugLogging)
                Plugin.LogSource.LogInfo("Scav spawn waiting for a living human player");
            return false;
        }

        var mapName = Utility.CurrentLocation;
        if (Utility.CurrentMapZones.Count == 0)
        {
            Utility.CurrentMapZones = __instance._botsController.BotSpawner._allBotZones.ToList();
        }

        var botZone = GetValidBotZone(WildSpawnType.assault, 1, __instance._botsController.BotSpawner._allBotZones, mapName, __instance._botsController);
        __instance._botsController.ActivateBotsByWave(new SpawnWave
        {
            BotsCount = 1,
            Time = Time.time,
            Difficulty = __instance._botDifficultiesWights.Random(),
            IsPlayers = MyExtensions.IsTrue100(Plugin.PScavChance),
            Side = EPlayerSide.Savage,
            WildSpawnType = WildSpawnType.assault,
            SpawnAreaName = botZone,
            WithCheckMinMax = false,
            ChanceGroup = 0,
        });
        Utility.BotsSpawnedPerPlayer += 1d / Math.Max(1, Utility.CachedConnectedPlayers.Count);

        if (!(Time.time >= _nextDespawnCheckTime) || !Plugin.DespawnFurthest)
        {
            return false;
        }
            
        _nextDespawnCheckTime = Time.time + Plugin.DespawnTimer;
        var center = GetPlayerCountAndCenter();
        DespawnFurthestBots(__instance._botsController, center);

        return false;
    }
        
    private static void DespawnFurthestBots(BotsController botsController, Vector3 centerOfPlayers)
    {
        var despawnDistance = Plugin.DespawnDistance;

        if (Plugin.DespawnPmcs)
        {
            foreach (var pmc in Utility.CachedPmcs)
            {
                if (pmc == null || !pmc.HealthController.IsAlive) continue;
                if (Vector3.Distance(pmc.Position, centerOfPlayers) >= despawnDistance)
                    AttemptToDespawnBot(botsController, pmc.AIData.BotOwner);
            }
        }

        foreach (var scav in Utility.CachedAssaultBots)
        {
            if (scav == null || !scav.HealthController.IsAlive) continue;
            if (Vector3.Distance(scav.Position, centerOfPlayers) >= despawnDistance)
                AttemptToDespawnBot(botsController, scav.AIData.BotOwner);
        }
    }
        
    private static Vector3 GetPlayerCountAndCenter()
    {
        var centerPoint = Vector3.zero;
        var count = 0;

        foreach (var player in Utility.CachedConnectedPlayers)
        {
            if (player == null || !player.HealthController.IsAlive)
            {
                continue;
            }
                
            centerPoint += player.Position;
            count++;
        }

        return count == 0 ? centerPoint : centerPoint / count;
    }

    private static void AttemptToDespawnBot(BotsController botsController, BotOwner botToDespawn)
    {
        var effectsCommutator = Singleton<Effects>.Instance.EffectsCommutator;
        var gameWorld = Singleton<GameWorld>.Instance;

        if (effectsCommutator is null || gameWorld is null) return;

        var botPlayer = botToDespawn.GetPlayer;
            
        effectsCommutator.StopBleedingForPlayer(botPlayer);
        gameWorld.UnregisterPlayer(botToDespawn);
        gameWorld.UnregisterPlayer(botPlayer);
        botToDespawn.Deactivate();
        botToDespawn.Dispose();
        botsController.BotDied(botToDespawn);
        botsController.DestroyInfo(botPlayer);
        UnityEngine.Object.DestroyImmediate(botToDespawn.gameObject);
        UnityEngine.Object.Destroy(botToDespawn);
    }
        
    private static string GetValidBotZone(WildSpawnType botType, int count, BotZone[] allZones, string location, BotsController _botsController)
    {
        if (Utility.CachedNonSnipeZones == null || Utility.CachedNonSnipeZones.Count == 0)
        {
            Utility.CachedNonSnipeZones = allZones.Where(x => !x.SnipeZone).ToList();
        }
        var botZones = Utility.CachedNonSnipeZones.OrderBy(_ => MyExtensions.Random(0f, 1f)).ToList();

        if (Plugin.EnableHotzones && MyExtensions.IsTrue100(Plugin.HotzoneScavChance) && Utility.MapHotSpots.TryGetValue(location, out var spot))
        {
            var hotSpotZone = spot[UnityEngine.Random.Range(0, spot.Length)];
            return hotSpotZone;
        }
        foreach (var currentZone in botZones)
        {
            if (_botsController.Bots.GetListByZone(currentZone).Count(x => x.IsRole(WildSpawnType.assault)) < Plugin.ZoneScavCap)
            {
                return currentZone.NameZone;
            }
        }

        return "";
    }
}