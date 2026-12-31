using System.Reflection;
using EFT.Game.Spawning;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
// ReSharper disable InconsistentNaming

namespace BotPlacementSystemClient.Patches;

internal class MovedSpawnPointPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.DeclaredMethod(typeof(SpawnPointMarker), nameof(SpawnPointMarker.FixParams));
    }

    [PatchPostfix]
    private static void PatchPostfix(SpawnPointMarker __instance)
    {
        if (BossSpawnScenarioInitPatch.IsMovedSpawnPoint(__instance.Id))
        {
            __instance.transform.SetPositionAndRotation(__instance.SpawnPoint.Position, __instance.SpawnPoint.Rotation);
        }
    }
}
