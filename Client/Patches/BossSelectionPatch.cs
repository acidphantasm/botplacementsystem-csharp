using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading.Tasks;
using HarmonyLib;
using SPTushonka.Common.Http;
using SPTushonka.Reflection.Patching;
// ReSharper disable InconsistentNaming

namespace BotPlacementSystemClient.Patches;

internal class BossSelectionPatch : ModulePatch
{
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };
    private static Limits _limits = new();

    internal static async Task LoadMap(string map)
    {
        _limits = new Limits();
        var json = await RequestHandler.GetJsonAsync("/botplacementsystem/mapLimits");
        var maps = JsonSerializer.Deserialize<Dictionary<string, Limits>>(json, JsonOptions);
        if (maps != null && maps.TryGetValue(map.ToLowerInvariant(), out var limits))
        {
            _limits = limits;
        }
    }

    internal static async Task LoadRaid(string serverId)
    {
        var json = await RequestHandler.GetJsonAsync("/botplacementsystem/raidLimits");
        var raid = JsonSerializer.Deserialize<RaidLimits>(json, JsonOptions);
        if (raid == null || raid.ServerId != serverId)
        {
            throw new InvalidOperationException("ABPS received boss limits for a different raid.");
        }
        _limits = raid.Limits;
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
        var waves = __instance.BossSpawnWaves;
        if (waves == null || (_limits.MaximumEncounters == null && !(_limits.Groups?.Count > 0)))
        {
            return;
        }

        var candidates = waves.Where(wave => wave != null && !IsTrigger(wave) && wave.BossName?.ToLowerInvariant() is not (null or "pmcbear" or "pmcusec" or "assault" or "assaultgroup" or "marksman")).ToList();
        var rejected = new HashSet<IntPtr>();
        var random = new Random();
        var remaining = _limits.MaximumEncounters ?? int.MaxValue;
        var groups = _limits.Groups ?? [];
        var slots = groups.Select(group => group.Maximum).ToArray();
        foreach (var wave in candidates.OrderBy(wave => Math.Max(0, wave.Time)).ThenBy(wave => random.Next()))
        {
            var group = groups.FindIndex(item => item.Roles.Contains(wave.BossName, StringComparer.OrdinalIgnoreCase));
            if (group < 0 && _limits.MaximumEncounters == null)
            {
                continue;
            }
            if (!wave.ShallSpawn || remaining <= 0 || group >= 0 && slots[group] <= 0)
            {
                rejected.Add(wave.Pointer);
                continue;
            }
            remaining--;
            if (group >= 0)
            {
                slots[group]--;
            }
        }
        if (Plugin.DebugLogging)
        {
            Plugin.LogSource.LogInfo($"Boss limits | Map maximum={_limits.MaximumEncounters?.ToString() ?? "unlimited"} | Groups={groups.Count} | Regular encounters passing chance={candidates.Count(wave => wave.ShallSpawn)} | Passing encounters held back by caps={candidates.Count(wave => wave.ShallSpawn && rejected.Contains(wave.Pointer))}");
        }
        if (rejected.Count == 0)
        {
            return;
        }
        
        __instance.BossSpawnWaves = waves.Where(wave => wave != null && !rejected.Contains(wave.Pointer)).ToArray();
        if (__instance.HaveSectants)
        {
            __instance.HaveSectants = __instance.BossSpawnWaves.Any(wave => wave.ShallSpawn && wave.BossType.IsSectant());
        }
    }

    internal class Limits
    {
        public int? MaximumEncounters { get; set; }
        public List<Group> Groups { get; set; }
    }

    internal class Group
    {
        public int Maximum { get; set; }
        public List<string> Roles { get; set; }
    }

    internal class RaidLimits
    {
        public string ServerId { get; set; }
        public Limits Limits { get; set; }
    }
}