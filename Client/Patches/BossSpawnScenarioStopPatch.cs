using System.Reflection;
using BotPlacementSystemClient.Spawning;
using BotPlacementSystemClient.Utils;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace BotPlacementSystemClient.Patches;

internal class BossSpawnScenarioStopPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BossSpawnScenario), nameof(BossSpawnScenario.Stop));
    }

    [PatchPostfix]
    private static void PatchPostfix()
    {
        BotHostilityTracePatch.Reset();
        Utility.StoppedSpawner = Plugin.BotSpawnerInstance;
        PmcGroupSpawner.Initialized = false;
        Utility.Initialized = false;
        Utility.StopWaitingForHumanPlayer();
        
        if (!LocalRaidStartedPatch.BotsDisabled && !LocalRaidStartedPatch.UseVanillaSpawns)
        {
            BossSpawnTracking.EndRaidMergeData();
        }
    }
}
