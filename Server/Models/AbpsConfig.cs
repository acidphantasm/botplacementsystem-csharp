using System.Text.Json.Serialization;
using SPTarkov.Server.Core.Models.Eft.Common;

namespace BotPlacementSystemServer.Models;

public record AbpsConfig
{
    public RaidClientSettings ClientSettings { get; set; } = new();

    public const int MaxTimedWavesLimit = 128;

    public Dictionary<string, BossMapSettings> BossMaps { get; set; } = [];

    public int MaxTimedWaves
    {
        get => _maxTimedWaves;
        set => _maxTimedWaves = Math.Clamp(value, 1, MaxTimedWavesLimit);
    }
    private int _maxTimedWaves = 32;
    public Dictionary<string, double> PmcDifficulty
    {
        get; set;
    } = new()
    {
        { "easy", 10 },
        { "normal", 50 },
        { "hard", 30 },
        { "impossible", 10 }
    };

    public PmcTypeChance PmcType { get; set; } = new();

    public PmcConfig PmcConfig
    {
        get; set;
    } = new()
    {
        StartingPmcs = new PmcStartingConfig
        {
            Enable = true,
            IgnoreMaxBotCaps = true,
            GroupChance = 20,
            MaxFollowerCount = 2,
            MaxGroupCount = 3,
            MapLimits = new ValidLocationsMinMax
            {
                Customs = new PmcCountRange { Min = 8, Max = 10 },
                Factory4Day = new PmcCountRange { Min = 5, Max = 7 },
                Factory4Night = new PmcCountRange { Min = 5, Max = 7 },
                Interchange = new PmcCountRange { Min = 9, Max = 13 },
                Laboratory = new PmcCountRange { Min = 7, Max = 9 },
                Lighthouse = new PmcCountRange { Min = 7, Max = 10 },
                Reserve = new PmcCountRange { Min = 8, Max = 10 },
                GroundZero = new PmcCountRange { Min = 8, Max = 11 },
                GroundZeroHigh = new PmcCountRange { Min = 8, Max = 11 },
                Shoreline = new PmcCountRange { Min = 9, Max = 13 },
                TarkovStreets = new PmcCountRange { Min = 7, Max = 10 },
                Woods = new PmcCountRange { Min = 9, Max = 13 },
                FactoryEvent = new PmcCountRange { Min = 5, Max = 7 },
                LaboratoryDark = new PmcCountRange { Min = 7, Max = 9 },
                LaboratoryEvent = new PmcCountRange { Min = 7, Max = 9 },
                Icebreaker = new PmcCountRange { Min = 0, Max = 0 },
                Terminal = new PmcCountRange { Min = 0, Max = 0 },
                Labyrinth = new PmcCountRange { Min = 0, Max = 0 }
            }
        },
        Waves = new PmcWaveDefaults
        {
            IgnoreMaxBotCaps = false,
            GroupChance = 10,
            MaxFollowerCount = 1,
            MaxGroupCount = 2,
            MaxBotsPerWave = 4,
            DelayBeforeFirstWave = 500,
            SecondsBetweenWaves = 360,
            StopWavesBeforeEndOfRaidLimit = 300
        }
    };

    public ScavConfig ScavConfig
    {
        get; set;
    } = new()
    {
        StartingScavs = new ScavStartingConfig
        {
            Enable = true,
            MaxBotSpawns = new ValidLocationInt
            {
                Customs = 5,
                Factory4Day = 3,
                Factory4Night = 3,
                Interchange = 5,
                Laboratory = 0,
                Lighthouse = 5,
                Reserve = 5,
                GroundZero = 5,
                GroundZeroHigh = 5,
                Shoreline = 5,
                TarkovStreets = 5,
                Woods = 5,
                FactoryEvent = 3,
                LaboratoryDark = 0,
                LaboratoryEvent = 0,
                Icebreaker = 0,
                Terminal = 0,
                Labyrinth = 0
            },
            StartingMarksman = true
        },
        Waves = new ScavWaveDefaults
        {
            StartSpawns = 100,
            StopSpawns = 180,
            ActiveTimeMin = 180,
            ActiveTimeMax = 240,
            QuietTimeMin = 120,
            QuietTimeMax = 180,
            CheckToSpawnTimer = 15,
            PendingBotsToTrigger = 1,
            NonWaveSpawnBotsLimitPerPlayer = 30
        }
    };

