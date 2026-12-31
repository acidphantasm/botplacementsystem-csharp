using System.Reflection;
using BotPlacementSystemClient.Spawning;
using BotPlacementSystemClient.Utils;
using Comfort.Common;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
// ReSharper disable InconsistentNaming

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
        {
            return;
        }

        if (AbpsConfig.DebugLogging.Value)
        {
            Plugin.LogSource.LogInfo($"Scav controller initialized | Bots enabled={botEnable} | Wave control={enableWaveControl}");
        }

        if (LocalRaidStartedPatch.BotsDisabled)
        {
            __instance.Disable();
            return;
        }

        if (LocalRaidStartedPatch.UseVanillaSpawns)
        {
            return;
        }

        if (botEnable && (Plugin.RaidSettings.DespawnScavs || Plugin.RaidSettings.DespawnPmcs))
        {
            Singleton<GameWorld>.Instance.GetOrAddComponent<BotDespawner>().Initialize(__instance);
        }

        if (!Utility.Initialized)
        {
            if (AbpsConfig.DebugLogging.Value)
            {
                Plugin.LogSource.LogInfo($"Resetting Cached Client Data");
            }

            Utility.InitializeSpawnPoints(__instance.BotSpawner._allBotZones);
            CentralScavWaves.CacheInsidePoints(__instance.BotSpawner._allBotZones);
        }


        if (PmcGroupSpawner.Initialized)
        {
            return;
        }

        Plugin.BotSpawnerInstance = __instance.BotSpawner;

        if (AbpsConfig.DebugLogging.Value)
        {
            Plugin.LogSource.LogInfo($"Resetting PmcGroupSpawner");
        }

        PmcGroupSpawner.InitializePmcSpawner(__instance.BotSpawner.BossSpawner, __instance.BotSpawner, __instance.BotSpawner._botCreator);
    }
}