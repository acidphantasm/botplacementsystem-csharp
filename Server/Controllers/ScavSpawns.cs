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

    private List<Wave> GenerateStartingScavs(string location, ScavStartingConfig settings, string? botRole = "assault", int currentCount = 0)
    {
        var scavWaveSpawnInfo = new List<Wave>();
        
        if (!locationTable.GetDictionary().TryGetValue(MapSpawns.LocationKey(locationTable, location), out var _))
        {
            logger.Error($"unable to find location: {location}");
            return scavWaveSpawnInfo;
        }

        if (!settings.MaxBotSpawns.TryGetValue(location, out var maxStartingSpawns))
        {
            logger.Error($"unable to find location MaxBotSpawns: {location}");
            return scavWaveSpawnInfo;
        }

        var isMarksman = botRole == "marksman";
        var zones = GetScavZones(location, isMarksman).Select(zone => zone.Name).ToList();
        if (zones.Count == 0)
        {
            return scavWaveSpawnInfo;
        }

        var availableSpawnZones = new ExhaustableArray<string>(zones, randomUtil, cloner);

        while (currentCount < maxStartingSpawns)
        {
            if (isMarksman && (scavWaveSpawnInfo.Count >= 3 || !availableSpawnZones.HasValues()))
            {
                break;
            }

            if (!availableSpawnZones.HasValues())
            {
                availableSpawnZones = new ExhaustableArray<string>(zones, randomUtil, cloner);
            }
            
            var selectedSpawnZone = availableSpawnZones.GetRandomValue();
            var scavDefaultData = cloner.Clone(ModConfig.ScavDefaults);
            if (scavDefaultData is null)
            {
                continue;
            }

            scavDefaultData.SlotsMin = botRole == "assault" ? 0 : 1;
            scavDefaultData.SlotsMax = botRole == "assault" ? 1 : 2;
            scavDefaultData.TimeMin = botRole == "assault" ? 3 : -1;
            scavDefaultData.TimeMax = botRole == "assault" ? 5 : -1;
            scavDefaultData.Number = currentCount;
            scavDefaultData.WildSpawnType = botRole == "assault" ? WildSpawnType.assault : WildSpawnType.marksman;
            scavDefaultData.IsPlayers = botRole == "assault" && randomUtil.GetChance100(10); // <- This doesn't actually matter because the client handles it in this version
            scavDefaultData.SpawnPoints = selectedSpawnZone;

            currentCount++;
            scavWaveSpawnInfo.Add(scavDefaultData);
        }

        return scavWaveSpawnInfo;
    }
}