using System.Reflection;
using EFT;
using BotPlacementSystemClient.Spawning;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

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
        var group = __instance.OwnedGroup;
        if (status.Hostility == BotHostilityStatus.DeadTarget) return;

        if (IsPlayerEnemyPatch.IsProtectedPmcTarget(group, player) ||
            PmcGroupSpawner.AllPmcGroups.TryGetValue(group._initialBot.ProfileId, out var followers) &&
            (player.Profile.ProfileId == group._initialBot.ProfileId || followers.Contains(player.Profile.ProfileId)))
        {
            status = new HostilityEvaluationResult(BotHostilityStatus.Ally, "ABPS");
        }
    }
}
