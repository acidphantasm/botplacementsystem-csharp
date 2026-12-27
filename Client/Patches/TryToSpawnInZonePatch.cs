using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BotPlacementSystemClient.Utils;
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
        try
        {
            if (__instance == null || __instance == Utility.StoppedSpawner || __instance._gameEnd || __instance._cancellationTokenSource?.IsCancellationRequested == true)
            {
                return false;
            }

            if (!data.IsValidSpawnType(WildSpawnType.assault) || pointsToSpawn != null)
            {
                return true;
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
                pmcList = Utility.CachedPmcs.Concat(Utility.CachedConnectedPlayers.Where(p => p.Profile.Side is EPlayerSide.Bear or EPlayerSide.Usec)).ToList();
                scavList = Utility.CachedAssaultBots.Concat(Utility.CachedConnectedPlayers.Where(p => p.Profile.Side == EPlayerSide.Savage)).ToList();
            }

            pointsToSpawn = GetValidSpawnPoints(botZone, mapName, pmcList, pmcDistance, scavList, scavDistance,
                botType).ToIl2CppList();

            if (!isSmallMap)
            {
                var scavsInZone = __instance.BotGame.BotsController.Bots.GetListByZone(botZone)
                    .Count(x => x.IsRole(WildSpawnType.assault));

                if (scavsInZone >= Plugin.ZoneScavCap && (mapHasHotzone && !hotZoneSelected || !mapHasHotzone) ||
                    scavsInZone >= Plugin.HotzoneScavCap && mapHasHotzone && hotZoneSelected)
                {
                    if (Utility.CachedNonSnipeZones.Count == 0)
                    {
                        pointsToSpawn = null;
                        return true;
                    }
                    var newBotZone = Utility.GetNewValidBotZone();
                    pointsToSpawn = GetNewSpawnPoints(mapName, newBotZone, mapHasHotzone, pmcList, pmcDistance, scavList, botType).ToIl2CppList();
                    if (pointsToSpawn.Count > 0)
                    {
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
                    pointsToSpawn = GetNewSpawnPoints(mapName, newBotZone, mapHasHotzone, pmcList,
                        pmcDistance, scavList, botType).ToIl2CppList();
                    if (pointsToSpawn.Count > 0)
                    {
                        botZone = newBotZone;
                        return true;
                    }
                }

                Plugin.LogSource.LogInfo($"{data.Profiles[0].Nickname} - {botZone.NameZone} - Returning null points, no valid points in distance");
                pointsToSpawn = null;
            }
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError($"TryToSpawnInZonePatch EXCEPTION: {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
        }
        return true;
    }

    private static List<ISpawnPoint> GetValidSpawnPoints(BotZone botZone, string location, IReadOnlyCollection<Player> pmcList, float pmcDistance, IReadOnlyCollection<Player> scavList, float scavDistance, WildSpawnType botType)
    {
        var validSpawnPoints = new List<ISpawnPoint>();
        var allSpawnPoints = Utility.GetZoneSpawnPoints(botZone);
        if (allSpawnPoints.Count == 0)
        {
            // fallback to vanilla
            allSpawnPoints = botZone.SpawnPoints
                .Where(x => x.Categories == ESpawnCategoryMask.All || x.Categories.ContainBotCategory())
                .OrderBy(_ => MyExtensions.Random(0f, 1f))
                .ToList();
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
    private static bool IsValid(ISpawnPoint spawnPoint, IReadOnlyCollection<Player> players, float distance)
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
    private static float GetDistanceForMap(string mapName)
    {
        var distance = mapName switch
        {
            "bigmap"                           => Plugin.CustomsScavSpawnDistanceCheck,
            "factory4_day" or "factory4_night" => Plugin.FactoryScavSpawnDistanceCheck,
            "interchange"                      => Plugin.InterchangeScavSpawnDistanceCheck,
            "laboratory"                       => Plugin.LabsScavSpawnDistanceCheck,
            "lighthouse"                       => Plugin.LighthouseScavSpawnDistanceCheck,
            "rezervbase"                       => Plugin.ReserveScavSpawnDistanceCheck,
            "sandbox" or "sandbox_high"        => Plugin.GroundZeroScavSpawnDistanceCheck,
            "shoreline"                        => Plugin.ShorelineScavSpawnDistanceCheck,
            "tarkovstreets"                    => Plugin.StreetsScavSpawnDistanceCheck,
            "woods"                            => Plugin.WoodsScavSpawnDistanceCheck,
            "labyrinth"                        => Plugin.LabyrinthScavSpawnDistanceCheck,
            _                                  => -1f,
        };

        if (distance < 0f)
        {
            if (Plugin.DebugLogging)
                Plugin.LogSource.LogInfo($"TryToSpawnInZonePatch | GetDistanceForMap | Unknown map '{mapName}' - falling back to 10f");
            return 10f;
        }

        return distance;
    }
        
    private static bool DoesMapHaveHotzones(string mapName)
    {
        return Plugin.EnableHotzones && Utility.MapHotSpots.ContainsKey(mapName);
    }
    private static bool IsZoneHotzone(string mapName, string botZone)
    {
        return Utility.MapHotSpots[mapName].Contains(botZone);
    }
    private static List<ISpawnPoint> GetNewSpawnPoints(string mapName, BotZone newBotZone, bool mapHasHotzone, IReadOnlyCollection<Player> pmcList, float pmcDistance, IReadOnlyCollection<Player> scavList, WildSpawnType botType)
    {
        var hotZoneSelected = mapHasHotzone && IsZoneHotzone(mapName, newBotZone.NameZone);
        var scavDistance = hotZoneSelected ? 10f : 40f;

        var newPoints = GetValidSpawnPoints(newBotZone, mapName, pmcList, pmcDistance, scavList, scavDistance, botType);
        return newPoints;
    }
}
