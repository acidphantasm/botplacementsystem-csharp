using System.Reflection;
using BotPlacementSystemClient.Spawning;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
// ReSharper disable InconsistentNaming

namespace BotPlacementSystemClient.Patches;

internal class IsPlayerEnemyPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotsGroup), nameof(BotsGroup.IsEnemy));
    }

    [PatchPrefix]
    private static bool PatchPrefix(BotsGroup __instance, IPlayer __0, ref bool __result)
    {
        if (LocalRaidStartedPatch.UseVanillaSpawns || !PmcGroupSpawner.TryGetSquadHostility(__instance, __0, out var status))
        {
            return true;
        }

        __result = status == BotHostilityStatus.Enemy;
        return false;
    }
}
