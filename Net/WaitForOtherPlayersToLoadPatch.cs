using System.Threading.Tasks;
using Fika.Core.Main.GameMode;
using HarmonyLib;
// ReSharper disable InconsistentNaming

namespace BotPlacementSystemNet;

[HarmonyPatch(typeof(HostGameController), nameof(HostGameController.WaitForOtherPlayersToLoad))]
internal static class WaitForOtherPlayersToLoadPatch
{
    [HarmonyPostfix]
    private static void Postfix(ref Task __result)
    {
        __result = HumanStartSync.WaitForHumanStarts(__result);
    }
}
