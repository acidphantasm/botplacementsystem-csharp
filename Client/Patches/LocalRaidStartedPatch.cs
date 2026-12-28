using System.Reflection;
using EFT;
using HarmonyLib;
using JsonType;
using SPTushonka.Reflection.Il2Cpp;
using SPTushonka.Reflection.Patching;
// ReSharper disable InconsistentNaming

namespace BotPlacementSystemClient.Patches;

internal class LocalRaidStartedPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.DeclaredMethod(typeof(EftClientBackendSession), nameof(EftClientBackendSession.LocalRaidStarted));
    }

    [PatchPostfix]
    private static void PatchPostfix(LocalRaidSettings settings, ref Il2CppSystem.Threading.Tasks.Task<LocalSettings> __result)
    {
        __result = ApplySpawnSettings(settings, __result).ToIl2Cpp();
    }

    private static async System.Threading.Tasks.Task<LocalSettings> ApplySpawnSettings(LocalRaidSettings settings, Il2CppSystem.Threading.Tasks.Task<LocalSettings> request)
    {
        var result = await request.AsManaged();
        var source = result?.locationLoot;
        if (source != null)
        {
            await BossSelectionPatch.LoadRaid(result.serverId);
        }
        
        ApplySpawnSettings(source, settings.selectedLocation);
        return result;
    }

    internal static void ApplySpawnSettings(LocationSettings.Location source, LocationSettings.Location target)
    {
        if (source == null || target == null || !string.Equals(source.Id, target.Id, System.StringComparison.OrdinalIgnoreCase))
            return;

        if (Plugin.DebugLogging)
            Plugin.LogSource.LogInfo($"{source.Id} refreshing spawn settings | Scav waves={target.waves?.Length} -> {source.waves?.Length} | Boss/PMC waves={target.BossLocationSpawn?.Length} -> {source.BossLocationSpawn?.Length} | Old spawn={source.OfflineOldSpawn} | New spawn={source.OfflineNewSpawn}");

        target.waves = source.waves;
        target.BossLocationSpawn = source.BossLocationSpawn;
        target.OldSpawn = source.OldSpawn;
        target.OfflineOldSpawn = source.OfflineOldSpawn;
        target.NewSpawn = source.NewSpawn;
        target.OfflineNewSpawn = source.OfflineNewSpawn;
        target.NonWaveGroupScenario = source.NonWaveGroupScenario;
        target.BotLocationModifier = source.BotLocationModifier;
        target.BotStart = source.BotStart;
        target.BotStop = source.BotStop;
        target.BotSpawnCountStep = source.BotSpawnCountStep;
        target.BotSpawnPeriodCheck = source.BotSpawnPeriodCheck;
        target.BotSpawnTimeOnMin = source.BotSpawnTimeOnMin;
        target.BotSpawnTimeOnMax = source.BotSpawnTimeOnMax;
        target.BotSpawnTimeOffMin = source.BotSpawnTimeOffMin;
        target.BotSpawnTimeOffMax = source.BotSpawnTimeOffMax;
    }
}
