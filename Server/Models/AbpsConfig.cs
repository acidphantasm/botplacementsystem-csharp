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
            MapLimits = new ValidLocationsMinMax
            {
                Customs = new PmcMapStartingSettings { Min = 8, Max = 10 },
                Factory4Day = new PmcMapStartingSettings { Min = 5, Max = 7 },
                Factory4Night = new PmcMapStartingSettings { Min = 5, Max = 7 },
                Interchange = new PmcMapStartingSettings { Min = 9, Max = 13 },
                Laboratory = new PmcMapStartingSettings { Min = 7, Max = 9 },
                Lighthouse = new PmcMapStartingSettings { Min = 7, Max = 10 },
                Reserve = new PmcMapStartingSettings { Min = 8, Max = 10 },
                GroundZero = new PmcMapStartingSettings { Min = 8, Max = 11 },
                GroundZeroHigh = new PmcMapStartingSettings { Min = 8, Max = 11 },
                Shoreline = new PmcMapStartingSettings { Min = 9, Max = 13 },
                TarkovStreets = new PmcMapStartingSettings { Min = 7, Max = 10 },
                Woods = new PmcMapStartingSettings { Min = 9, Max = 13 },
                FactoryEvent = new PmcMapStartingSettings { Min = 5, Max = 7 },
                LaboratoryDark = new PmcMapStartingSettings { Min = 7, Max = 9 },
                LaboratoryEvent = new PmcMapStartingSettings { Min = 7, Max = 9 },
                Icebreaker = new PmcMapStartingSettings { Enable = false, Min = 5, Max = 7 },
                Terminal = new PmcMapStartingSettings { Enable = false, Min = 5, Max = 7 },
                Labyrinth = new PmcMapStartingSettings { Enable = false, Min = 5, Max = 7 }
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
        Waves = new ScavWaveDefaults
        {
            StartSpawns = ScavConfig.DefaultWaveStartSeconds,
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

public record PmcMapStartingSettings
{
    public bool IgnoreMaxBotCaps { get; set; } = true;
    public int GroupChance { get; set; } = 20;
    public int MaxFollowerCount { get; set; } = 2;
    public int MaxGroupCount { get; set; } = 3;

    public bool Enable { get; set; } = true;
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
    public required PmcMapStartingSettings Customs
    {
        get; set;
    }

    public required PmcMapStartingSettings Factory4Day
    {
        get; set;
    }

    public required PmcMapStartingSettings Factory4Night
    {
        get; set;
    }

    public required PmcMapStartingSettings Interchange
    {
        get; set;
    }

    public required PmcMapStartingSettings Laboratory
    {
        get; set;
    }

    public required PmcMapStartingSettings Lighthouse
    {
        get; set;
    }

    public required PmcMapStartingSettings Reserve
    {
        get; set;
    }

    public required PmcMapStartingSettings GroundZero
    {
        get; set;
    }

    public required PmcMapStartingSettings GroundZeroHigh
    {
        get; set;
    }

    public required PmcMapStartingSettings Shoreline
    {
        get; set;
    }

    public required PmcMapStartingSettings TarkovStreets
    {
        get; set;
    }

    public required PmcMapStartingSettings Woods
    {
        get; set;
    }

    public required PmcMapStartingSettings FactoryEvent
    {
        get; set;
    }

    public required PmcMapStartingSettings LaboratoryDark
    {
        get; set;
    }

    public required PmcMapStartingSettings LaboratoryEvent
    {
        get; set;
    }

    public required PmcMapStartingSettings Icebreaker
    {
        get; set;
    }

    public PmcMapStartingSettings EndOfLine { get; set; } = new() { Min = 4, Max = 10 };

    public required PmcMapStartingSettings Terminal
    {
        get; set;
    }

    public required PmcMapStartingSettings Labyrinth
    {
        get; set;
    }

    public PmcMapStartingSettings this[string key]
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
    public bool Enable { get; set; }
    public int MaxBotSpawns { get; set; }
    public bool StartingMarksman { get; set; }
    public int MaxStartingMarksmen { get; set; } = 2;
}

public record ScavConfig
{
    internal const int DefaultWaveStartSeconds = 180;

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
            StartSpawns = DefaultWaveStartSeconds,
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

    public Dictionary<string, ScavStartingConfig> StartingScavsByMap { get; set; } = new()
    {
        ["bigmap"] = new() { Enable = true, MaxBotSpawns = 4, StartingMarksman = true },
        ["factory4_day"] = new() { Enable = true, MaxBotSpawns = 3, StartingMarksman = false },
        ["factory4_night"] = new() { Enable = true, MaxBotSpawns = 3, StartingMarksman = false },
        ["interchange"] = new() { Enable = true, MaxBotSpawns = 4, StartingMarksman = false },
        ["laboratory"] = new() { Enable = false, MaxBotSpawns = 0, StartingMarksman = false },
        ["lighthouse"] = new() { Enable = true, MaxBotSpawns = 4, StartingMarksman = true },
        ["rezervbase"] = new() { Enable = true, MaxBotSpawns = 4, StartingMarksman = false },
        ["sandbox"] = new() { Enable = true, MaxBotSpawns = 4, StartingMarksman = true },
        ["sandbox_high"] = new() { Enable = true, MaxBotSpawns = 4, StartingMarksman = true },
        ["shoreline"] = new() { Enable = true, MaxBotSpawns = 4, StartingMarksman = true },
        ["tarkovstreets"] = new() { Enable = true, MaxBotSpawns = 4, StartingMarksman = true },
        ["woods"] = new() { Enable = true, MaxBotSpawns = 4, StartingMarksman = true },
        ["factory_event"] = new() { Enable = true, MaxBotSpawns = 3, StartingMarksman = false },
        ["laboratory_dark"] = new() { Enable = false, MaxBotSpawns = 0, StartingMarksman = false },
        ["laboratory_event"] = new() { Enable = false, MaxBotSpawns = 0, StartingMarksman = false },
        ["icebreaker"] = new() { Enable = false, MaxBotSpawns = 0, StartingMarksman = false },
        ["end_of_line"] = new() { Enable = false, MaxBotSpawns = 0, StartingMarksman = false },
        ["terminal"] = new() { Enable = false, MaxBotSpawns = 0, StartingMarksman = false },
        ["labyrinth"] = new() { Enable = false, MaxBotSpawns = 0, StartingMarksman = false }
    };

    public ScavStartingConfig GetMapStart(string map)
    {
        return StartingScavsByMap.GetValueOrDefault(map) ?? new ScavStartingConfig();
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
