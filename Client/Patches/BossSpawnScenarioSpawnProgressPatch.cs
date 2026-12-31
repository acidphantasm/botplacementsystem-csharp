using System;
using System.Reflection;
using BotPlacementSystemClient.Spawning;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using SPTushonka.Reflection.Patching;
using static BotPlacementSystemClient.Spawning.BossSpawnTracking;

namespace BotPlacementSystemClient.Patches;

internal class BossSpawnScenarioSpawnProgressPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BossSpawnScenario), nameof(BossSpawnScenario.Create));
    }

    [PatchPrefix]
    private static void PatchPrefix(Il2CppReferenceArray<BossLocationSpawn> bossWaves)
    {
        if (LocalRaidStartedPatch.BotsDisabled || LocalRaidStartedPatch.UseVanillaSpawns)
        {
            return;
        }

        if (!Plugin.RaidSettings.ProgressiveChances && !Plugin.RaidSettings.RegressiveChances)
        {
            return;
        }

        foreach (var wave in bossWaves)
        {
            if (!BossSpawnScenarioInitPatch.CanManage(wave.BossName) || BossSpawnScenarioInitPatch.IsTrigger(wave) || wave.BossChance <= 0)
            {
                continue;
            }

            var currentBossLocationSpawn = wave;
            var bossName = currentBossLocationSpawn.BossType.ToString();

            if (!TrackedBosses.Contains(currentBossLocationSpawn.BossType))
            {
                continue;
            }

            if (currentBossLocationSpawn.BossChance >= 99.9f)
            {
                Plugin.LogSource.LogInfo($"{bossName} is 100% chance. Skipping progressive/regressive changes. Probably a weekly boss? Or you set it to 100% in the config.");
                continue;
            }

            if (BossInfoForProfile.TryGetValue(bossName, out var info))
            {
                var didBossSpawnLastRaid = info.SpawnedLastRaid;

                if (didBossSpawnLastRaid)
                {
                    info.Chance = Plugin.RaidSettings.RegressiveChances ? Math.Max(Plugin.RaidSettings.MinimumChance, info.Chance - Plugin.RaidSettings.ChanceStep) : Plugin.RaidSettings.MinimumChance;

                    currentBossLocationSpawn.BossChance = info.Chance;
                    Plugin.LogSource.LogInfo($"{bossName} spawned last raid. New Chance: {currentBossLocationSpawn.BossChance}");
                }
                else if (Plugin.RaidSettings.ProgressiveChances)
                {
                    info.Chance = Math.Min(Plugin.RaidSettings.MaximumChance, info.Chance + Plugin.RaidSettings.ChanceStep);
                    currentBossLocationSpawn.BossChance = info.Chance;
                    Plugin.LogSource.LogInfo($"{bossName} did not spawn last raid. New Chance: {currentBossLocationSpawn.BossChance}");
                }

                info.SpawnedLastRaid = false;
            }
            else
            {
                var initialChance = UnityEngine.Mathf.RoundToInt(currentBossLocationSpawn.BossChance);

                Plugin.LogSource.LogInfo($"Storing {bossName} with existing chance {initialChance}");

                CustomizedObject values = new CustomizedObject
                {
                    SpawnedLastRaid = false,
                    Chance = initialChance
                };

                BossInfoForProfile.Add(bossName, values);
            }
        }
    }
}