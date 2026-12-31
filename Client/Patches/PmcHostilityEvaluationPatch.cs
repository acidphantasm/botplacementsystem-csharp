using System.Reflection;
using BotPlacementSystemClient.Spawning;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
// ReSharper disable InconsistentNaming

namespace BotPlacementSystemClient.Patches;

internal class PmcHostilityEvaluationPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotHostilityService), nameof(BotHostilityService.EvaluateHostility), [typeof(BotGroupInnerHostilityData), typeof(BotHostilityData)]);
    }

    [PatchPostfix]
    private static void PatchPostfix(BotGroupInnerHostilityData __0, BotHostilityData __1, ref HostilityEvaluationResult __result)
    {
        ApplySquadHostility(__0, __1.Player, ref __result);
    }

    internal static void ApplySquadHostility(BotGroupInnerHostilityData groupData, IPlayer player, ref HostilityEvaluationResult result)
    {
        if (LocalRaidStartedPatch.UseVanillaSpawns || groupData.InitialBotRole is not (WildSpawnType.pmcBEAR or WildSpawnType.pmcUSEC) || result.Hostility == BotHostilityStatus.DeadTarget)
        {
            return;
        }

        var group = groupData.OwnedGroup.TryCast<BotsGroup>();
        if (group != null && player != null && PmcGroupSpawner.TryGetSquadHostility(group, player, out var squadStatus) && result.Hostility != squadStatus)
        {
            result = new HostilityEvaluationResult(squadStatus, "ABPS");
        }
    }
}

internal class PmcPlayerHostilityEvaluationPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotHostilityService), nameof(BotHostilityService.EvaluateHostility), [typeof(BotGroupInnerHostilityData), typeof(PlayerHostilityData)]);
    }

    [PatchPostfix]
    private static void PatchPostfix(BotGroupInnerHostilityData __0, PlayerHostilityData __1, ref HostilityEvaluationResult __result)
    {
        PmcHostilityEvaluationPatch.ApplySquadHostility(__0, __1.Player, ref __result);
    }
}
