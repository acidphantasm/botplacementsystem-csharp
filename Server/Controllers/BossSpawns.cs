using BotPlacementSystemServer.Globals;
using BotPlacementSystemServer.Models;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Eft.Common;

namespace BotPlacementSystemServer.Controllers;

using System.Globalization;

[Injectable(InjectionType = InjectionType.Singleton)]
public class BossSpawns
{
    public static readonly Dictionary<string, string> Maps = new()
    {
        ["bigmap"] = "Customs",
        ["factory4_day"] = "Factory Day",
        ["factory4_night"] = "Factory Night",
        ["sandbox"] = "Ground Zero",
        ["sandbox_high"] = "Ground Zero High",
        ["interchange"] = "Interchange",
        ["laboratory"] = "Labs",
        ["labyrinth"] = "Labyrinth",
        ["lighthouse"] = "Lighthouse",
        ["rezervbase"] = "Reserve",
        ["shoreline"] = "Shoreline",
        ["tarkovstreets"] = "Streets",
        ["woods"] = "Woods"
    };

    private readonly Dictionary<string, List<(string Key, BossLocationSpawn Wave)>> _native = [];

    public static string DisplayName(string role) => role switch
    {
        "bossBully" => "Reshala",
        "bossKnight" => "Goons",
        "bossBoar" => "Kaban",
        "bossGluhar" => "Glukhar",
        "bossKojaniy" => "Shturman",
        "sectantPriest" => "Cultists",
        "arenaFighterEvent" => "Smugglers",
        "pmcBot" => "Raiders",
        "exUsec" => "Rogues",
        "gifter" => "Santa",
        "tagillaHelperAgro" => "TagillaHelperAgro",
        _ => role.StartsWith("boss", StringComparison.Ordinal) ? role[4..] : role
    };

    public static bool IsTrigger(BossLocationSpawn wave)
    {
        return !string.IsNullOrWhiteSpace(wave.TriggerId) ||
               (!string.IsNullOrWhiteSpace(wave.TriggerName) && !string.Equals(wave.TriggerName, "none", StringComparison.OrdinalIgnoreCase));
    }

    public void LoadDefaults()
    {
        foreach (var map in Maps.Keys)
        {
            var entries = new List<(string, BossLocationSpawn)>();
            var occurrences = new Dictionary<string, int>();
            foreach (var wave in ModConfig.MapBossSpawnDefaults![map])
            {
                var key = $"{wave.BossName}/{wave.BossZone}/{wave.TriggerId}/{wave.Time?.ToString(CultureInfo.InvariantCulture)}";
                var index = occurrences.GetValueOrDefault(key);
                occurrences[key] = index + 1;
                entries.Add(($"{key}/{index}", wave));
            }
            _native[map] = entries;
        }
    }

    public IReadOnlyList<(string Key, BossLocationSpawn Wave)> Native(string map) => _native[map];

    public List<BossLocationSpawn> GetCustomMapData(string map, BossMapSettings settings)
    {
        var waves = new List<BossLocationSpawn>();
        foreach (var (key, wave) in Native(map))
        {
            if (IsTrigger(wave))
            {
                if (settings.AllowTriggers)
                {
                    waves.Add(wave);
                }
                continue;
            }
            if (settings.ClearRegular)
            {
                continue;
            }
            var edit = settings.Overrides.GetValueOrDefault(key);
            if (edit?.Disabled != true)
            {
                waves.Add(Apply(wave, edit));
            }
        }
        foreach (var edit in settings.Added)
        {
            if (!edit.Disabled && ModConfig.BossWaveDefaults!.TryGetValue(edit.Role, out var template))
            {
                waves.Add(Apply(template, edit));
            }
        }
        return waves;
    }

    private static BossLocationSpawn Apply(BossLocationSpawn wave, BossEncounterEdit? edit)
    {
        if (edit == null)
        {
            return wave;
        }
        return wave with
        {
            BossChance = Math.Clamp(edit.Chance ?? wave.BossChance ?? 0, 0, 100),
            BossZone = edit.Zone ?? wave.BossZone,
            Time = edit.Time ?? wave.Time,
            IsRandomTimeSpawn = edit.Time.HasValue ? false : wave.IsRandomTimeSpawn,
            BossEscortAmount = edit.DisableFollowers ? "0" : wave.BossEscortAmount,
            BossEscortType = edit.DisableFollowers ? wave.BossName : wave.BossEscortType,
            Supports = edit.DisableFollowers ? null! : wave.Supports
        };
    }
}