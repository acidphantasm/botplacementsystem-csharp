using BotPlacementSystemServer.Globals;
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
    public List<Wave> GetCustomMapData(string location)
    {
        return GetConfigValueForLocation(location);
    }

    private List<Wave> GetConfigValueForLocation(string location)
    {
        var scavSpawnInfo = new List<Wave>();
        if (ModConfig.Config.ScavConfig.StartingScavs.StartingMarksman)
        {
            var marksmanSpawn = GenerateStartingScavs(location, "marksman");
            if (marksmanSpawn.Any())
                scavSpawnInfo.AddRange(marksmanSpawn);
        }

        if (ModConfig.Config.ScavConfig.StartingScavs.Enable)
        {
            var assaultSpawn = GenerateStartingScavs(location, "assault", scavSpawnInfo.Count);
            if (assaultSpawn.Any())
                scavSpawnInfo.AddRange(assaultSpawn);
        }

        return scavSpawnInfo;
    }
    
    private List<Wave> GenerateStartingScavs(string location, string? botRole = "assault", int currentCount = 0)
    {
        var scavWaveSpawnInfo = new List<Wave>();


        if (!locationTable.GetDictionary().TryGetValue(locationTable.GetMappedKey(location), out var _))
        {
            logger.Error($"unable to find location: {location}");
            return scavWaveSpawnInfo;
        }

        if (!ModConfig.Config.ScavConfig.StartingScavs.MaxBotSpawns.TryGetValue(location, out var maxStartingSpawns))
        {
            logger.Error($"unable to find location MaxBotSpawns: {location}");
            return scavWaveSpawnInfo;
        }
        
        var availableSpawnZones = botRole == "assault"
            ? new ExhaustableArray<string>(GetNonMarksmanSpawnZones(location), randomUtil, cloner)
            : new ExhaustableArray<string>(GetMarksmanSpawnZones(location), randomUtil, cloner);

        var marksmanCount = 0;

        while (currentCount < maxStartingSpawns)
        {
            var scavDefaultData = cloner.Clone(ModConfig.ScavDefaults);
            var selectedSpawnZone =
                location.Contains("factory") || (botRole == "assault" && location.Contains("sandbox")) || location.Contains("labyrinth") || !availableSpawnZones.HasValues()
                    ? ""
                    : availableSpawnZones.GetRandomValue();

            if (botRole != "assault")
            {
                if (!availableSpawnZones.HasValues() && string.IsNullOrEmpty(selectedSpawnZone)) break;
                if (marksmanCount >= 3) break;
                marksmanCount++;
            }

            if (scavDefaultData is null) continue;
            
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

    private List<string>? GetMarksmanSpawnZones(string location)
    {
        return location switch
        {
            "bigmap" => ModConfig.MapZoneDefaults!.CustomsSnipeSpawnZones,
            "lighthouse" => ModConfig.MapZoneDefaults!.LighthouseSnipeSpawnZones,
            "sandbox" or "sandbox_high" => ModConfig.MapZoneDefaults!.GroundZeroSnipeSpawnZones,
            "shoreline" => ModConfig.MapZoneDefaults!.ShorelineSnipeSpawnZones,
            "tarkovstreets" => ModConfig.MapZoneDefaults!.StreetsSnipeSpawnZones,
            "woods" => ModConfig.MapZoneDefaults!.WoodsSnipeSpawnZones,
            _ => null
        };
    }

    private List<string>? GetNonMarksmanSpawnZones(string location)
    {
        return location switch
        {
            "bigmap" => ModConfig.MapZoneDefaults!.CustomsSpawnZones,
            "factory4_day" or "factory4_night" => ModConfig.MapZoneDefaults!.FactorySpawnZones,
            "interchange" => ModConfig.MapZoneDefaults!.InterchangeSpawnZones,
            "laboratory" => ModConfig.MapZoneDefaults!.LabsNonGateSpawnZones,
            "lighthouse" => ModConfig.MapZoneDefaults!.LighthouseNonWaterTreatmentSpawnZones,
            "rezervbase" => ModConfig.MapZoneDefaults!.ReserveSpawnZones,
            "sandbox" or "sandbox_high" => ModConfig.MapZoneDefaults!.GroundZeroSpawnZones,
            "shoreline" => ModConfig.MapZoneDefaults!.ShorelineSpawnZones,
            "tarkovstreets" => ModConfig.MapZoneDefaults!.StreetsSpawnZones,
            "woods" => ModConfig.MapZoneDefaults!.WoodsSpawnZones,
            "labyrinth" => ModConfig.MapZoneDefaults!.LabyrinthSpawnZones,
            _ => null
        };
    }
}