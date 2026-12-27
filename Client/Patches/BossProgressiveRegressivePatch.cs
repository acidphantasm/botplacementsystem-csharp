using System;
using System.Reflection;
using System.Threading;
using BotPlacementSystemClient.Spawning;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace BotPlacementSystemClient.Patches;

internal class BossProgressiveRegressivePatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotSpawner), nameof(BotSpawner.ActivateBotFromPool));
    }

    [PatchPostfix]
    private static void PatchPostfix(BotCreationData data)
    {
        if (!data.Profiles[0].Info.Settings.Role.IsBoss())
        {
            return;
        }
        
        var bossName = data.Profiles[0].Info.Settings.Role;
        if (!BossSpawnTracking.TrackedBosses.Contains(bossName) || (!Plugin.ProgressiveChances && !Plugin.RegressiveChances))
        {
            return;
        }
        Plugin.LogSource.LogInfo($"Saving boss as spawned: {bossName}");
        BossSpawnTracking.UpdateBossSpawnChance(bossName);
    }
}