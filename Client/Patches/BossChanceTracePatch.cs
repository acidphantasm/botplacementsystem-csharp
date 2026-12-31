using System.Reflection;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
// ReSharper disable InconsistentNaming

namespace BotPlacementSystemClient.Patches;

internal class BossChanceTracePatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BossLocationSpawn), nameof(BossLocationSpawn.CalculateChance));
    }

    [PatchPostfix]
    private static void PatchPostfix(BossLocationSpawn __instance)
    {
        if (AbpsConfig.DebugLogging.Value && BossSelectionPatch.CanManage(__instance.BossName))
        {
            Plugin.LogSource.LogInfo($"Boss chance result | Role={__instance.BossName} | Zones={__instance.BossZone} | Trigger={__instance.TriggerId} | Time={__instance.Time} | Chance={__instance.BossChance}% | ShallSpawn={__instance.ShallSpawn}");
        }
    }
}
