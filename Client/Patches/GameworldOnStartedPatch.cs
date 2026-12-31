using System.Reflection;
using BotPlacementSystemClient.Utils;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
// ReSharper disable InconsistentNaming

namespace BotPlacementSystemClient.Patches;

internal class GameworldOnStartedPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(GameWorld), nameof(GameWorld.OnGameStarted));
    }

    [PatchPostfix]
    private static void PatchPostfix(GameWorld __instance)
    {
        if (__instance == null)
        {
            return;
        }

        __instance.GetOrAddComponent<SpawnPointEditor>();
        var overlay = __instance.GetOrAddComponent<SpawnPointGetter>();
        overlay.ListenForTriggers();
        overlay.enabled = AbpsConfig.ShowSpawnPoints.Value;
    }
}
