using System.Collections.Generic;

namespace BotPlacementSystemServer.Models;

[System.Flags]
public enum PmcWavePool
{
    None = 0,
    Player = 1,
    Fallback = 2,
    Both = Player | Fallback
}

public sealed record SpawnClusterOptions(bool AllowWaves = true, int MinimumPlayerDistance = 0, string Name = "")
{
    public static string Key(string cluster, string pointId)
    {
        return string.IsNullOrWhiteSpace(cluster) ? "point:" + pointId : "cluster:" + cluster;
    }
}

public readonly record struct ScavSpacing(int Regular, int Hotzone, float? Pmc = null)
{
    public static ScavSpacing ForMap(string map)
    {
        var smallMap = map.Contains("factory") || map.Contains("sandbox") || map.Contains("labyrinth") || map.Contains("laboratory");
        return new ScavSpacing(smallMap ? 20 : 40, 10);
    }
}

public class RaidClientSettings
{
    public Dictionary<string, ScavSpacing> ScavSpacingByMap { get; set; } = [];

    public ScavSpacing GetScavSpacing(string map)
    {
        if (ScavSpacingByMap.TryGetValue(map, out var spacing))
        {
            return spacing;
        }

        return ScavSpacing.ForMap(map);
    }

    public float GetScavDistanceFromPmcs(string mapName)
    {
        if (ScavSpacingByMap.TryGetValue(mapName, out var spacing) && spacing.Pmc.HasValue)
        {
            return spacing.Pmc.Value;
        }

        return GetBaseScavDistanceFromPmcs(mapName);
    }

    public float GetBaseScavDistanceFromPmcs(string mapName)
    {
        return mapName switch
        {
            "bigmap" => CustomsScavSpawnDistanceCheck,
            "factory4_day" or "factory4_night" => FactoryScavSpawnDistanceCheck,
            "factory_event" => FactoryEventScavSpawnDistanceCheck,
            "interchange" => InterchangeScavSpawnDistanceCheck,
            "laboratory" => LabsScavSpawnDistanceCheck,
            "laboratory_dark" => LaboratoryDarkScavSpawnDistanceCheck,
            "laboratory_event" => LaboratoryEventScavSpawnDistanceCheck,
            "lighthouse" => LighthouseScavSpawnDistanceCheck,
            "rezervbase" => ReserveScavSpawnDistanceCheck,
            "sandbox" or "sandbox_high" => GroundZeroScavSpawnDistanceCheck,
            "shoreline" => ShorelineScavSpawnDistanceCheck,
            "tarkovstreets" => StreetsScavSpawnDistanceCheck,
            "woods" => WoodsScavSpawnDistanceCheck,
            "icebreaker" => IcebreakerScavSpawnDistanceCheck,
            "end_of_line" => EndOfLineScavSpawnDistanceCheck,
            "terminal" => TerminalScavSpawnDistanceCheck,
            "labyrinth" => LabyrinthScavSpawnDistanceCheck,
            _ => 10f,
        };
    }

    public Dictionary<string, PmcPositionSelection> StartingPmcPositions { get; set; } = [];

    public int CustomsMapLimit { get; set; } = 23;

    public int FactoryMapLimit { get; set; } = 13;

    public int InterchangeMapLimit { get; set; } = 22;

    public int LabsMapLimit { get; set; } = 19;

    public int LighthouseMapLimit { get; set; } = 22;

    public int ReserveMapLimit { get; set; } = 22;

    public int GroundZeroMapLimit { get; set; } = 16;

    public int ShorelineMapLimit { get; set; } = 22;

    public int StreetsMapLimit { get; set; } = 23;

    public int WoodsMapLimit { get; set; } = 22;

    public int FactoryEventMapLimit { get; set; } = 13;
    public int LaboratoryDarkMapLimit { get; set; } = 19;

    public int LaboratoryEventMapLimit { get; set; } = 19;
    public int IcebreakerMapLimit { get; set; } = 20;
    public int TerminalMapLimit { get; set; } = 22;

    public int EndOfLineMapLimit { get; set; } = 25;
    public int LabyrinthMapLimit { get; set; } = 13;

    public bool RegressiveChances { get; set; }

    public bool ProgressiveChances { get; set; }

    public int ChanceStep { get; set; } = 5;

    public int MinimumChance { get; set; } = 5;

    public int MaximumChance { get; set; } = 100;

    public bool PmcSpawnAnywhere { get; set; }

    public float CustomsPmcSpawnDistanceCheck { get; set; } = 100f;

    public float FactoryPmcSpawnDistanceCheck { get; set; } = 30f;

    public float InterchangePmcSpawnDistanceCheck { get; set; } = 125f;

    public float LabsPmcSpawnDistanceCheck { get; set; } = 40f;

    public float LighthousePmcSpawnDistanceCheck { get; set; } = 125f;

    public float ReservePmcSpawnDistanceCheck { get; set; } = 70f;

    public float GroundZeroPmcSpawnDistanceCheck { get; set; } = 65f;

    public float ShorelinePmcSpawnDistanceCheck { get; set; } = 120f;

    public float StreetsPmcSpawnDistanceCheck { get; set; } = 100f;

    public float WoodsPmcSpawnDistanceCheck { get; set; } = 135f;

    public float FactoryEventPmcSpawnDistanceCheck { get; set; } = 30f;
    public float LaboratoryDarkPmcSpawnDistanceCheck { get; set; } = 40f;

