using System.Collections.Concurrent;
using SPTarkov.Common.Models.Logging;
using BotPlacementSystemServer.Globals;
using BotPlacementSystemServer.Models;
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
    public static int MaxTimedWaves
    {
        get => ModConfig.Config.MaxTimedWaves;
    }

    private readonly List<string> _validMaps = [.. BossSpawns.Maps.Keys];

    private readonly Lock _rebuildLock = new();
    private readonly ConcurrentDictionary<string, (List<BossLocationSpawn> Bots, List<Wave> Scavs, BossLimits Limits)> _raidWaves = new(StringComparer.OrdinalIgnoreCase);
    private readonly System.Runtime.CompilerServices.ConditionalWeakTable<LocationBase, BossLimits> _raidLimits = new();
    public Dictionary<string, BossLimits> GetMapLimits() => _raidWaves.ToDictionary(x => x.Key, x => x.Value.Limits);
    public BossLimits GetRaidLimits(LocationBase location) => _raidLimits.TryGetValue(location, out var limits) ? limits : new();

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
        
        foreach (var map in _validMaps)
        {
            var actualKey = locationTable.GetMappedKey(map);
            switch (ModConfig.Config.ScavConfig.Waves.Enable)
            {
                case true when ModConfig.Config.ScavConfig.StartingScavs.Enable:
                    vanillaAdjustments.EnableAllSpawnSystems(_locationData[actualKey].Base);
                    break;
                case false when ModConfig.Config.ScavConfig.StartingScavs.Enable:
                    vanillaAdjustments.DisableNewSpawnSystem(_locationData[actualKey].Base);
                    break;
                case false when !ModConfig.Config.ScavConfig.StartingScavs.Enable:
                    vanillaAdjustments.DisableAllSpawnSystems(_locationData[actualKey].Base);
                    break;
                case true when !ModConfig.Config.ScavConfig.StartingScavs.Enable:
                    vanillaAdjustments.DisableOldSpawnSystem(_locationData[actualKey].Base);
                    break;
            }

            vanillaAdjustments.RemoveExistingWaves(_locationData[actualKey].Base);
            vanillaAdjustments.FixPmcHostility(_locationData[actualKey].Base);
            vanillaAdjustments.AdjustNewWaveSettings(_locationData[actualKey].Base);
        }

        vanillaAdjustments.CheckAndAddScavBrainTypes();
        vanillaAdjustments.DisableVanillaSettings();
        foreach (var map in _validMaps)
        {
            RebuildMap(map);
        }
    }

    private void RebuildMap(string location)
    {
        if (!_validMaps.Contains(location)) return;

        lock (_rebuildLock)
        {
            var map = _locationData[locationTable.GetMappedKey(location)].Base;
            var settings = ModConfig.OriginalConfig.BossMaps.GetValueOrDefault(location) ?? new BossMapSettings();
            var bots = bossSpawns.GetCustomMapData(location, settings);
            bots.AddRange(pmcSpawns.GetCustomMapData(location, map.EscapeTimeLimit));

            var scavSettings = ModConfig.Config.ScavConfig.Waves;
            var allowScavs = (location != "laboratory" || scavSettings.AllowScavsOnLaboratory) && (location != "labyrinth" || scavSettings.AllowScavsOnLabyrinth);
            var scavs = allowScavs ? scavSpawns.GetCustomMapData(location) : [];
            _raidWaves[location] = (bots, scavs, new BossLimits(settings.MaximumEncounters, settings.Groups));
            ApplyRaidWaves(location, map, false);
        }
    }

    public bool ApplyRaidWaves(string location, LocationBase locationBase, bool logRaid = true)
    {
        if (!_raidWaves.TryGetValue(location, out var waves))
        {
            return false;
        }

        locationBase.BossLocationSpawn = cloner.Clone(waves.Bots)!;
        locationBase.Waves = cloner.Clone(waves.Scavs)!;
        if (logRaid)
        {
            _raidLimits.AddOrUpdate(locationBase, waves.Limits);
            logger.Info($"[ABPS] {location} raid | Starting scav waves={locationBase.Waves.Count} | Old spawn={locationBase.OldSpawn}/{locationBase.OfflineOldSpawn} | New spawn={locationBase.NewSpawn}/{locationBase.OfflineNewSpawn} | Spawn window={locationBase.BotStart}-{locationBase.BotStop}s");
        }
        return true;
    }
}