    public DebugSettings DebugSettings { get; set; } = new();

    public ConfigAppSettings ConfigAppSettings
    {
        get; set;
    } = new()
    {
        ShowUndo = true,
        ShowDefault = false,
        DisableAnimations = false,
        AllowUpdateChecks = false
    };
}

public record PmcTypeChance
{
    public double UsecChance { get; set; } = 50;
}
public record DebugSettings
{
    public bool ShowPmcSpawnPoints { get; set; }
    public bool ShowScavSpawnPoints { get; set; }
    public bool ShowBossSpawnPoints { get; set; }
}

public record ConfigAppSettings
{
    public bool ShowUndo
    {
        get; set;
    }

    public bool ShowDefault
    {
        get; set;
    }

    public bool DisableAnimations
    {
        get; set;
    }

    public bool AllowUpdateChecks
    {
        get; set;
    }
}

public record PmcCountRange
{
    public int Min
    {
        get; set;
    }
    public int Max
    {
        get; set;
    }
}

public class ValidLocationsMinMax
{
    public required PmcCountRange Customs
    {
        get; set;
    }

    public required PmcCountRange Factory4Day
    {
        get; set;
    }

    public required PmcCountRange Factory4Night
    {
        get; set;
    }

    public required PmcCountRange Interchange
    {
        get; set;
    }

    public required PmcCountRange Laboratory
    {
        get; set;
    }

    public required PmcCountRange Lighthouse
    {
        get; set;
    }

    public required PmcCountRange Reserve
    {
        get; set;
    }

    public required PmcCountRange GroundZero
    {
        get; set;
    }

    public required PmcCountRange GroundZeroHigh
    {
        get; set;
    }

    public required PmcCountRange Shoreline
    {
        get; set;
    }

    public required PmcCountRange TarkovStreets
    {
        get; set;
    }

    public required PmcCountRange Woods
    {
        get; set;
    }

    public required PmcCountRange FactoryEvent
    {
        get; set;
    }

    public required PmcCountRange LaboratoryDark
    {
        get; set;
    }

    public required PmcCountRange LaboratoryEvent
    {
        get; set;
    }

    public required PmcCountRange Icebreaker
    {
        get; set;
    }

    public PmcCountRange EndOfLine { get; set; } = new() { Min = 4, Max = 10 };

    public required PmcCountRange Terminal
    {
        get; set;
    }

    public required PmcCountRange Labyrinth
    {
        get; set;
    }

