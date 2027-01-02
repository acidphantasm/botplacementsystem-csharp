using System.Reflection;
using BotPlacementSystemClient.Spawning;
using BotPlacementSystemClient.Utils;
using EFT;
using HarmonyLib;
using JsonType;
using SPTushonka.Reflection.Il2Cpp;
using SPTushonka.Reflection.Patching;
// ReSharper disable InconsistentNaming

namespace BotPlacementSystemClient.Patches;

internal class LocalRaidStartedPatch : ModulePatch
{
    internal static bool BotsDisabled
    {
        get; private set;
    }

    internal static bool IsTutorial { get; private set; }
    internal static bool IsTerminal { get; private set; }
    internal static bool UseVanillaSpawns
    {
        get => IsTutorial || BossSpawnScenarioInitPatch.UseVanillaSpawns;
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.DeclaredMethod(typeof(EftClientBackendSession), nameof(EftClientBackendSession.LocalRaidStarted));
    }

    [PatchPostfix]
    private static void PatchPostfix(LocalRaidSettings settings, ref Il2CppSystem.Threading.Tasks.Task<LocalSettings> __result)
    {
        __result = PrepareRaid(settings, __result).ToIl2Cpp();
    }

    private static async System.Threading.Tasks.Task<LocalSettings> PrepareRaid(LocalRaidSettings settings, Il2CppSystem.Threading.Tasks.Task<LocalSettings> request)
    {
        BotHostilityTracePatch.Reset();
        OpeningMarksmanWavePatch.Reset();
        
        var debugRaid = DebugMapLauncher.RequestedLocation != null;
        BotsDisabled = debugRaid && !DebugMapLauncher.BotsAllowed || TarkovApplication.Exist(out var current) && current.CurrentRaidSettings?.BotSettings.BotAmount == EFT.Bots.EBotAmount.NoBots;
        if (BotsDisabled)
        {
            Plugin.DebugLog?.LogInfo("No-bots raid: disabling PMC, scav and boss spawns.");
        }

        var result = await request.AsManaged();
        var source = result?.locationLoot;
        if (source != null)
        {
            IsTutorial = string.Equals(source.Id, "sandbox_start", System.StringComparison.OrdinalIgnoreCase);
            IsTerminal = string.Equals(source.Id, "terminal", System.StringComparison.OrdinalIgnoreCase);
            if (IsTutorial)
            {
                BossSpawnScenarioInitPatch.ResetRaid();
                return result;
            }

            if (debugRaid)
            {
                source.EscapeTimeLimit = DebugMapLauncher.RaidMinutes;
            }

            Utility.SetHalloweenInfection(source.Id);
            await BossSpawnScenarioInitPatch.LoadRaid(result.serverId);
            if (!UseVanillaSpawns)
            {
                await BossSpawnTracking.LoadFromServer();
            }

            if (!BotsDisabled && !UseVanillaSpawns && source.waves != null)
            {
                foreach (var wave in source.waves)
                {
                    if (wave.WildSpawnType == WildSpawnType.marksman)
                    {
                        OpeningMarksmanWavePatch.Remember(wave);
                        Plugin.DebugLog?.LogInfo($"Marksman wave received | Map={source.Id} | Zone={wave.SpawnPoints} | Count={wave.slots_min}-{wave.slots_max} | Start={wave.time_min}-{wave.time_max}s");
                    }
                }
            }
            
            ApplySpawnSettings(source, settings.selectedLocation);
            if (TarkovApplication.Exist(out var application))
            {
                var selected = application.CurrentRaidSettings?.SelectedLocation;
                if (selected != settings.selectedLocation)
                {
                    ApplySpawnSettings(source, selected);
                }
            }
        }

        return result;
    }

    private static void ApplySpawnSettings(LocationSettings.Location source, LocationSettings.Location target)
    {
        if (source == null || target == null || !string.Equals(source.Id, target.Id, System.StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        Plugin.DebugLog?.LogInfo($"{source.Id} refreshing spawn settings | Scav waves={target.waves?.Length} -> {source.waves?.Length} | Boss/PMC waves={target.BossLocationSpawn?.Length} -> {source.BossLocationSpawn?.Length} | Old spawn={source.OfflineOldSpawn} | New spawn={source.OfflineNewSpawn}");

        target.SpawnPointParams = source.SpawnPointParams;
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
