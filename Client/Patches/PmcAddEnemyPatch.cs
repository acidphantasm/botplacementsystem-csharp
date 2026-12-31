using System.Reflection;
using EFT;
using BotPlacementSystemClient.Spawning;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
// ReSharper disable InconsistentNaming

namespace BotPlacementSystemClient.Patches;

internal class PmcAddEnemyPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotGroupHostility), nameof(BotGroupHostility.UpdatePlayerHostilityCollection));
    }

    [PatchPrefix]
    private static void PatchPrefix(BotGroupHostility __instance, IPlayer player, ref HostilityEvaluationResult status)
    {
        if (LocalRaidStartedPatch.UseVanillaSpawns)
        {
            return;
        }

        if (status.Hostility != BotHostilityStatus.DeadTarget
            && PmcGroupSpawner.TryGetSquadHostility(__instance.OwnedGroup, player, out var squadStatus)
            && status.Hostility != squadStatus)
        {
            status = new HostilityEvaluationResult(squadStatus, "ABPS");
        }
    }
}
