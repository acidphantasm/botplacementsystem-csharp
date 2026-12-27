using System.Reflection;
using EFT;
using HarmonyLib;
using SPT.Reflection.Patching;

namespace BotPlacementSystemClient.Patches;

internal class PmcAddEnemyPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotsGroup), nameof(BotsGroup.AddEnemy));
    }

    [PatchPrefix]
    private static bool PatchPrefix(BotsGroup __instance, IPlayer person, ref bool __result)
    {
        if (IsPlayerEnemyPatch.IsProtectedPmcTarget(__instance, person))
        {
            __result = false;
            return false;
        }

        return true;
    }
}
