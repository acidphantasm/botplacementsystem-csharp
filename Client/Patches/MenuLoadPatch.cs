using System.Reflection;
using Il2CppSystem.Threading.Tasks;
using BotPlacementSystemClient.Spawning;
using Comfort.Common;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using SPTushonka.Reflection.Il2Cpp;

namespace BotPlacementSystemClient.Patches;

using EFT;

public class MenuLoadPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.DeclaredMethod(typeof(EftClientBackendSession), nameof(EftClientBackendSession.RequestBuilds));
    }

    [PatchPostfix]
    public static async void Postfix(Task<IResult> __result)
    {
        await __result.AsManaged();
        await BossSpawnTracking.LoadFromServer();
    }
}