    public PmcCountRange this[string key]
    {
        get => key.ToLowerInvariant() switch
        {
            "bigmap" => Customs,
            "factory4_day" => Factory4Day,
            "factory4_night" => Factory4Night,
            "interchange" => Interchange,
            "laboratory" => Laboratory,
            "lighthouse" => Lighthouse,
            "rezervbase" => Reserve,
            "sandbox" => GroundZero,
            "sandbox_high" => GroundZeroHigh,
            "shoreline" => Shoreline,
            "tarkovstreets" => TarkovStreets,
            "woods" => Woods,
            "factory_event" => FactoryEvent,
            "laboratory_dark" => LaboratoryDark,
            "laboratory_event" => LaboratoryEvent,
            "icebreaker" => Icebreaker,
            "end_of_line" => EndOfLine,
            "terminal" => Terminal,
            "labyrinth" => Labyrinth,
            _ => throw new KeyNotFoundException($"Map key '{key}' not found.")
        };
        set
        {
            switch (key.ToLowerInvariant())
            {
                case "bigmap":
                    Customs = value;
                    break;
                case "factory4_day":
                    Factory4Day = value;
                    break;
                case "factory4_night":
                    Factory4Night = value;
                    break;
                case "interchange":
                    Interchange = value;
                    break;
                case "laboratory":
                    Laboratory = value;
                    break;
                case "lighthouse":
                    Lighthouse = value;
                    break;
                case "rezervbase":
                    Reserve = value;
                    break;
                case "sandbox":
                    GroundZero = value;
                    break;
                case "sandbox_high":
                    GroundZeroHigh = value;
                    break;
                case "shoreline":
                    Shoreline = value;
                    break;
                case "tarkovstreets":
                    TarkovStreets = value;
                    break;
                case "woods":
                    Woods = value;
                    break;
                case "factory_event":
                    FactoryEvent = value;
                    break;
                case "laboratory_dark":
                    LaboratoryDark = value;
                    break;
                case "laboratory_event":
                    LaboratoryEvent = value;
                    break;
                case "icebreaker":
                    Icebreaker = value;
                    break;
                case "end_of_line":
                    EndOfLine = value;
                    break;
                case "terminal":
                    Terminal = value;
                    break;
                case "labyrinth":
                    Labyrinth = value;
                    break;
                default:
                    throw new KeyNotFoundException($"Map key '{key}' not found.");
            }
        }
    }
}

public class ValidLocationInt
{
    public int Customs
    {
        get; set;
    }

    public int Factory4Day
    {
        get; set;
    }

    public int Factory4Night
    {
        get; set;
    }

    public int Interchange
    {
        get; set;
    }

    public int Laboratory
    {
        get; set;
    }

    public int Lighthouse
    {
        get; set;
    }

    public int Reserve
    {
        get; set;
    }

    public int GroundZero
    {
        get; set;
    }

    public int GroundZeroHigh
    {
        get; set;
    }

    public int Shoreline
    {
        get; set;
    }

    public int TarkovStreets
    {
        get; set;
    }

    public int Woods
    {
        get; set;
    }

    public int FactoryEvent
    {
        get; set;
    }

    public int LaboratoryDark
    {
        get; set;
    }

    public int LaboratoryEvent
    {
        get; set;
    }

    public int Icebreaker
    {
        get; set;
    }

    public int EndOfLine { get; set; }

    public int Terminal
    {
        get; set;
    }

    public int Labyrinth
    {
        get; set;
    }

    [JsonIgnore]
    public int this[string key]
    {
        get => key.ToLowerInvariant() switch
        {
            "bigmap" => Customs,
            "factory4_day" => Factory4Day,
            "factory4_night" => Factory4Night,
            "interchange" => Interchange,
            "laboratory" => Laboratory,
            "lighthouse" => Lighthouse,
            "rezervbase" => Reserve,
            "sandbox" => GroundZero,
            "sandbox_high" => GroundZeroHigh,
            "shoreline" => Shoreline,
            "tarkovstreets" => TarkovStreets,
            "woods" => Woods,
            "factory_event" => FactoryEvent,
            "laboratory_dark" => LaboratoryDark,
            "laboratory_event" => LaboratoryEvent,
            "icebreaker" => Icebreaker,
            "end_of_line" => EndOfLine,
            "terminal" => Terminal,
            "labyrinth" => Labyrinth,
            _ => throw new KeyNotFoundException($"Map key '{key}' not found.")
        };
        set
        {
            switch (key.ToLowerInvariant())
            {
                case "bigmap":
                    Customs = value;
                    break;
                case "factory4_day":
                    Factory4Day = value;
                    break;
                case "factory4_night":
                    Factory4Night = value;
                    break;
                case "interchange":
                    Interchange = value;
                    break;
                case "laboratory":
                    Laboratory = value;
                    break;
                case "lighthouse":
                    Lighthouse = value;
                    break;
                case "rezervbase":
                    Reserve = value;
                    break;
                case "sandbox":
                    GroundZero = value;
                    break;
                case "sandbox_high":
                    GroundZeroHigh = value;
                    break;
                case "shoreline":
                    Shoreline = value;
                    break;
                case "tarkovstreets":
                    TarkovStreets = value;
                    break;
                case "woods":
                    Woods = value;
                    break;
                case "factory_event":
                    FactoryEvent = value;
                    break;
                case "laboratory_dark":
                    LaboratoryDark = value;
                    break;
                case "laboratory_event":
                    LaboratoryEvent = value;
                    break;
                case "icebreaker":
                    Icebreaker = value;
                    break;
                case "end_of_line":
                    EndOfLine = value;
                    break;
                case "terminal":
                    Terminal = value;
                    break;
                case "labyrinth":
                    Labyrinth = value;
                    break;
                default:
                    throw new KeyNotFoundException($"Map key '{key}' not found.");
            }
        }
    }

