using System;
using System.Collections.Generic;
using System.Reflection;
using BotPlacementSystemClient.Utils;
using BotPlacementSystemClient.Spawning;
using BotPlacementSystemServer.Models;
using EFT;
using EFT.Game.Spawning;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;
using SPTushonka.Reflection.Il2Cpp;

namespace BotPlacementSystemClient.Patches;

internal class TryToSpawnInZonePatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotSpawner), nameof(BotSpawner.TryToSpawnInZoneAndDelay));
    }

    [PatchPrefix]
    private static bool PatchPrefix(BotSpawner __instance, ref BotZone botZone, BotCreationData data, bool withCheckMinMax, bool newWave, ref Il2CppSystem.Collections.Generic.List<ISpawnPoint> pointsToSpawn, bool forcedSpawn = false)
    {
        if (LocalRaidStartedPatch.BotsDisabled)
        {
            return false;
        }

        if (LocalRaidStartedPatch.UseVanillaSpawns)
        {
            return true;
        }

        try
        {
            if (__instance == null || __instance == Utility.StoppedSpawner || __instance._gameEnd || __instance._cancellationTokenSource?.IsCancellationRequested == true)
            {
                return false;
            }

            if (data.IsValidSpawnType(WildSpawnType.marksman) && (botZone == null || !botZone.SnipeZone))
            {
                return false;
            }

            if (data.IsValidSpawnType(WildSpawnType.assault) && botZone != null && botZone.SnipeZone)
            {
                return false;
            }

            if (HumanRaidRegistration.WaitingForOpeningRoster &&
                (data.IsValidSpawnType(WildSpawnType.assault) || data.IsValidSpawnType(WildSpawnType.marksman)) &&
                (!newWave || withCheckMinMax || !BossSpawnScenarioInitPatch.UseVanillaScavWaves))
            {
                var requestedZone = botZone;
                var requestedPoints = pointsToSpawn;
                Utility.RunWhenHumanReady(__instance, data, () => __instance.TryToSpawnInZoneAndDelay(requestedZone, data, withCheckMinMax, newWave, requestedPoints, forcedSpawn)).HandleExceptions();
                return false;
            }

            if (!data.IsValidSpawnType(WildSpawnType.assault) || pointsToSpawn != null)
            {
                return true;
            }

            if (newWave && !withCheckMinMax && CentralScavWaves.TryPlace(__instance, botZone, data))
            {
                return false;
            }

            if (!Utility.RefreshConnectedPlayers())
            {
                var requestedZone = botZone;
                Utility.RunWhenHumanReady(__instance, data, () => __instance.TryToSpawnInZoneAndDelay(requestedZone, data, withCheckMinMax, newWave, null, forcedSpawn)).HandleExceptions();
                return false;
            }

            var botType = data.Profiles[0].Info.Settings.Role;
            var mapName = Utility.CurrentLocation;
            var pmcDistance = GetDistanceForMap(mapName);

            var mapHasHotzone = DoesMapHaveHotzones(mapName);
            var hotZoneSelected = mapHasHotzone && IsZoneHotzone(mapName, botZone.NameZone);
            var isSmallMap = mapName.Contains("factory") || mapName.Contains("sandbox") ||
                             mapName.Contains("labyrinth") || mapName.Contains("laboratory");
            var scavDistance = hotZoneSelected ? 10f : isSmallMap ? 20f : 40f;

            List<Player> pmcList;
            List<Player> scavList;
            lock (Utility.SpawnPointLock)
            {
                Utility.GetPlayersForSpawnChecks(false, out pmcList, out scavList);
            }

            pointsToSpawn = GetValidSpawnPoints(botZone, mapName, pmcList, pmcDistance, scavList, scavDistance,
                botType).ToIl2CppList();

            if (newWave && !withCheckMinMax && ScavWaveArea.IsSingleZoneMap(mapName))
            {
                return pointsToSpawn.Count > 0;
            }

            if (!isSmallMap || hotZoneSelected)
            {
                var scavsInZone = Utility.CountScavs(__instance.BotGame.BotsController, botZone);

                if (scavsInZone >= (hotZoneSelected ? Plugin.RaidSettings.HotzoneScavCap : Plugin.RaidSettings.ZoneScavCap))
                {
                    if (hotZoneSelected)
                    {
                        pointsToSpawn.Clear();
                    }

                    if (Utility.CachedNonSnipeZones.Count == 0)
                    {
                        pointsToSpawn = null;
                        return !hotZoneSelected;
                    }
                    
                    var newBotZone = Utility.GetNewValidBotZone();
                    pointsToSpawn = GetNewSpawnPoints(__instance, mapName, newBotZone, mapHasHotzone, pmcList, pmcDistance, scavList, botType).ToIl2CppList();
                    if (pointsToSpawn.Count > 0)
                    {
                        LogZoneRedirect(mapName, data.Profiles[0].Nickname, botZone, newBotZone);
                        botZone = newBotZone;
                        return true;
                    }
                }

                if (pointsToSpawn.Count != 0)
                {
                    return true;
                }

                var validZones = Utility.CachedNonSnipeZones;

                for (var i = 0; i < Math.Min(5, validZones.Count); i++)
                {
                    var newBotZone = validZones[i];
                    pointsToSpawn = GetNewSpawnPoints(__instance, mapName, newBotZone, mapHasHotzone, pmcList,
                        pmcDistance, scavList, botType).ToIl2CppList();
                    
                    if (pointsToSpawn.Count > 0)
                    {
                        LogZoneRedirect(mapName, data.Profiles[0].Nickname, botZone, newBotZone);
                        botZone = newBotZone;
                        return true;
                    }
                }

                Plugin.LogSource.LogInfo($"{data.Profiles[0].Nickname} - {botZone.NameZone} - Returning null points, no valid points in distance");
                pointsToSpawn = null;
                if (hotZoneSelected)
                {
                    return false;
                }
            }
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError($"TryToSpawnInZonePatch EXCEPTION: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
        }
        return true;
    }

    private static void LogZoneRedirect(string map, string nickname, BotZone requested, BotZone selected)
    {
        if (AbpsConfig.DebugLogging.Value)
        {
            Plugin.LogSource.LogInfo($"Scav zone redirect | Map={map} | Nickname={nickname} | RequestedZone={requested.NameZone} | SelectedZone={selected.NameZone} | IsHotzone={DoesMapHaveHotzones(map) && IsZoneHotzone(map, selected.NameZone)}");
        }
    }

    private static List<ISpawnPoint> GetValidSpawnPoints(BotZone botZone, string location, IReadOnlyCollection<Player> pmcList, float pmcDistance, IReadOnlyCollection<Player> scavList, float scavDistance, WildSpawnType botType)
    {
        var validSpawnPoints = new List<ISpawnPoint>();
        var allSpawnPoints = Utility.GetZoneSpawnPoints(botZone);
        if (allSpawnPoints.Count == 0)
        {
            // fallback to vanilla
            allSpawnPoints = [];
            foreach (var point in botZone.SpawnPoints)
            {
                if (point.Categories == ESpawnCategoryMask.All || point.Categories.ContainBotCategory())
                {
                    allSpawnPoints.Add(point);
                }
            }
            allSpawnPoints = Utility.InRandomSpawnOrder(allSpawnPoints);
        }

        foreach (var checkPoint in allSpawnPoints)
        {
            if (!IsValid(checkPoint, pmcList, pmcDistance) || !IsValid(checkPoint, scavList, scavDistance))
            {
                continue;
            }

            validSpawnPoints.Add(checkPoint);
            return validSpawnPoints;
        }
        return validSpawnPoints;
    }

    internal static bool IsValid(ISpawnPoint spawnPoint, IReadOnlyCollection<Player> players, float distance)
    {
        if (spawnPoint?.Collider == null)
        {
            return false;
        }

        if (players == null || players.Count == 0)
        {
            return true;
        }

        foreach (var player in players)
        {
            if (player == null || Utility.IsPlayerHeadless(player))
            {
                continue;
            }

            Vector3 playerPosition;
            try
            {
                playerPosition = player.Position;
            }
            catch
            {
                Plugin.LogSource.LogInfo($"Player Position is Null when checking Scav.IsValid()");
                continue;
            }

            if (spawnPoint.Collider.Contains(playerPosition))
            {
                return false;
            }

            if (Vector3.Distance(spawnPoint.Position, playerPosition) < distance)
            {
                return false;
            }
        }
        return true;
    }

    internal static float GetDistanceForMap(string mapName)
    {
        var distance = mapName switch
        {
            "bigmap" => Plugin.RaidSettings.CustomsScavSpawnDistanceCheck,
            "factory4_day" or "factory4_night" => Plugin.RaidSettings.FactoryScavSpawnDistanceCheck,
            "factory_event" => Plugin.RaidSettings.FactoryEventScavSpawnDistanceCheck,
            "interchange" => Plugin.RaidSettings.InterchangeScavSpawnDistanceCheck,
            "laboratory" => Plugin.RaidSettings.LabsScavSpawnDistanceCheck,
            "laboratory_dark" => Plugin.RaidSettings.LaboratoryDarkScavSpawnDistanceCheck,
            "laboratory_event" => Plugin.RaidSettings.LaboratoryEventScavSpawnDistanceCheck,
            "lighthouse" => Plugin.RaidSettings.LighthouseScavSpawnDistanceCheck,
            "rezervbase" => Plugin.RaidSettings.ReserveScavSpawnDistanceCheck,
            "sandbox" or "sandbox_high" => Plugin.RaidSettings.GroundZeroScavSpawnDistanceCheck,
            "shoreline" => Plugin.RaidSettings.ShorelineScavSpawnDistanceCheck,
            "tarkovstreets" => Plugin.RaidSettings.StreetsScavSpawnDistanceCheck,
            "woods" => Plugin.RaidSettings.WoodsScavSpawnDistanceCheck,
            "icebreaker" => Plugin.RaidSettings.IcebreakerScavSpawnDistanceCheck,
            "terminal" => Plugin.RaidSettings.TerminalScavSpawnDistanceCheck,
            "labyrinth" => Plugin.RaidSettings.LabyrinthScavSpawnDistanceCheck,
            _ => -1f,
        };

        if (distance < 0f)
        {
            if (AbpsConfig.DebugLogging.Value)
            {
                Plugin.LogSource.LogInfo($"TryToSpawnInZonePatch | GetDistanceForMap | Unknown map '{mapName}' - falling back to 10f");
            }

            return 10f;
        }

        return distance;
    }

    private static bool DoesMapHaveHotzones(string mapName)
    {
        return Plugin.RaidSettings.EnableHotzones && Plugin.RaidSettings.GetHotzones(mapName).Length > 0;
    }

    private static bool IsZoneHotzone(string mapName, string botZone)
    {
        return Array.IndexOf(Plugin.RaidSettings.GetHotzones(mapName), botZone) >= 0;
    }

    private static List<ISpawnPoint> GetNewSpawnPoints(BotSpawner spawner, string mapName, BotZone newBotZone, bool mapHasHotzone, IReadOnlyCollection<Player> pmcList, float pmcDistance, IReadOnlyCollection<Player> scavList, WildSpawnType botType)
    {
        var hotZoneSelected = mapHasHotzone && IsZoneHotzone(mapName, newBotZone.NameZone);
        if (hotZoneSelected && Utility.CountScavs(spawner.BotGame.BotsController, newBotZone) >= Plugin.RaidSettings.HotzoneScavCap)
        {
            return [];
        }
        var scavDistance = hotZoneSelected ? 10f : 40f;

        var newPoints = GetValidSpawnPoints(newBotZone, mapName, pmcList, pmcDistance, scavList, scavDistance, botType);
        return newPoints;
    }
}
