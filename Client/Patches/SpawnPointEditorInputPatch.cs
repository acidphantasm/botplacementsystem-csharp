using System.Reflection;
using BotPlacementSystemClient.Utils;
using EFT.InputSystem;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using Il2CppSystem.Collections.Generic;
using SPTushonka.Reflection.Patching;

namespace BotPlacementSystemClient.Patches;

internal class SpawnPointEditorInputPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.DeclaredMethod(typeof(InputNodeAbstract), nameof(InputNodeAbstract.TranslateInput));
    }

    [PatchPrefix]
    private static void PatchPrefix(List<ECommand> __0, ref Il2CppStructArray<float> __1)
    {
        if (!SpawnPointAuthor.BlockRaidInput)
        {
            return;
        }
        __0?.Clear();

        if (__1 == null)
        {
            return;
        }

        for (var i = 0; i < __1.Length; i++)
        {
            __1[i] = 0f;
        }
    }

    [PatchPostfix]
    private static void PatchPostfix(ref ECursorResult __2)
    {
        if (SpawnPointAuthor.EditingCluster)
        {
            __2 = ECursorResult.ShowCursor;
        }
    }
}