    public bool TryGetValue(string key, out int value)
    {
        try
        {
            value = this[key];
            return true;
        }
        catch
        {
            value = default;
            return false;
        }
    }
}


public record WaveConfig : PmcWaveDefaults
{
    public WaveConfig()
    {
    }

    public WaveConfig(PmcWaveDefaults defaults) : base(defaults)
    {
    }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<PmcTimedWave>? Schedule
    {
        get; set;
    }

    public bool Enable
    {
        get; set;
    }
}

public record PmcWaveDefaults
{
    public bool IgnoreMaxBotCaps
    {
        get; set;
    }

    public int GroupChance
    {
        get; set;
    }

    public int MaxFollowerCount
    {
        get; set;
    }

    public int MaxGroupCount
    {
        get; set;
    }

    public int MinBotsPerWave { get; set; } = 1;

    public int MaxBotsPerWave
    {
        get; set;
    }

    public int DelayBeforeFirstWave
    {
        get; set;
    }

    public int SecondsBetweenWaves
    {
        get; set;
    }

    public int StopWavesBeforeEndOfRaidLimit
    {
        get; set;
    }
}

public record PmcTimedWave(int Time, int MinPmcs, int MaxPmcs, int MinGroups, int MaxGroups);

public record PmcStartingConfig
{
    public bool Enable
    {
        get; set;
    }

    public bool IgnoreMaxBotCaps
    {
        get; set;
    }

    public int GroupChance
    {
        get; set;
    }

    public int MaxFollowerCount
    {
        get; set;
    }

    public int MaxGroupCount
    {
        get; set;
    }

    public required ValidLocationsMinMax MapLimits
    {
        get; set;
    }
}

public record ScavWaveConfig : ScavWaveDefaults
{
    public ScavWaveConfig()
    {
    }

    public ScavWaveConfig(ScavWaveDefaults defaults) : base(defaults)
    {
    }

    public bool Enable
    {
        get; set;
    }
}

public record ScavWaveDefaults
{
    public int StartSpawns
    {
        get; set;
    }

    public int StopSpawns
    {
        get; set;
    }

    public int ActiveTimeMin
    {
        get; set;
    }

    public int ActiveTimeMax
    {
        get; set;
    }

    public int QuietTimeMin
    {
        get; set;
    }

    public int QuietTimeMax
    {
        get; set;
    }

    public int CheckToSpawnTimer
    {
        get; set;
    }

    public int PendingBotsToTrigger
    {
        get; set;
    }

    public int NonWaveSpawnBotsLimitPerPlayer
    {
        get; set;
    }
}

public record ScavStartingConfig
{
    public bool Enable
    {
        get; set;
    }

    public required ValidLocationInt MaxBotSpawns
    {
        get; set;
    }

    public bool StartingMarksman
    {
        get; set;
    }
}

public record ScavConfig
{
    private static readonly Dictionary<string, ScavWaveConfig> MapPresets = new()
    {
        ["bigmap"] = WavePreset(activeMin: 160, quietMin: 160),
        ["factory4_day"] = FactoryWavePreset(),
        ["factory4_night"] = FactoryWavePreset(),
        ["factory_event"] = FactoryWavePreset(),
        ["sandbox"] = WavePreset(),
        ["sandbox_high"] = WavePreset(),
        ["interchange"] = WavePreset(quietMin: 120),
        ["lighthouse"] = WavePreset(activeMin: 160, quietMin: 160, quietMax: 220),
        ["rezervbase"] = WavePreset(limitPerPlayer: 25),
        ["shoreline"] = WavePreset(),
        ["tarkovstreets"] = WavePreset(quietMin: 170, quietMax: 260),
        ["woods"] = WavePreset()
    };

