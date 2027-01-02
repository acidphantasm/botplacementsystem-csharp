using System;
using System.Reflection;
using BotPlacementSystemClient.Utils;
using BotPlacementSystemClient.Spawning;
using BotPlacementSystemServer.Models;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;
// ReSharper disable InconsistentNaming

namespace BotPlacementSystemClient.Patches;

using JsonType;

internal class NonWavesSpawnSystemPatch : ModulePatch
{
    private static NonWavesSpawnScenario _currentScenario;
    private static float? _nextWindowTime;
    private static float _nextSpawnLogTime;
    private static bool _waitingForHuman;

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(NonWavesSpawnScenario), nameof(NonWavesSpawnScenario.Update));
    }

    [PatchPrefix]
    private static bool PatchPrefix(NonWavesSpawnScenario __instance)
    {
        if (LocalRaidStartedPatch.BotsDisabled)
        {
            return false;
        }

        if (LocalRaidStartedPatch.UseVanillaSpawns || BossSpawnScenarioInitPatch.UseVanillaScavWaves)
        {
            return true;
        }

        if (__instance == null)
        {
            return true;
        }

        if (_currentScenario != __instance || !__instance._started)
        {
            _currentScenario = __instance;
            _nextWindowTime = null;
            _waitingForHuman = false;
        }

        if (AbpsConfig.DebugLogging.Value && Time.realtimeSinceStartup >= _nextSpawnLogTime)
        {
            _nextSpawnLogTime = Time.realtimeSinceStartup + 30f;
            Plugin.DebugLog?.LogInfo($"Scav wave update | Started={__instance._started} | Elapsed={__instance._game?.PastTime} | Window={__instance._location?.BotStart}-{__instance._location?.BotStop}s | Active={__instance._isSpawnTime} | Next switch={_nextWindowTime?.ToString("F1") ?? "pending"} | Spawned per player={Utility.BotsSpawnedPerPlayer}");
        }
        if (!__instance._started)
        {
            return true;
        }

        if (HumanRaidRegistration.WaitingForOpeningRoster)
        {
            return false;
        }

        if (__instance._game!.PastTime < __instance._location!.BotStart || __instance._game.PastTime > __instance._location.BotStop)
        {
            return false;
        }

        var elapsed = __instance._game.PastTime;
        if (!_nextWindowTime.HasValue || elapsed >= _nextWindowTime.Value)
        {
            __instance._isSpawnTime = !_nextWindowTime.HasValue || !__instance._isSpawnTime;
            var duration = __instance._isSpawnTime
                ? MyExtensions.Random(__instance._location.BotSpawnTimeOnMin, __instance._location.BotSpawnTimeOnMax)
                : MyExtensions.Random(__instance._location.BotSpawnTimeOffMin, __instance._location.BotSpawnTimeOffMax);
            _nextWindowTime = elapsed + duration;

            Plugin.DebugLog?.LogInfo($"Scav wave window | Active={__instance._isSpawnTime} | Elapsed={elapsed:F1}s | Duration={duration:F1}s | Next switch={_nextWindowTime.Value:F1}s");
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

        var freeSlots = (__instance._botsController._maxCount - Plugin.RaidSettings.SoftCap) - __instance._botsController.AliveLoadingDelayedBotsCount;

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
            __instance._botSpawnPeriodCheck = Math.Max(__instance._location.BotSpawnPeriodCheck, 15f);
            __instance._maxWasReached = __instance._botsController._maxCount - __instance._botsController.AliveAndLoadingBotsCount <= 0;
            return false;
        }

        if (Utility.BotsSpawnedPerPlayer >= __instance._botsController.BotLocationModifier.NonWaveSpawnBotsLimitPerPlayerPvE)
        {
            return false;
        }

        if (!Utility.RefreshConnectedPlayers())
        {
            if (!_waitingForHuman)
            {
                _waitingForHuman = true;
                Plugin.LogSource.LogInfo("Scav spawn waiting for a living human player");
            }

            return false;
        }

        _waitingForHuman = false;
        var mapName = Utility.CurrentLocation;
        if (Utility.CurrentMapZones.Count == 0)
        {
            Utility.CurrentMapZones = new(__instance._botsController.BotSpawner._allBotZones);
        }

        var botZone = GetValidBotZone(WildSpawnType.assault, 1, __instance._botsController.BotSpawner._allBotZones, mapName, __instance._botsController, out var selectedHotzone);
        if (string.IsNullOrEmpty(botZone))
        {
            return false;
        }

        var wave = new SpawnWave
        {
            BotsCount = 1,
            Time = Time.time,
            Difficulty = __instance._botDifficultiesWights.Random(),
            IsPlayers = MyExtensions.IsTrue100(Plugin.RaidSettings.PScavChance),
            Side = EPlayerSide.Savage,
            WildSpawnType = WildSpawnType.assault,
            SpawnAreaName = botZone,
            WithCheckMinMax = false,
            ChanceGroup = 0,
        };
        
        if (BossSpawnScenarioInitPatch.ScavWaveArea?.Enabled == true)
        {
            CentralScavWaves.Dispatch(__instance._botsController, wave, selectedHotzone).HandleExceptions();
            return false;
        }

        __instance._botsController.ActivateBotsByWave(wave);
        Utility.BotsSpawnedPerPlayer += 1d / Math.Max(1, Utility.CachedConnectedPlayers.Count);

        return false;
    }

    private static string GetValidBotZone(WildSpawnType botType, int count, BotZone[] allZones, string location, BotsController _botsController, out bool selectedHotzone)
    {
        selectedHotzone = false;
        if (Utility.CachedNonSnipeZones == null || Utility.CachedNonSnipeZones.Count == 0)
        {
            Utility.CachedNonSnipeZones = [];
            foreach (var zone in allZones)
            {
                if (!zone.SnipeZone && !string.IsNullOrWhiteSpace(zone.NameZone))
                {
                    Utility.CachedNonSnipeZones.Add(zone);
                }
            }
        }

        var botZones = Utility.InRandomSpawnOrder(Utility.CachedNonSnipeZones);
        var singleZoneMap = ScavWaveArea.IsSingleZoneMap(location);
        var hotzones = Plugin.RaidSettings.EnableHotzones ? Plugin.RaidSettings.GetHotzones(location) : [];
        var preferHotzone = hotzones.Length > 0 && MyExtensions.IsTrue100(Plugin.RaidSettings.HotzoneScavChance);
        if (preferHotzone)
        {
            foreach (var zone in botZones)
            {
                if (Array.IndexOf(hotzones, zone.NameZone) >= 0 && (singleZoneMap || Utility.CountScavs(_botsController, zone) < Plugin.RaidSettings.HotzoneScavCap))
                {
                    LogZoneSelection(zone.NameZone, true, "preferred hotzone");
                    selectedHotzone = true;
                    return zone.NameZone;
                }
            }
        }

        foreach (var currentZone in botZones)
        {
            var cap = Array.IndexOf(hotzones, currentZone.NameZone) >= 0 ? Plugin.RaidSettings.HotzoneScavCap : Plugin.RaidSettings.ZoneScavCap;
            if (singleZoneMap || BossSpawnScenarioInitPatch.ScavWaveArea?.Enabled == true || Utility.CountScavs(_botsController, currentZone) < cap)
            {
                LogZoneSelection(currentZone.NameZone, Array.IndexOf(hotzones, currentZone.NameZone) >= 0, "regular selection");
                return currentZone.NameZone;
            }
        }

        LogZoneSelection("none", false, "no eligible zone");
        return "";

        void LogZoneSelection(string zone, bool isHotzone, string selection)
        {
            if (AbpsConfig.DebugLogging.Value)
            {
                var roll = hotzones.Length == 0 ? "skipped" : preferHotzone ? "passed" : "failed";
                Plugin.DebugLog?.LogInfo($"Scav hotzone roll | Map={location} | Chance={Plugin.RaidSettings.HotzoneScavChance}% | Roll={roll} | RequestedZone={zone} | IsHotzone={isHotzone} | Selection={selection}");
            }
        }
    }
}
