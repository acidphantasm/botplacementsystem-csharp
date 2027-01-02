using System;
using System.Collections.Generic;
using System.Reflection;
using BotPlacementSystemClient.Spawning;
using BotPlacementSystemClient.Utils;
using EFT;
using EFT.Game.Spawning;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;
// ReSharper disable InconsistentNaming

namespace BotPlacementSystemClient.Patches;

internal class PmcSpawnHookPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotBossSpawn), nameof(BotBossSpawn.TrySpawn));
    }

    [PatchPrefix]
    private static bool PatchPrefix(BotBossSpawn __instance, BossLocationSpawn wave, BotSpawnParams spawnParams, BotDifficulty difficulty, int followersCount, BotCreationData creationData, ref bool __result)
    {
        if (LocalRaidStartedPatch.BotsDisabled)
        {
            __result = false;
            return false;
        }

        if (LocalRaidStartedPatch.UseVanillaSpawns)
        {
            return true;
        }

        try
        {
            if (__instance._spawner == null || __instance._spawner == Utility.StoppedSpawner || __instance._spawner._gameEnd || __instance._spawner._cancellationTokenSource?.IsCancellationRequested == true)
            {
                __result = false;
                return false;
            }

            var isPmc = wave.BossType is WildSpawnType.pmcBEAR or WildSpawnType.pmcUSEC;
            var waitingForRoster = HumanRaidRegistration.WaitingForOpeningRoster;
            if (!isPmc && !(waitingForRoster && BossSpawnScenarioInitPatch.CanManage(wave.BossName)))
            {
                return true;
            }

            if (waitingForRoster || !Utility.RefreshConnectedPlayers())
            {
                Utility.RunWhenHumanReady(__instance._spawner, creationData, () => __instance.Spawn(wave, spawnParams, creationData).HandleExceptions()).HandleExceptions();
                __result = true;
                return false;
            }

            var location = Utility.CurrentLocation;
            var leaderName = creationData.Profiles[0].Nickname;

            if (AbpsConfig.DebugLogging.Value)
            {
                Plugin.LogSource.LogInfo($"{leaderName} | WildSpawnType: {wave.BossType} | Count: {1 + wave.EscortCount} | {location}");
            }

            var soloPointCount = 1;
            var escortPointCount = 1 + wave.EscortCount;
            var distance = Plugin.RaidSettings.GetPmcSpawnDistance(location);
            var scavDistance = BotPlacementSystemServer.Models.RaidClientSettings.GetPmcDistanceFromScavs(location);

            List<ISpawnPoint> validSpawnLocations;
            lock (Utility.SpawnPointLock)
            {
                Utility.GetPlayersForSpawnChecks(true, out var pmcList, out var scavList);

                var opening = StartingPmcPositions.IsOpening(wave);
                if (opening)
                {
                    PathingFixesPlacement.PrepareStartingPoints();
                    StartingPmcPositions.ResolveHumanStarts();
                    var ids = Plugin.RaidSettings.StartingPmcPositions.TryGetValue(location, out var selection) && selection.Enabled
                        ? selection.PointIds : GetAutomaticStartingIds();
                    
                    validSpawnLocations = StartingPmcPositions.Place(wave, ids, escortPointCount, distance, point =>
                    {
                        var cluster = BossSpawnScenarioInitPatch.GetSpawnPointCluster(point.Id);
                        return IsValid(point, pmcList, distance, true, cluster) && IsValid(point, scavList, scavDistance, false, cluster);
                    });
                }
                else
                {
                    validSpawnLocations = GetValidSpawnPoints(pmcList, scavList, distance, scavDistance, escortPointCount, leaderName);
                }

                if (validSpawnLocations.Count < escortPointCount && validSpawnLocations.Count > 0)
                {
                    var neededSpawnPointCount = escortPointCount - validSpawnLocations.Count;
                    var spawnPoint = validSpawnLocations[0];
                    for (var i = 0; i < neededSpawnPointCount; i++)
                    {
                        validSpawnLocations.Add(spawnPoint);
                    }
                }

                if (validSpawnLocations.Count >= escortPointCount)
                {
                    var cluster = opening ? BossSpawnScenarioInitPatch.GetSpawnPointCluster(validSpawnLocations[0].Id) : null;
                    if (cluster != null)
                    {
                        StartingPmcPositions.OpeningClusters[creationData.Profiles[0].ProfileId] = cluster;
                    }

                    foreach (var point in validSpawnLocations)
                    {
                        Utility.ReservedSpawnPositions.Add(point.Position);
                        if (cluster == null)
                        {
                            StartingPmcPositions.ReservationClusters.Remove(point.Position);
                        }
                        else
                        {
                            StartingPmcPositions.ReservationClusters[point.Position] = cluster;
                        }
                    }
                }
            }

            if (validSpawnLocations.Count >= soloPointCount)
            {

                if (AbpsConfig.DebugLogging.Value)
                {
                    Plugin.LogSource.LogInfo($"{leaderName} | ValidLocations: {validSpawnLocations.Count} needed: {escortPointCount}");
                }

                if (validSpawnLocations.Count >= escortPointCount)
                {
                    var botZone =
                        __instance._spawner.GetClosestZone(validSpawnLocations[0].Position, out float _);
                    __instance._lastTimeSpawnedBoss = Time.time;
                    __instance._lastBossSpan = wave.BossType;
                    __instance._lastZone = botZone;

                    if (creationData.SpawnStopped)
                    {
                        if (AbpsConfig.DebugLogging.Value)
                        {
                            Plugin.LogSource.LogInfo($"{leaderName} | SpawnStopped before StartSpawnPMCGroup");
                        }

                        __result = false;
                        return false;
                    }

                    if (AbpsConfig.DebugLogging.Value && StartingPmcPositions.IsOpening(wave))
                    {
                        var point = validSpawnLocations[0];
                        Plugin.LogSource.LogInfo($"Starting PMC placement | Leader={leaderName} | Cluster={BossSpawnScenarioInitPatch.GetSpawnPointCluster(point.Id) ?? "unassigned"} | Point={point.Id}");
                    }

                    PmcGroupSpawner.StartSpawnPmcGroup(creationData, wave, spawnParams, followersCount, botZone,
                        validSpawnLocations).HandleExceptions();

                    __result = true;
                    return false;
                }
            }
        }
        catch (Exception ex)
        {
            if (AbpsConfig.DebugLogging.Value)
            {
                Plugin.LogSource.LogError($"{creationData.Profiles[0].Nickname} | PatchPrefix EXCEPTION {ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}");
            }

            __result = true;
            return false;
        }

        if (AbpsConfig.DebugLogging.Value)
        {
            Plugin.LogSource.LogInfo($"{creationData.Profiles[0].Nickname} | No valid spawnpoints found - skipping spawn | WildSpawnType: {wave.BossType} | Count: {1 + wave.EscortCount}");
        }

        __result = true;
        return false;
    }

    private static List<ISpawnPoint> GetValidSpawnPoints(IReadOnlyCollection<Player> pmcPlayers, IReadOnlyCollection<Player> scavPlayers, float distance, float scavDistance, int neededPoints, string leaderName)
    {
        // maybe need to check Utility.CurrentLocation == "tarkovstreets" on this
        if (!Plugin.RaidSettings.PmcSpawnAnywhere)
        {
            var validPlayerSpawnPoints = GetPlayerSpawnPoints(pmcPlayers, scavPlayers, distance, scavDistance, neededPoints, leaderName);
            if (validPlayerSpawnPoints.Count >= neededPoints)
            {
                return validPlayerSpawnPoints;
            }

            if (AbpsConfig.DebugLogging.Value)
            {
                Plugin.LogSource.LogInfo($"{leaderName} | Falling back to any spawn points, couldn't get enough points");
            }

            var fallbackSpawnPoints = GetAnySpawnPoints(pmcPlayers, scavPlayers, distance, scavDistance, neededPoints, true, leaderName);
            return fallbackSpawnPoints;
        }

        var anywhereSpawnPoints = GetAnySpawnPoints(pmcPlayers, scavPlayers, distance, scavDistance, neededPoints, false, leaderName);
        return anywhereSpawnPoints;
    }

    private static List<ISpawnPoint> GetPlayerSpawnPoints(IReadOnlyCollection<Player> pmcPlayers, IReadOnlyCollection<Player> scavPlayers, float distance, float scavDistance, int neededPoints, string leaderName)
    {
        var validSpawnPoints = new List<ISpawnPoint>();

        var candidates = Utility.InRandomSpawnOrder(Utility.WavePlayerSpawnPoints);

        foreach (var checkPoint in candidates)
        {
            if (validSpawnPoints.Count == neededPoints)
            {
                return validSpawnPoints;
            }

            if (validSpawnPoints.Count > 0 && Vector3.Distance(checkPoint.Position, validSpawnPoints[0].Position) > 20f)
            {
                continue;
            }

            if (!IsValidWavePoint(checkPoint, pmcPlayers, scavPlayers, distance, scavDistance))
            {
                continue;
            }

            validSpawnPoints.Add(checkPoint);
            if (validSpawnPoints.Count == 1 && AbpsConfig.DebugLogging.Value)
            {
                var closestPmcDistance = NearestPmcDistance(checkPoint.Position, pmcPlayers);
                Plugin.LogSource.LogInfo($"{leaderName} | PMC Initial SpawnPoint selected | Distance to nearest PMC: {closestPmcDistance:F1}m | Pmc Total: {pmcPlayers.Count}");
            }
        }

        return validSpawnPoints;
    }

    private static List<ISpawnPoint> GetAnySpawnPoints(IReadOnlyCollection<Player> pmcPlayers, IReadOnlyCollection<Player> scavPlayers, float distance, float scavDistance, int neededPoints, bool backupToPlayer, string leaderName)
    {
        var validSpawnPoints = new List<ISpawnPoint>();
        ISpawnPoint firstPoint = null;

        var candidates = Utility.InRandomSpawnOrder(backupToPlayer ? Utility.BackupPlayerSpawnPoints : Utility.CombinedSpawnPoints);

        foreach (var checkPoint in candidates)
        {
            if (validSpawnPoints.Count == neededPoints)
            {
                return validSpawnPoints;
            }

            if (!IsValidWavePoint(checkPoint, pmcPlayers, scavPlayers, distance, scavDistance, backupToPlayer))
            {
                continue;
            }

            if (firstPoint == null)
            {
                firstPoint = checkPoint;
                validSpawnPoints.Add(checkPoint);

                if (AbpsConfig.DebugLogging.Value)
                {
                    var closestPmcDistance = NearestPmcDistance(checkPoint.Position, pmcPlayers);
                    Plugin.LogSource.LogInfo($"{leaderName} | PMC Initial SpawnPoint selected (AnySpawnPoints) | Fallback: {backupToPlayer} | Distance to nearest PMC: {closestPmcDistance:F1}m | Pmc Total: {pmcPlayers.Count}");
                }
                continue;
            }

            if (Vector3.Distance(checkPoint.Position, firstPoint.Position) <= 20f)
            {
                validSpawnPoints.Add(checkPoint);
            }
        }

        return validSpawnPoints;
    }

    private static bool IsValidWavePoint(ISpawnPoint point, IReadOnlyCollection<Player> pmcPlayers, IReadOnlyCollection<Player> scavPlayers, float pmcDistance, float scavDistance, bool fallback = false)
    {
        if (Utility.WavePlayerDistances.TryGetValue(point.Id, out var pointDistance))
        {
            return IsValid(point, pmcPlayers, pointDistance) && IsValid(point, scavPlayers, scavDistance, checkReservations: false);
        }

        if (fallback)
        {
            pmcDistance *= 0.75f;
            scavDistance *= 0.75f;
        }

        return IsValid(point, pmcPlayers, pmcDistance) && IsValid(point, scavPlayers, scavDistance);
    }

    private static List<string> GetAutomaticStartingIds()
    {
        List<string> ids = [.. PathingFixesPlacement.ApprovedStarts];
        foreach (var point in BossSpawnScenarioInitPatch.StartingPoints)
        {
            if (point.Value)
            {
                ids.Add(point.Key);
            }
        }
        return ids;
    }

    private static float NearestPmcDistance(Vector3 position, IReadOnlyCollection<Player> players)
    {
        var nearest = float.MaxValue;
        foreach (var player in players)
        {
            if (player != null && !Utility.IsPlayerHeadless(player))
            {
                nearest = Mathf.Min(nearest, Vector3.Distance(position, player.Position));
            }
        }
        return nearest;
    }

    private static bool IsValid(ISpawnPoint spawnPoint, IReadOnlyCollection<Player> players, float distance, bool checkReservations = true, string openingCluster = null)
    {
        if (spawnPoint?.Collider == null)
        {
            return false;
        }

        if (checkReservations)
        {
            foreach (var reservedPos in Utility.ReservedSpawnPositions)
            {
                var reservedDistance = Vector3.Distance(spawnPoint.Position, reservedPos);
                if (reservedDistance < distance)
                {
                    if (openingCluster != null && StartingPmcPositions.ReservationClusters.TryGetValue(reservedPos, out var cluster) && StartingPmcPositions.Approved(openingCluster, cluster))
                    {
                        StartingPmcPositions.LogSpacingApproval(openingCluster, cluster, "reserved opening point", null, reservedDistance, distance);
                        continue;
                    }

                    return false;
                }
            }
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
                Plugin.LogSource.LogInfo($"Player Position is Null when checking Pmc.IsValid()");
                continue;
            }

            if (spawnPoint.Collider.Contains(playerPosition))
            {
                return false;
            }

            var playerDistance = Vector3.Distance(spawnPoint.Position, playerPosition);
            if (openingCluster != null)
            {
                var humanCluster = StartingPmcPositions.HumanStartCluster(player.ProfileId);
                if (StartingPmcPositions.Conflict(openingCluster, humanCluster))
                {
                    return false;
                }

                if (playerDistance < distance && StartingPmcPositions.Approved(openingCluster, humanCluster))
                {
                    StartingPmcPositions.LogSpacingApproval(openingCluster, humanCluster, "human start", player.ProfileId, playerDistance, distance);
                    continue;
                }
            }

            if (playerDistance < distance)
            {
                if (openingCluster != null && PmcGroupSpawner.HasApprovedStartingCluster(player.ProfileId, openingCluster, out var otherCluster))
                {
                    StartingPmcPositions.LogSpacingApproval(openingCluster, otherCluster, "active opening PMC", player.ProfileId, playerDistance, distance);
                    continue;
                }

                return false;
            }
        }

        return true;
    }
}