    public Dictionary<string, ScavWaveConfig> ScavWavesByMap { get; set; } =
        MapPresets.ToDictionary(pair => pair.Key, pair => pair.Value with { });

    private static ScavWaveConfig FactoryWavePreset()
    {
        return WavePreset(activeMin: 45, activeMax: 80, quietMin: 120, limitPerPlayer: 15);
    }

    private static ScavWaveConfig WavePreset(int activeMin = 180, int activeMax = 240, int quietMin = 180,
        int quietMax = 240, int limitPerPlayer = 30)
    {
        return new ScavWaveConfig
        {
            Enable = true,
            StartSpawns = 100,
            StopSpawns = 480,
            ActiveTimeMin = activeMin,
            ActiveTimeMax = activeMax,
            QuietTimeMin = quietMin,
            QuietTimeMax = quietMax,
            CheckToSpawnTimer = 15,
            PendingBotsToTrigger = 1,
            NonWaveSpawnBotsLimitPerPlayer = limitPerPlayer
        };
    }

    public ScavWaveConfig GetMapWaves(string map)
    {
        return ScavWavesByMap.GetValueOrDefault(map) ?? GetMapDefaults(map);
    }

    public ScavWaveConfig GetMapDefaults(string map)
    {
        if (MapPresets.TryGetValue(map, out var preset))
        {
            return preset with { };
        }

        var enabled = map switch
        {
            "end_of_line" or "icebreaker" or "terminal" or "labyrinth" or "laboratory" or "laboratory_dark" or "laboratory_event" => false,
            _ => true
        };

        if (map is "labyrinth" or "laboratory" or "laboratory_dark" or "laboratory_event")
        {
            return new ScavWaveConfig(Waves)
            {
                Enable = enabled,
                ActiveTimeMin = 45,
                ActiveTimeMax = 75,
                QuietTimeMin = 120,
                QuietTimeMax = 240,
                CheckToSpawnTimer = 15,
                PendingBotsToTrigger = 1
            };
        }

        return new ScavWaveConfig(Waves) { Enable = enabled };
    }

    public required ScavStartingConfig StartingScavs
    {
        get; set;
    }

    public required ScavWaveDefaults Waves
    {
        get; set;
    }
}

public record PmcConfig
{
    public required PmcStartingConfig StartingPmcs
    {
        get; set;
    }

    public Dictionary<string, WaveConfig> WavesByMap { get; set; } = [];

    public WaveConfig GetMapWaves(string map)
    {
        if (WavesByMap.TryGetValue(map, out var settings))
        {
            return settings;
        }
        return new WaveConfig(Waves)
        {
            Enable = false,
            MaxBotsPerWave = map is "factory4_day" or "factory4_night" or "factory_event" or "labyrinth" ? Math.Clamp(Waves.MaxBotsPerWave - 2, 0, 2) : Waves.MaxBotsPerWave
        };
    }

    public required PmcWaveDefaults Waves
    {
        get; set;
    }
}

public class BossWaveDefaults : Dictionary<string, BossLocationSpawn>
{
}

public class MapBossSpawnDefaults : Dictionary<string, List<BossLocationSpawn>>
{
}

public record HostilityDefaults : AdditionalHostilitySettings
{
}

public record PmcDefaults
{
    [JsonPropertyName("pmcUSEC")]
    public required List<BossLocationSpawn> PmcUsec
    {
        get; set;
    }

    [JsonPropertyName("pmcBEAR")]
    public required List<BossLocationSpawn> PmcBear
    {
        get; set;
    }
}

public record ScavDefaults : Wave
{
}
