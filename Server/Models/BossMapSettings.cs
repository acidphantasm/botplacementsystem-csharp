using System.Text.Json.Serialization;

namespace BotPlacementSystemServer.Models;

public record BossMapSettings
{
    [JsonPropertyName("allowTriggers")] 
    public bool AllowTriggers { get; set; } = true;
    
    [JsonPropertyName("clearRegular")] 
    public bool ClearRegular { get; set; }
    
    [JsonPropertyName("overrides")] 
    public Dictionary<string, BossEncounterEdit> Overrides { get; set; } = [];
    
    [JsonPropertyName("added")] 
    public List<BossEncounterEdit> Added { get; set; } = [];
    
    [JsonPropertyName("maximumEncounters")] 
    public int? MaximumEncounters { get; set; }
    
    [JsonPropertyName("groups")] 
    public List<BossSelectionGroup> Groups { get; set; } = [];
}

public record BossEncounterEdit
{
    [JsonPropertyName("role")] 
    public string Role { get; set; } = "";
    
    [JsonPropertyName("disabled")] 
    public bool Disabled { get; set; }
    
    [JsonPropertyName("chance")] 
    public double? Chance { get; set; }
    
    [JsonPropertyName("zone")] 
    public string? Zone { get; set; }
    
    [JsonPropertyName("time")] 
    public double? Time { get; set; }
    
    [JsonPropertyName("disableFollowers")] 
    public bool DisableFollowers { get; set; }
}

public record BossSelectionGroup
{
    [JsonPropertyName("maximum")] 
    public int Maximum { get; set; } = 1;
    
    [JsonPropertyName("roles")] 
    public List<string> Roles { get; set; } = [];
}

public record BossLimits(int? MaximumEncounters = null, List<BossSelectionGroup>? Groups = null);

public record BossZoneCatalog
{
    [JsonPropertyName("zones")]
    public required List<BossZoneEntry> Zones { get; init; }
}

public record BossZoneEntry
{
    [JsonPropertyName("name")]
    public required string Name { get; init; }
}
