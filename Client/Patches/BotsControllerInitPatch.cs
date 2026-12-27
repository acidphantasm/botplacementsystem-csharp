using System.Reflection;
using BotPlacementSystemClient.Spawning;
using BotPlacementSystemClient.Utils;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace BotPlacementSystemClient.Patches;

internal class BotsControllerInitPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotsController), nameof(BotsController.Init));
    }

    [PatchPostfix]
    private static void PatchPostfix(BotsController __instance, bool botEnable, bool enableWaveControl)
    {
        if (__instance == null)
            return;

        if (Plugin.DebugLogging)
            Plugin.LogSource.LogInfo($"Scav controller initialized | Bots enabled={botEnable} | Wave control={enableWaveControl}");

        if (!Utility.Initialized)
        {
            if (Plugin.DebugLogging)
                Plugin.LogSource.LogInfo($"Resetting Cached Client Data");
                
            Utility.InitializeSpawnPoints(__instance.BotSpawner._allBotZones);
        }
            
            
        if (!PmcGroupSpawner.Initialized)
        {
            Plugin.BotSpawnerInstance = __instance.BotSpawner;
                
            if (Plugin.DebugLogging)
                Plugin.LogSource.LogInfo($"Resetting PmcGroupSpawner");
                
            PmcGroupSpawner.InitializePmcSpawner(__instance.BotSpawner.BossSpawner, __instance.BotSpawner, __instance.BotSpawner._botCreator);
        }
    }
}