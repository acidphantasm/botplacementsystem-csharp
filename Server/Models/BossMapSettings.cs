using System.Text.Json.Serialization;

namespace BotPlacementSystemServer.Models;

public record BossMapSettings
{
    public bool AllowTriggers { get; set; } = true;

    public bool ClearRegular
    {
        get; set;
    }

    public Dictionary<string, BossEncounterEdit> Overrides { get; set; } = [];

    public List<BossEncounterEdit> Added { get; set; } = [];

    public int? MaximumEncounters
    {
        get; set;
    }

    public List<BossSelectionGroup> Groups { get; set; } = [];
}

public record BossTrigger(string? Name, string? Id)
{
    public override string ToString()
    {
        return $"{Name} {Id}".Trim();
    }
}

public record BossEncounterEdit
{
    public string Role { get; set; } = "";

    public bool Disabled
    {
        get; set;
    }

    public double? Chance
    {
        get; set;
    }

    public string? Zone
    {
        get; set;
    }

    public double? Time
    {
        get; set;
    }

    public BossTrigger? Trigger
    {
        get; set;
    }

    public string? EscortType
    {
        get; set;
    }

    public string? EscortAmount
    {
        get; set;
    }

    public List<BossFollowerEdit>? Supports
    {
        get; set;
    }

    public bool DisableFollowers
    {
        get; set;
    }
}

public record BossFollowerEdit
{
    public string Role { get; set; } = "";

    public string Count { get; set; } = "1";
}

public record BossSelectionGroup
{
    public int Maximum { get; set; } = 1;

    public List<string> Roles { get; set; } = [];
}

public record BossLimits(int? MaximumEncounters = null, List<BossSelectionGroup>? Groups = null, List<string>? ManagedRoles = null, RaidClientSettings? ClientSettings = null, List<int>? OpeningPmcIndices = null, Dictionary<string, string>? SpawnPointClusters = null, List<string>? MovedSpawnPointIds = null, Dictionary<string, string[]>? ClusterConflicts = null, Dictionary<string, bool>? StartingPoints = null, Helpers.InfiltrationPoint[]? Infiltrations = null, HashSet<string>? ExcludedHumanSpawns = null, HashSet<string>? ExcludedBotSpawns = null, Dictionary<string, SpawnClusterOptions>? SpawnClusterOptions = null, Dictionary<string, string[]>? ClusterApprovals = null, bool UseVanillaSpawns = false, bool UseVanillaScavWaves = false, ScavWaveArea? ScavWaveArea = null, Dictionary<Guid, PmcWavePool>? PmcWavePoints = null, HashSet<string>? PathingFixesCandidates = null);

public record BossZoneCatalog
{
    [JsonPropertyName("zones")]
    public required List<BossZoneEntry> Zones
    {
        get; init;
    }

    [JsonPropertyName("spawnPoints")]
    public required List<MapSpawnPoint> SpawnPoints { get; init; } = [];

    [JsonPropertyName("triggers")]
    public List<MapTriggerEntry> Triggers { get; init; } = [];
}

public record MapTriggerEntry([property: JsonPropertyName("triggerName")] string Name, [property: JsonPropertyName("triggerId")] string Id,
    [property: JsonPropertyName("sources")] List<string> Sources);

public record MapSpawnPoint([property: JsonPropertyName("id")] string Id, [property: JsonPropertyName("position")] BossZoneMarker Position,
    [property: JsonPropertyName("categoryMask")] int CategoryMask, [property: JsonPropertyName("sideMask")] int SideMask,
    [property: JsonPropertyName("infiltration")] string? Infiltration, [property: JsonPropertyName("botZoneName")] string? BotZoneName, string? ClusterId = null, string[]? ConflictingClusterIds = null, bool IsStartingPoint = false, string[]? AlwaysApprovedClusterIds = null, bool HumanOnly = false, bool AllowWaves = true, int MinimumPlayerDistance = 0, bool PathingFixesStart = false)
{
    [JsonIgnore]
    public bool IsConditionalPmcStart
    {
        get => PathingFixesStart && HumanOnly && !AllowWaves;
    }
}

public record BossZoneEntry
{
    [JsonPropertyName("name")]
    public required string Name
    {
        get; init;
    }

    [JsonPropertyName("marker")]
    public BossZoneMarker? Marker
    {
        get; init;
    }

    [JsonPropertyName("isSnipeZone")]
    public required bool? IsSnipeZone
    {
        get; init;
    }

    [JsonPropertyName("pointBounds")]
    public BossZoneBounds? PointBounds
    {
        get; init;
    }
}

public record BossZoneBounds
{
    [JsonPropertyName("min")]
    public required BossZoneMarker Min
    {
        get; init;
    }

    [JsonPropertyName("max")]
    public required BossZoneMarker Max
    {
        get; init;
    }
}

public record BossZoneMarker
{
    [JsonPropertyName("x")]
    public required double X
    {
        get; init;
    }

    [JsonPropertyName("y")]
    public double Y
    {
        get; init;
    }

    [JsonPropertyName("z")]
    public required double Z
    {
        get; init;
    }
}
