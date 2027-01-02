using System;
using System.Collections.Generic;
using System.Reflection;
using BotPlacementSystemServer.Models;
using BotPlacementSystemClient.Spawning;
using EFT;
using System.Text.Json;
using System.Threading.Tasks;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SPTushonka.Common.Http;
using SPTushonka.Reflection.Patching;
// ReSharper disable InconsistentNaming

namespace BotPlacementSystemClient.Patches;

internal class BossSpawnScenarioInitPatch : ModulePatch
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    private static Limits _limits = new();

    internal static bool UseVanillaSpawns
    {
        get => _limits.UseVanillaSpawns;
    }
    internal static ScavWaveArea ScavWaveArea
    {
        get => _limits.ScavWaveArea;
    }
    internal static bool UseVanillaScavWaves
    {
        get => _limits.UseVanillaScavWaves;
    }

    internal static void ResetRaid()
    {
        OpeningMarksmanDelayPatch.Reset();
        CentralScavWaves.Reset();
        _limits = new Limits();
        PathingFixesPlacement.Reset();
        StartingPmcPositions.Reset();
    }

    internal static async Task LoadRaid(string serverId)
    {
        CentralScavWaves.Reset();
        var json = await RequestHandler.GetJsonAsync("/botplacementsystem/raidLimits");
        var raid = JsonSerializer.Deserialize<RaidLimits>(json, JsonOptions);
        if (raid == null || raid.ServerId != serverId)
        {
            throw new InvalidOperationException("ABPS received boss limits for a different raid.");
        }

        Plugin.RaidSettings = raid.Limits.ClientSettings ?? throw new InvalidOperationException("ABPS did not receive settings for this raid.");
        _limits = raid.Limits;
        PathingFixesPlacement.Reset();
        _limits.ClusterConflicts = new Dictionary<string, string[]>(_limits.ClusterConflicts ?? [], StringComparer.OrdinalIgnoreCase);
        _limits.ClusterApprovals = new Dictionary<string, string[]>(_limits.ClusterApprovals ?? [], StringComparer.OrdinalIgnoreCase);

        _limits.SpawnClusterOptions = new Dictionary<string, SpawnClusterOptions>(_limits.SpawnClusterOptions, StringComparer.OrdinalIgnoreCase);
        StartingPmcPositions.Reset();
    }

    internal static IReadOnlyDictionary<string, SpawnClusterOptions> ClusterOptions
    {
        get => _limits.SpawnClusterOptions;
    }

    internal static PmcWavePool GetPmcWavePool(string pointId)
    {
        if (_limits.PmcWavePoints == null)
        {
            return PmcWavePool.Both;
        }

        if (Guid.TryParse(pointId, out var id) && _limits.PmcWavePoints.TryGetValue(id, out var pool))
        {
            return pool;
        }

        return PmcWavePool.None;
    }

    internal static IReadOnlySet<string> PathingFixesCandidates
    {
        get => _limits.PathingFixesCandidates;
    }

    internal static IReadOnlySet<string> ExcludedBotSpawns
    {
        get => _limits.ExcludedBotSpawns;
    }

    internal static IReadOnlySet<string> ExcludedHumanSpawns
    {
        get => _limits.ExcludedHumanSpawns;
    }

    internal static bool IsMovedSpawnPoint(string id)
    {
        return _limits.MovedSpawnPointIds?.Contains(id) == true;
    }

    internal static IReadOnlyDictionary<string, string> SpawnPointClusters
    {
        get => _limits.SpawnPointClusters;
    }

    internal static string FindInfiltration(UnityEngine.Vector3 position)
    {
        return BotPlacementSystemServer.Helpers.PmcPositionPlanner.FindInfiltration(_limits.Infiltrations, position.x, position.y, position.z);
    }

    internal static IReadOnlyDictionary<string, bool> StartingPoints
    {
        get => _limits.StartingPoints;
    }

    internal static Dictionary<string, string[]> ClusterConflicts
    {
        get => _limits.ClusterConflicts ?? [];
    }
    internal static Dictionary<string, string[]> ClusterApprovals
    {
        get => _limits.ClusterApprovals ?? [];
    }

    internal static bool HasSpawnPointCluster(string cluster)
    {
        if (_limits.SpawnPointClusters == null)
        {
            return false;
        }

        foreach (var value in _limits.SpawnPointClusters.Values)
        {
            if (string.Equals(value, cluster, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }
        return false;
    }

    internal static string GetSpawnPointCluster(string id)
    {
        return id == null ? null : _limits.SpawnPointClusters?.GetValueOrDefault(id);
    }

    internal static bool CanManage(string role)
    {
        return _limits.ManagedRoles?.Exists(value => string.Equals(value, role, StringComparison.OrdinalIgnoreCase)) == true;
    }

    internal static bool IsTrigger(BossLocationSpawn wave)
    {
        return !string.IsNullOrWhiteSpace(wave.TriggerId) || !string.IsNullOrWhiteSpace(wave.TriggerName) && !string.Equals(wave.TriggerName, "none", StringComparison.OrdinalIgnoreCase);
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BossSpawnScenario), nameof(BossSpawnScenario.Init));
    }

    [PatchPostfix]
    private static void PatchPostfix(BossSpawnScenario __instance)
    {
        if (LocalRaidStartedPatch.BotsDisabled)
        {
            __instance.BossSpawnWaves = Array.Empty<BossLocationSpawn>();
            __instance.HaveSectants = false;
            return;
        }

        if (LocalRaidStartedPatch.UseVanillaSpawns)
        {
            return;
        }

        var waves = __instance.BossSpawnWaves;
        if (waves != null && _limits.OpeningPmcIndices != null)
        {
            foreach (var index in _limits.OpeningPmcIndices)
            {
                if (index < 0 || index >= waves.Length)
                {
                    continue;
                }

                var wave = waves[index];
                if (wave != null && wave.ShallSpawn && wave.BossType is WildSpawnType.pmcBEAR or WildSpawnType.pmcUSEC)
                {
                    StartingPmcPositions.Register(wave);
                }
            }
        }

        if (waves == null || _limits.MaximumEncounters == null && !(_limits.Groups?.Count > 0))
        {
            LogWaveResults(waves);
            return;
        }

        List<BossLocationSpawn> candidates = [];
        foreach (var wave in waves)
        {
            if (wave != null && CanManage(wave.BossName) && !IsTrigger(wave) && wave.BossName?.ToLowerInvariant() is not (null or "pmcbear" or "pmcusec" or "assault" or "assaultgroup" or "marksman"))
            {
                candidates.Add(wave);
            }
        }
        var rejected = new HashSet<IntPtr>();
        var random = new Random();
        var remaining = _limits.MaximumEncounters ?? int.MaxValue;
        var groups = _limits.Groups ?? [];
        var slots = groups.ConvertAll(group => group.Maximum);

        var ordered = candidates.ConvertAll(wave => (Time: Math.Max(0, wave.Time), Tie: random.Next(), Wave: wave));
        ordered.Sort((first, second) => (first.Time, first.Tie).CompareTo((second.Time, second.Tie)));
        foreach (var (_, _, wave) in ordered)
        {
            var bossName = wave.BossName;
            var groupIndex = groups.FindIndex(group => group.Roles.Exists(role => string.Equals(role, bossName, StringComparison.OrdinalIgnoreCase)));
            if (groupIndex < 0 && _limits.MaximumEncounters == null)
            {
                continue;
            }

            if (!wave.ShallSpawn || remaining <= 0 || groupIndex >= 0 && slots[groupIndex] <= 0)
            {
                rejected.Add(wave.Pointer);
                continue;
            }

            remaining--;
            if (groupIndex >= 0)
            {
                slots[groupIndex]--;
            }
        }

        LogWaveResults(waves, rejected);

        if (rejected.Count == 0)
        {
            return;
        }

        List<BossLocationSpawn> retained = [];
        foreach (var wave in waves)
        {
            if (wave != null && !rejected.Contains(wave.Pointer))
            {
                retained.Add(wave);
            }
        }
        __instance.BossSpawnWaves = retained.ToArray();
        if (__instance.HaveSectants)
        {
            __instance.HaveSectants = retained.Exists(wave => wave.ShallSpawn && wave.BossType.IsSectant());
        }
    }

    private static void LogWaveResults(Il2CppReferenceArray<BossLocationSpawn> waves, HashSet<IntPtr> rejected = null)
    {
        if (!AbpsConfig.DebugLogging.Value || waves == null)
        {
            return;
        }

        for (var index = 0; index < waves.Length; index++)
        {
            var wave = waves[index];
            if (wave == null || !CanManage(wave.BossName))
            {
                continue;
            }

            var result = "Allowed to spawn";
            if (!wave.ShallSpawn)
            {
                result = "Failed chance roll";
            }
            else if (rejected?.Contains(wave.Pointer) == true)
            {
                result = "Held back by cap";
            }

            Plugin.DebugLog?.LogInfo($"Boss wave result | Wave={index + 1} | Role={wave.BossName} | Zones={wave.BossZone} | Trigger={wave.TriggerId} | Time={wave.Time} | Chance={wave.BossChance}% | Result={result}");
        }
    }

    internal class Limits
    {
        public bool UseVanillaSpawns { get; set; }
        public bool UseVanillaScavWaves { get; set; }
        public ScavWaveArea ScavWaveArea { get; set; }

        public RaidClientSettings ClientSettings
        {
            get; set;
        }
        public int? MaximumEncounters
        {
            get; set;
        }
        public Dictionary<string, SpawnClusterOptions> SpawnClusterOptions { get; set; } = [];
        public Dictionary<Guid, PmcWavePool> PmcWavePoints { get; set; }
        public HashSet<string> PathingFixesCandidates { get; set; }
        public HashSet<string> ExcludedBotSpawns { get; set; } = [];
        public HashSet<string> ExcludedHumanSpawns { get; set; } = [];
        public HashSet<string> MovedSpawnPointIds
        {
            get; set;
        }
        public BotPlacementSystemServer.Helpers.InfiltrationPoint[] Infiltrations { get; set; } = [];
        public Dictionary<string, bool> StartingPoints { get; set; } = [];
        public Dictionary<string, string[]> ClusterConflicts
        {
            get; set;
        }
        public Dictionary<string, string[]> ClusterApprovals
        {
            get; set;
        }
        public Dictionary<string, string> SpawnPointClusters { get; set; } = [];
        public List<int> OpeningPmcIndices
        {
            get; set;
        }
        public List<string> ManagedRoles
        {
            get; set;
        }
        public List<Group> Groups
        {
            get; set;
        }
    }

    internal class Group
    {
        public int Maximum
        {
            get; set;
        }
        public List<string> Roles
        {
            get; set;
        }
    }

    internal class RaidLimits
    {
        public string ServerId
        {
            get; set;
        }
        public Limits Limits
        {
            get; set;
        }
    }
}
