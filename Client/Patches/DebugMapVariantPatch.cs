using System.Reflection;
using BotPlacementSystemClient.Utils;
using EFT;
using HarmonyLib;
using JsonType;
using SPTushonka.Reflection.Patching;

namespace BotPlacementSystemClient.Patches;

internal class DebugMapVariantPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.DeclaredMethod(typeof(LocationLevelVariants), nameof(LocationLevelVariants.ApplyLevelVariantResolution));
    }

    [PatchPostfix]
    private static void PatchPostfix(RaidSettings raidSettings)
    {
        var requested = DebugMapLauncher.RequestedLocation;
        if (requested == null || !TarkovApplication.Exist(out var application) || raidSettings != application.CurrentRaidSettings || raidSettings.SelectedLocation == requested)
        {
            return;
        }

        Plugin.LogSource.LogInfo($"Debug raid keeping requested location {requested.Id} after level selection picked {raidSettings.SelectedLocation?.Id}");
        raidSettings.SelectedLocation = requested;
    }
}
