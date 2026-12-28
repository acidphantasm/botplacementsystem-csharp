using System;
using System.Reflection;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Il2Cpp;
using SPTushonka.Reflection.Patching;
using SPTushonka.Reflection.Utils;
using CancellationToken = Il2CppSystem.Threading.CancellationToken;
using Task = Il2CppSystem.Threading.Tasks.Task;
// ReSharper disable InconsistentNaming

namespace BotPlacementSystemClient.Patches;

internal class LocalGameMatchingPatch : ModulePatch
{
    [ThreadStatic]
    private static bool _startingMatching;

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.DeclaredMethod(typeof(TarkovApplication), nameof(TarkovApplication.LocalGameMatching));
    }

    [PatchPrefix]
    private static bool PatchPrefix(TarkovApplication __instance, TimeAndWeatherSettings timeAndWeather, bool inTransition, CancellationToken preparationCancellation, ref Task __result)
    {
        if (_startingMatching) return true;

        __result = RefreshAndStartMatching(__instance, timeAndWeather, inTransition, preparationCancellation).ToIl2Cpp();
        return false;
    }

    private static async System.Threading.Tasks.Task RefreshAndStartMatching(TarkovApplication application, TimeAndWeatherSettings timeAndWeather, bool inTransition, CancellationToken preparationCancellation)
    {
        var selected = application.CurrentRaidSettings.SelectedLocation;
        if (selected != null)
        {
            await BossSelectionPatch.LoadMap(selected.Id);
            var locations = await ClientAppUtils.GetClientApp().GetClientBackEndSession().GetLevelSettings().AsManaged();
            if (locations.locations.TryGetValue(selected._Id, out var current))
            {
                LocalRaidStartedPatch.ApplySpawnSettings(current, selected);
                LocalRaidStartedPatch.ApplySpawnSettings(current, application._localRaidSettings?.selectedLocation);
            }
            else
            {
                Plugin.LogSource.LogWarning($"Unable to refresh spawn settings for {selected.Id}");
            }
        }

        Task matching;
        try
        {
            _startingMatching = true;
            matching = application.LocalGameMatching(timeAndWeather, inTransition, preparationCancellation);
        }
        finally
        {
            _startingMatching = false;
        }
        await matching.AsManaged();
    }
}