    public float LaboratoryEventPmcSpawnDistanceCheck { get; set; } = 40f;
    public float IcebreakerPmcSpawnDistanceCheck { get; set; } = 50f;
    public float TerminalPmcSpawnDistanceCheck { get; set; } = 50f;

    public float EndOfLinePmcSpawnDistanceCheck { get; set; } = 50f;
    public float LabyrinthPmcSpawnDistanceCheck { get; set; } = 20f;

    public int SoftCap { get; set; } = 3;

    public int PScavChance { get; set; } = 20;

    public int ZoneScavCap { get; set; } = 2;

    private static readonly Dictionary<string, string[]> DefaultHotzones = new()
    {
        {"rezervbase", ["ZoneSubStorage", "ZoneBarrack"]},
        {"shoreline", ["ZonePort", "ZoneSmuglers"]},
        {"lighthouse", ["Zone_LongRoad"]},
        {"interchange", ["ZoneCenter"]},
        {"bigmap", ["ZoneDormitory", "ZoneGasStation", "ZoneOldAZS"]},
        {"tarkovstreets", ["ZoneConcordia_1"]},
        {"woods", ["ZoneHouse"]}
    };

    public Dictionary<string, string[]> HotzoneSelections { get; set; } = [];
    public Dictionary<string, ScavWaveArea> ScavWaveAreas { get; set; } = [];

    public static string[] GetDefaultHotzones(string map)
    {
        return DefaultHotzones.GetValueOrDefault(map) ?? [];
    }

    public string[] GetHotzones(string map)
    {
        return HotzoneSelections.GetValueOrDefault(map) ?? GetDefaultHotzones(map);
    }

    public bool EnableHotzones { get; set; } = true;

    public int HotzoneScavCap { get; set; } = 4;

    public int HotzoneScavChance { get; set; } = 35;

    public float CustomsScavSpawnDistanceCheck { get; set; } = 40f;

    public float FactoryScavSpawnDistanceCheck { get; set; } = 25f;

    public float InterchangeScavSpawnDistanceCheck { get; set; } = 45f;

    public float LabsScavSpawnDistanceCheck { get; set; } = 40f;

    public float LighthouseScavSpawnDistanceCheck { get; set; } = 45f;

    public float ReserveScavSpawnDistanceCheck { get; set; } = 45f;

    public float GroundZeroScavSpawnDistanceCheck { get; set; } = 45f;

    public float ShorelineScavSpawnDistanceCheck { get; set; } = 45f;

    public float StreetsScavSpawnDistanceCheck { get; set; } = 45f;

    public float WoodsScavSpawnDistanceCheck { get; set; } = 45f;

    public float FactoryEventScavSpawnDistanceCheck { get; set; } = 30f;
    public float LaboratoryDarkScavSpawnDistanceCheck { get; set; } = 40f;

    public float LaboratoryEventScavSpawnDistanceCheck { get; set; } = 40f;
    public float IcebreakerScavSpawnDistanceCheck { get; set; } = 45f;
    public float TerminalScavSpawnDistanceCheck { get; set; } = 45f;

    public float EndOfLineScavSpawnDistanceCheck { get; set; } = 45f;
    public float LabyrinthScavSpawnDistanceCheck { get; set; } = 45f;

    public bool DespawnScavs { get; set; }

    public float ScavDespawnDistance { get; set; } = 250f;

    public float ScavDespawnTimer { get; set; } = 300f;

    public bool DespawnPmcs { get; set; }

    public float PmcDespawnDistance { get; set; } = 250f;

    public float PmcDespawnTimer { get; set; } = 300f;

    public double ConnectedPlayerTimeout { get; set; } = 3.0;

    public int ConnectedPlayerCheckTimer { get; set; } = 250;

    public static float GetPmcDistanceFromScavs(string mapName)
    {
        return mapName is "factory4_day" or "factory4_night" or "factory_event" or "laboratory_dark" or "laboratory_event" or "laboratory" or "labyrinth" ? 20f : 50f;
    }

    public float GetPmcSpawnDistance(string mapName)
    {
        return mapName switch
        {
            "bigmap" => CustomsPmcSpawnDistanceCheck,
            "factory4_day" or "factory4_night" => FactoryPmcSpawnDistanceCheck,
            "factory_event" => FactoryEventPmcSpawnDistanceCheck,
            "interchange" => InterchangePmcSpawnDistanceCheck,
            "laboratory" => LabsPmcSpawnDistanceCheck,
            "laboratory_dark" => LaboratoryDarkPmcSpawnDistanceCheck,
            "laboratory_event" => LaboratoryEventPmcSpawnDistanceCheck,
            "lighthouse" => LighthousePmcSpawnDistanceCheck,
            "rezervbase" => ReservePmcSpawnDistanceCheck,
            "sandbox" or "sandbox_high" => GroundZeroPmcSpawnDistanceCheck,
            "shoreline" => ShorelinePmcSpawnDistanceCheck,
            "tarkovstreets" => StreetsPmcSpawnDistanceCheck,
            "woods" => WoodsPmcSpawnDistanceCheck,
            "icebreaker" => IcebreakerPmcSpawnDistanceCheck,
            "end_of_line" => EndOfLinePmcSpawnDistanceCheck,
            "terminal" => TerminalPmcSpawnDistanceCheck,
            "labyrinth" => LabyrinthPmcSpawnDistanceCheck,
            _ => 50f,
        };
    }
}

public class PmcPositionSelection
{
    public bool Enabled
    {
        get; set;
    }

    public List<string> PointIds { get; set; } = [];
}
