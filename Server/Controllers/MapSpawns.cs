using System.Collections.Concurrent;
using SPTarkov.Common.Models.Logging;
using BotPlacementSystemServer.Globals;
using BotPlacementSystemServer.Models;
using BotPlacementSystemServer.Helpers;
using BotPlacementSystemServer.Service;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Utils.Cloners;
using SPTarkov.Server.Core.Models.Spt.Tables;

namespace BotPlacementSystemServer.Controllers;

[Injectable(InjectionType = InjectionType.Singleton, TypePriority = OnLoadOrder.PostLoad + 69420)]
public class MapSpawns(
    ISptLogger<MapSpawns> logger,
    BossSpawns bossSpawns,
    ScavSpawns scavSpawns,
    PmcSpawns pmcSpawns,
    VanillaAdjustments vanillaAdjustments,
    ICloner cloner,
    LocationTable locationTable,
    RaidLifecycleService raidLifecycleService)
    : IOnLoad
{
    public static string LocationKey(LocationTable locations, string map)
    {
        // SeasonBackport registers its location directly under this dictionary key.
        return map.Equals("end_of_line", StringComparison.OrdinalIgnoreCase) ? "end_of_line" : locations.GetMappedKey(map);
    }

    public static bool UsesNativeSpawns(string location)
    {
        return location.Equals("terminal", StringComparison.OrdinalIgnoreCase) || location.Equals("icebreaker", StringComparison.OrdinalIgnoreCase);
    }

    private readonly Dictionary<string, (ScavWaveConfig Timers, bool ReplaceBosses, bool AllowTriggers)> _nativeMapSettings = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _rebuildLock = new();
    private readonly ConcurrentDictionary<string, (List<BossLocationSpawn> Bots, List<Wave> Scavs, BossLimits Limits, PmcWavePreview Preview)> _raidWaves = new(StringComparer.OrdinalIgnoreCase);
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<LocationBase, BossLimits> _raidLimits = new();

    public PmcWavePreview? GetPmcWavePreview(string location)
    {
        return _raidWaves.TryGetValue(location, out var waves) ? waves.Preview : null;
    }

    public BossLimits GetRaidLimits(LocationBase location)
    {
        return _raidLimits.TryGetValue(location, out var limits) ? limits : new(ClientSettings: ModConfig.OriginalConfig.ClientSettings);
    }

    private Dictionary<string, Location> _locationData = new();

    public Task OnLoadAsync(CancellationToken token)
    {
        bossSpawns.LoadDefaults();
        ConfigureInitialData();

        ModConfig.ConfigChanged += ConfigureInitialData;
        raidLifecycleService.RaidFinished += RebuildMap;

        return Task.CompletedTask;
    }

    private void ConfigureInitialData()
    {
        _locationData = locationTable.GetDictionary();

        foreach (var map in BossSpawns.Maps.Keys)
        {
            if (UsesNativeSpawns(map))
            {
                continue;
            }

            var actualKey = LocationKey(locationTable, map);
            vanillaAdjustments.FixPmcHostility(_locationData[actualKey].Base);
        }

        vanillaAdjustments.CheckAndAddScavBrainTypes();
        vanillaAdjustments.DisableVanillaSettings();
        foreach (var map in BossSpawns.Maps.Keys)
        {
            RebuildMap(map);
        }
    }

    private void RebuildMap(string location)
    {
        location = location.ToLowerInvariant();
        if (!BossSpawns.Maps.ContainsKey(location))
        {
            return;
        }

        lock (_rebuildLock)
        {
            var map = _locationData[LocationKey(locationTable, location)].Base;
            var config = ModConfig.OriginalConfig;
            if (UsesNativeSpawns(location))
            {
                BuildNativeMapAdditions(location, map, config);
                return;
            }

            var waves = config.ScavConfig.GetMapWaves(location);
            switch (waves.Enable)
            {
                case true when config.ScavConfig.StartingScavs.Enable:
                    vanillaAdjustments.EnableAllSpawnSystems(map);
                    break;
                case false when config.ScavConfig.StartingScavs.Enable:
                    vanillaAdjustments.DisableNewSpawnSystem(map);
                    break;
                case false when !config.ScavConfig.StartingScavs.Enable:
                    vanillaAdjustments.DisableAllSpawnSystems(map);
                    break;
                case true when !config.ScavConfig.StartingScavs.Enable:
                    vanillaAdjustments.DisableOldSpawnSystem(map);
                    break;
            }

            vanillaAdjustments.AdjustNewWaveSettings(map, waves);
            
            var settings = config.BossMaps.GetValueOrDefault(location) ?? new BossMapSettings();
            var bots = bossSpawns.GetCustomMapData(location, settings);
            
            bots.AddRange(pmcSpawns.GetCustomMapData(location, map.EscapeTimeLimit, config, out var preview));

            var scavs = scavSpawns.GetCustomMapData(location, config.ScavConfig.StartingScavs);
            _raidWaves[location] = (bots, scavs, new BossLimits(settings.MaximumEncounters, settings.Groups, [.. ModConfig.BotRoleNames.Keys.Where(BotNames.CanManage)], config.ClientSettings), preview);
            
            ApplyRaidWaves(location, map, false);
        }
    }

    private void BuildNativeMapAdditions(string location, LocationBase map, AbpsConfig config)
    {
        var settings = config.BossMaps.GetValueOrDefault(location) ?? new BossMapSettings();
        var editBosses = settings.ClearRegular || !settings.AllowTriggers || settings.Overrides.Count > 0;
        var bots = bossSpawns.GetCustomMapData(location, settings, editBosses);
        bots.AddRange(pmcSpawns.GetCustomMapData(location, map.EscapeTimeLimit, config, out var preview));
        
        var scavs = scavSpawns.GetCustomMapData(location, config.ScavConfig.StartingScavs);
        var timers = config.ScavConfig.GetMapWaves(location);
        var enableWaves = timers.Enable;
        var manageSpawns = bots.Count > 0 || scavs.Count > 0 || enableWaves || editBosses || settings.MaximumEncounters.HasValue || settings.Groups.Count > 0;
        var limits = new BossLimits(settings.MaximumEncounters, settings.Groups, [.. ModConfig.BotRoleNames.Keys.Where(BotNames.CanManage)], config.ClientSettings,
            UseVanillaSpawns: !manageSpawns, UseVanillaScavWaves: !enableWaves);
        
        _nativeMapSettings[location] = (timers, editBosses, settings.AllowTriggers);
        _raidWaves[location] = (bots, scavs, limits, preview);
    }

    public void RefreshCachedRaid(string location, LocationBase locationBase)
    {
        lock (_rebuildLock)
        {
            if (UsesNativeSpawns(location) && _raidWaves.TryGetValue(location, out var additions))
            {
                var limits = additions.Limits;
                var nativeSettings = _nativeMapSettings[location];
                if (nativeSettings.ReplaceBosses)
                {
                    locationBase.BossLocationSpawn.RemoveAll(wave => wave.BossName != null && ModConfig.BossWaveDefaults!.ContainsKey(wave.BossName) || !nativeSettings.AllowTriggers && BossSpawns.IsTrigger(wave));
                }
                locationBase.BossLocationSpawn.AddRange(cloner.Clone(additions.Bots)!);

                if (additions.Scavs.Count > 0)
                {
                    if (!locationBase.OfflineOldSpawn)
                    {
                        locationBase.Waves = [];
                    }
                    
                    locationBase.Waves.AddRange(cloner.Clone(additions.Scavs)!);
                    locationBase.OldSpawn = true;
                    locationBase.OfflineOldSpawn = true;
                }

                if (!limits.UseVanillaScavWaves)
                {
                    locationBase.NewSpawn = true;
                    locationBase.OfflineNewSpawn = true;
                    vanillaAdjustments.AdjustNewWaveSettings(locationBase, nativeSettings.Timers);
                }

                _raidLimits.AddOrUpdate(locationBase, limits);
                return;
            }

            if (!_raidWaves.TryGetValue(location, out var current) || !_raidLimits.TryGetValue(locationBase, out var prepared) || ReferenceEquals(current.Limits, prepared))
            {
                return;
            }

            var map = _locationData[LocationKey(locationTable, location)].Base;
            locationBase.OldSpawn = map.OldSpawn;
            locationBase.OfflineOldSpawn = map.OfflineOldSpawn;
            locationBase.NewSpawn = map.NewSpawn;
            locationBase.OfflineNewSpawn = map.OfflineNewSpawn;
            locationBase.BotStart = map.BotStart;
            locationBase.BotStop = map.BotStop;
            locationBase.BotSpawnTimeOnMin = map.BotSpawnTimeOnMin;
            locationBase.BotSpawnTimeOnMax = map.BotSpawnTimeOnMax;
            locationBase.BotSpawnTimeOffMin = map.BotSpawnTimeOffMin;
            locationBase.BotSpawnTimeOffMax = map.BotSpawnTimeOffMax;
            locationBase.BotSpawnCountStep = map.BotSpawnCountStep;
            locationBase.BotSpawnPeriodCheck = map.BotSpawnPeriodCheck;
            locationBase.NonWaveGroupScenario.Chance = map.NonWaveGroupScenario.Chance;
            locationBase.BotLocationModifier.NonWaveSpawnBotsLimitPerPlayer = map.BotLocationModifier.NonWaveSpawnBotsLimitPerPlayer;
            locationBase.BotLocationModifier.NonWaveSpawnBotsLimitPerPlayerPvE = map.BotLocationModifier.NonWaveSpawnBotsLimitPerPlayerPvE;
            
            ApplyRaidWaves(location, locationBase);
        }
    }

    public bool ApplyRaidWaves(string location, LocationBase locationBase, bool logRaid = true)
    {
        if (UsesNativeSpawns(location) || !_raidWaves.TryGetValue(location, out var waves))
        {
            return false;
        }

        var ignoredBots = (locationBase.BossLocationSpawn ?? []).Where(wave => BotNames.IsIgnored(wave.BossName));
        var ignoredScavs = (locationBase.Waves ?? []).Where(wave => BotNames.IsIgnored(wave.WildSpawnType.ToString())).ToList();
        locationBase.BossLocationSpawn = [.. cloner.Clone(waves.Bots)!, .. ignoredBots];
        locationBase.Waves = [.. cloner.Clone(waves.Scavs)!, .. ignoredScavs];
        
        if (ignoredScavs.Count > 0)
        {
            locationBase.OldSpawn = true;
            locationBase.OfflineOldSpawn = true;
        }
        
        if (logRaid)
        {
            _raidLimits.AddOrUpdate(locationBase, waves.Limits);
            logger.Info($"[ABPS] {location} raid | Starting scav waves={locationBase.Waves.Count} | Old spawn={locationBase.OldSpawn}/{locationBase.OfflineOldSpawn} | New spawn={locationBase.NewSpawn}/{locationBase.OfflineNewSpawn} | Spawn window={locationBase.BotStart}-{locationBase.BotStop}s");
        }
        
        return true;
    }
}
