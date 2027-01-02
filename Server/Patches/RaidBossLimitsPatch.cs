using System.Collections.Concurrent;
using System.Reflection;
using BotPlacementSystemServer.Controllers;
using BotPlacementSystemServer.Models;
using BotPlacementSystemServer.Helpers;
using SPTarkov.Server.Core.Models.Eft.Common;
using HarmonyLib;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Match;
using SPTarkov.Server.Core.Services.InRaid;

namespace BotPlacementSystemServer.Patches;

[Injectable]
public class RaidBossLimitsPatch : AbstractPatch
{
    private static MapSpawns _maps = null!;
    public static readonly ConcurrentDictionary<MongoId, RaidBossLimits> Sessions = new();

    public RaidBossLimitsPatch(MapSpawns maps)
    {
        _maps = maps;
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(LocationLifecycleService), nameof(LocationLifecycleService.StartLocalRaidAsync));
    }

    [PatchPostfix]
    public static void Postfix(MongoId sessionId, ref Task<StartLocalRaidResponseData> __result)
    {
        __result = Capture(sessionId, __result);
    }

    private static async Task<StartLocalRaidResponseData> Capture(MongoId sessionId, Task<StartLocalRaidResponseData> request)
    {
        var response = await request;
        if (response.LocationLoot == null || string.Equals(response.LocationLoot.Id, "sandbox_start", StringComparison.OrdinalIgnoreCase))
        {
            return response;
        }

        if (!MapSpawns.UsesNativeSpawns(response.LocationLoot.Id))
        {
            RemoveBlockedRoles(response.LocationLoot);
        }
        
        var limits = _maps.GetRaidLimits(response.LocationLoot);
        response.LocationLoot = response.LocationLoot with {};
        var clusters = CustomSpawnPoints.Apply(response.LocationLoot, out var movedIds, out var conflicts, out var approvals, out var startingPoints, out var excludedHumanSpawns, out var excludedBotSpawns, out var clusterOptions);
        List<int> opening = [];
        
        var waves = response.LocationLoot.BossLocationSpawn;
        for (var index = 0; index < waves.Count; index++)
        {
            if (waves[index].SptId?.StartsWith(PmcSpawns.OpeningIdPrefix, StringComparison.Ordinal) == true)
            {
                opening.Add(index);
            }
        }

        var map = response.LocationLoot.Id.ToLowerInvariant();
        Sessions[sessionId] = new RaidBossLimits(response.ServerId, limits with
        {
            ScavWaveArea = BossSpawns.Maps.ContainsKey(map)
                ? limits.ClientSettings?.ScavWaveAreas.GetValueOrDefault(map) ?? ScavWaveAreaDefaults.ForMap(map)
                : null,
            PmcWavePoints = CustomSpawnPoints.GetPmcWavePoints(map, response.LocationLoot, excludedBotSpawns),
            PathingFixesCandidates = Globals.ModConfig.BossZones.TryGetValue(map, out var catalog)
                ? catalog.SpawnPoints.Where(point => point.IsConditionalPmcStart).Select(point => point.Id).ToHashSet()
                : null,
            OpeningPmcIndices = opening,
            SpawnPointClusters = clusters,
            MovedSpawnPointIds = movedIds,
            ClusterConflicts = conflicts,
            ClusterApprovals = approvals,
            StartingPoints = startingPoints,
            SpawnClusterOptions = clusterOptions,
            ExcludedBotSpawns = excludedBotSpawns,
            ExcludedHumanSpawns = excludedHumanSpawns,
            Infiltrations = CustomSpawnPoints.GetInfiltrations(response.LocationLoot.Id)
        });
        
        return response;
    }

    private static void RemoveBlockedRoles(LocationBase location)
    {
        location.Waves?.RemoveAll(wave => BotNames.IsBlocked(wave.WildSpawnType.ToString()));
        location.MinMaxBots?.RemoveAll(bot => BotNames.IsBlocked(bot.WildSpawnType));

        var infection = location.Events?.Halloween2024;
        if (infection?.CrowdAttackSpawnParams != null)
        {
            infection.CrowdAttackSpawnParams = [.. infection.CrowdAttackSpawnParams.Where(row => !BotNames.IsBlocked(row.Role))];
        }

        location.BossLocationSpawn.RemoveAll(wave => BotNames.IsBlocked(wave.BossName));
        foreach (var wave in location.BossLocationSpawn)
        {
            var disablePrimary = BotNames.IsBlocked(wave.BossEscortType);
            if (wave.Supports?.Any(row => BotNames.IsBlocked(row.BossEscortType)) == true)
            {
                var supports = wave.Supports.Where(row => !BotNames.IsBlocked(row.BossEscortType)).ToList();
                wave.Supports = supports;
                disablePrimary |= supports.Count == 0;
            }

            if (!disablePrimary)
            {
                continue;
            }
            
            wave.BossEscortType = wave.BossName;
            wave.BossEscortAmount = "0";
        }
    }
}

public record RaidBossLimits(string? ServerId, BossLimits Limits);