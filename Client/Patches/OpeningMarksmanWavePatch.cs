using System.Collections.Generic;
using System.Reflection;
using BotPlacementSystemServer.Models;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
// ReSharper disable InconsistentNaming

namespace BotPlacementSystemClient.Patches;

internal class OpeningMarksmanWavePatch : ModulePatch
{
    private static readonly Dictionary<string, (int Minimum, int Maximum)> CountsByZone = [];

    internal static void Reset() => CountsByZone.Clear();

    internal static void Remember(WildSpawnWave wave)
    {
        if (wave.time_min == StartingScavSchedule.EarliestSeconds 
            && wave.time_max == StartingScavSchedule.LatestSeconds 
            && wave.slots_min > 0 && !string.IsNullOrEmpty(wave.SpawnPoints))
        {
            CountsByZone[wave.SpawnPoints] = (wave.slots_min, wave.slots_max);
        }
    }

    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(WavesSpawnScenario), nameof(WavesSpawnScenario.Init));

    [PatchPostfix]
    private static void PatchPostfix(WavesSpawnScenario __instance)
    {
        if (CountsByZone.Count == 0 || __instance.SpawnWaves == null)
        {
            return;
        }

        Dictionary<BotDifficulty, int> requiredProfiles = [];
        HashSet<BotDifficulty> correctedDifficulties = [];
        foreach (var wave in __instance.SpawnWaves)
        {
            if (wave == null || wave.WildSpawnType != WildSpawnType.marksman)
            {
                continue;
            }

            var originalCount = wave.BotsCount;
            if (wave.Time is >= StartingScavSchedule.EarliestSeconds and <= StartingScavSchedule.LatestSeconds 
                && wave.SpawnAreaName != null 
                && CountsByZone.TryGetValue(wave.SpawnAreaName, out var counts))
            {
                wave.BotsCount = System.Math.Clamp(originalCount, counts.Minimum, counts.Maximum);
                if (wave.BotsCount > originalCount)
                {
                    correctedDifficulties.Add(wave.Difficulty);
                }
                
                Plugin.DebugLog?.LogInfo($"Marksman wave initialized | Zone={wave.SpawnAreaName} | EFT count={originalCount} | Final count={wave.BotsCount} | Start={wave.Time:F1}s");
            }
            requiredProfiles[wave.Difficulty] = requiredProfiles.GetValueOrDefault(wave.Difficulty) + wave.BotsCount;
        }

        foreach (var difficulty in correctedDifficulties)
        {
            var missing = requiredProfiles[difficulty];
            foreach (var profile in __instance.BotsCountProfiles)
            {
                if (profile.Role == WildSpawnType.marksman && profile.Difficulty == difficulty)
                {
                    missing -= profile.Limit;
                }
            }
            
            if (missing > 0)
            {
                __instance.BotsCountProfiles.Add(new CountTypeBotWave(missing, WildSpawnType.marksman, difficulty));
            }
        }
    }
}
