using BotPlacementSystemServer.Globals;
using BotPlacementSystemServer.Models;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Utils.Cloners;
using SPTarkov.Server.Core.Utils.Collections;

namespace BotPlacementSystemServer.Controllers;

using SPTarkov.Common.Models.Logging;
using SPTarkov.Server.Core.Models.Spt.Tables;

[Injectable]
public class ScavSpawns(
    ISptLogger<ScavSpawns> logger,
    ICloner cloner,
    RandomUtil randomUtil,
    LocationTable locationTable)
{
    public List<Wave> GetCustomMapData(string location, ScavStartingConfig settings)
    {
        return GetConfigValueForLocation(location, settings);
    }

    private List<Wave> GetConfigValueForLocation(string location, ScavStartingConfig settings)
    {
        var scavSpawnInfo = new List<Wave>();
        if (settings.StartingMarksman)
        {
            var marksmanSpawn = GenerateStartingScavs(location, settings, "marksman");
            if (marksmanSpawn.Any())
            {
                scavSpawnInfo.AddRange(marksmanSpawn);
            }
        }

        if (settings.Enable)
        {
            var assaultSpawn = GenerateStartingScavs(location, settings, "assault", scavSpawnInfo.Count);
            if (assaultSpawn.Any())
            {
                scavSpawnInfo.AddRange(assaultSpawn);
            }
        }

        return scavSpawnInfo;
    }

    public static IEnumerable<BossZoneEntry> GetScavZones(string location, bool isMarksman)
    {
        var catalog = ModConfig.BossZones[location];
        var zones = catalog.Zones.Where(zone => zone.IsSnipeZone == isMarksman);
        if (!location.Equals("end_of_line", StringComparison.OrdinalIgnoreCase))
        {
            return zones;
        }

        var botZones = catalog.SpawnPoints.Where(point => (point.CategoryMask & 2) != 0)
            .Select(point => point.BotZoneName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return zones.Where(zone => botZones.Contains(zone.Name));
    }

    public static List<string> GetEligibleSniperZones(string location)
    {
        if (!ModConfig.BossZones.TryGetValue(location, out var catalog))
        {
            return [];
        }

        var sniperZones = catalog.Zones.Where(zone => zone.IsSnipeZone == true).Select(zone => zone.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var eligibleZones = new List<string>();
        foreach (var point in catalog.SpawnPoints)
        {
            if ((point.CategoryMask & 2) != 0 && point.BotZoneName != null && sniperZones.Remove(point.BotZoneName))
            {
                eligibleZones.Add(point.BotZoneName);
            }
        }
        
        return eligibleZones;
    }

    private List<Wave> GenerateStartingScavs(string location, ScavStartingConfig settings, string botRole, int firstWaveNumber = 0)
    {
        var scavWaveSpawnInfo = new List<Wave>();
        
        if (!locationTable.GetDictionary().TryGetValue(MapSpawns.LocationKey(locationTable, location), out var _))
        {
            logger.Error($"unable to find location: {location}");
            return scavWaveSpawnInfo;
        }

        var isMarksman = botRole == "marksman";
        var zones = isMarksman ? GetEligibleSniperZones(location) : GetScavZones(location, false).Select(zone => zone.Name).ToList();
        if (zones.Count == 0)
        {
            return scavWaveSpawnInfo;
        }

        var availableSpawnZones = new ExhaustableArray<string>(zones, randomUtil, cloner);

        var waveCount = isMarksman ? Math.Min(settings.MaxStartingMarksmen, zones.Count) : settings.MaxBotSpawns;
        while (scavWaveSpawnInfo.Count < waveCount)
        {
            if (!availableSpawnZones.HasValues())
            {
                availableSpawnZones = new ExhaustableArray<string>(zones, randomUtil, cloner);
            }
            
            var selectedSpawnZone = availableSpawnZones.GetRandomValue();
            var scavDefaultData = cloner.Clone(ModConfig.ScavDefaults);
            if (scavDefaultData is null)
            {
                break;
            }

            scavDefaultData.SlotsMin = botRole == "assault" ? 0 : 1;
            scavDefaultData.SlotsMax = 1;
            scavDefaultData.TimeMin = StartingScavSchedule.EarliestSeconds;
            scavDefaultData.TimeMax = StartingScavSchedule.LatestSeconds;
            scavDefaultData.Number = firstWaveNumber + scavWaveSpawnInfo.Count;
            scavDefaultData.WildSpawnType = botRole == "assault" ? WildSpawnType.assault : WildSpawnType.marksman;
            scavDefaultData.IsPlayers = botRole == "assault" && randomUtil.GetChance100(10); // <- This doesn't actually matter because the client handles it in this version
            scavDefaultData.SpawnPoints = selectedSpawnZone;

            scavWaveSpawnInfo.Add(scavDefaultData);
        }

        return scavWaveSpawnInfo;
    }
}