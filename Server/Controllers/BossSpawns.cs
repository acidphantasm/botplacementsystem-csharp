using BotPlacementSystemServer.Globals;
using BotPlacementSystemServer.Models;
using BotPlacementSystemServer.Helpers;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Eft.Common;

namespace BotPlacementSystemServer.Controllers;

using System.Globalization;
using SPTarkov.Server.Core.Utils.Json;

[Injectable(InjectionType = InjectionType.Singleton)]
public class BossSpawns
{
    public static Dictionary<string, string> Maps { get; private set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["bigmap"] = "Customs",
        ["factory4_day"] = "Factory Day",
        ["factory_event"] = "Factory Event",
        ["factory4_night"] = "Factory Night",
        ["sandbox"] = "Ground Zero",
        ["sandbox_high"] = "Ground Zero High",
        ["icebreaker"] = "Icebreaker",
        ["interchange"] = "Interchange",
        ["laboratory"] = "Labs",
        ["laboratory_dark"] = "Labs Dark",
        ["laboratory_event"] = "Labs Event",
        ["labyrinth"] = "Labyrinth",
        ["lighthouse"] = "Lighthouse",
        ["rezervbase"] = "Reserve",
        ["shoreline"] = "Shoreline",
        ["tarkovstreets"] = "Streets",
        ["terminal"] = "Terminal",
        ["woods"] = "Woods"
    };

    public static void RegisterEndOfLine()
    {
        Maps["end_of_line"] = "End of the Line";
        Maps = Maps.OrderBy(entry => entry.Value, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(entry => entry.Key, entry => entry.Value, StringComparer.OrdinalIgnoreCase);
    }

    private readonly Dictionary<string, List<(string Key, BossLocationSpawn Wave)>> _native = [];

    private readonly Dictionary<string, List<BossTrigger>> _triggers = [];

    public IReadOnlyList<BossTrigger> Triggers(string map)
    {
        return _triggers[map];
    }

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
            var managed = ModConfig.MapBossSpawnDefaults![map].Where(wave => wave.BossName != null && ModConfig.BossWaveDefaults!.ContainsKey(wave.BossName));
            foreach (var wave in managed)
            {
                var key = $"{wave.BossName}/{wave.BossZone}/{wave.TriggerId}/{wave.Time?.ToString(CultureInfo.InvariantCulture)}";
                var index = occurrences.GetValueOrDefault(key);
                occurrences[key] = index + 1;
                entries.Add(($"{key}/{index}", wave));
            }
            
            _native[map] = entries;
            var triggers = new HashSet<BossTrigger>();
            foreach (var wave in ModConfig.MapBossSpawnDefaults[map])
            {
                if (IsTrigger(wave))
                {
                    triggers.Add(new BossTrigger(wave.TriggerName, wave.TriggerId));
                }
            }
            
            foreach (var trigger in ModConfig.BossZones[map].Triggers)
            {
                if (trigger.Sources.Contains("vanilla wave") || trigger.Name == "interactObject" && trigger.Sources.Contains("observed in raid"))
                {
                    triggers.Add(new BossTrigger(trigger.Name, trigger.Id));
                }
            }
            _triggers[map] = [.. triggers.OrderBy(trigger => trigger.Name, StringComparer.InvariantCulture).ThenBy(trigger => trigger.Id, StringComparer.InvariantCulture)];
        }
    }

    public IReadOnlyList<(string Key, BossLocationSpawn Wave)> Native(string map)
    {
        return _native[map];
    }

    public List<BossLocationSpawn> GetCustomMapData(string map, BossMapSettings settings, bool includeNative = true)
    {
        var waves = new List<BossLocationSpawn>();
        if (includeNative)
        {
            foreach (var (key, wave) in Native(map))
            {
                var edit = settings.Overrides.GetValueOrDefault(key);
                if (edit?.Disabled != true && (IsTrigger(wave) ? settings.AllowTriggers : !settings.ClearRegular))
                {
                    waves.Add(Apply(map, wave, edit));
                }
            }
        }

        foreach (var edit in settings.Added)
        {
            if (!edit.Disabled && ModConfig.BossWaveDefaults!.TryGetValue(edit.Role, out var template) && (settings.AllowTriggers || !IsTrigger(template)))
            {
                waves.Add(Apply(map, template, edit));
            }
        }
        return waves;
    }

    private BossLocationSpawn Apply(string map, BossLocationSpawn wave, BossEncounterEdit? edit)
    {
        if (edit == null)
        {
            return wave;
        }

        var followersDisabled = edit.DisableFollowers || edit.Supports is { Count: > 0 } && !edit.Supports.Any(row => BotNames.CanManage(row.Role));
        var primaryDisabled = followersDisabled || edit.EscortType != null && !BotNames.CanManage(edit.EscortType);
        var trigger = IsTrigger(wave) && edit.Trigger != null && Triggers(map).Contains(edit.Trigger) ? edit.Trigger : null;

        return wave with
        {
            BossChance = Math.Clamp(edit.Chance ?? wave.BossChance ?? 0, 0, 100),
            TriggerName = trigger == null ? wave.TriggerName : trigger.Name,
            TriggerId = trigger == null ? wave.TriggerId : trigger.Id,
            BossZone = edit.Zone ?? wave.BossZone,
            Time = edit.Time ?? wave.Time,
            IsRandomTimeSpawn = edit.Time.HasValue ? false : wave.IsRandomTimeSpawn,
            BossEscortAmount = primaryDisabled ? "0" : edit.EscortAmount ?? wave.BossEscortAmount,
            BossEscortType = primaryDisabled ? wave.BossName : edit.EscortType ?? wave.BossEscortType,
            Supports = followersDisabled ? null! : edit.Supports?.Where(row => BotNames.CanManage(row.Role)).Select(row => new BossSupport
            {
                BossEscortType = row.Role,
                BossEscortAmount = row.Count,
                BossEscortDifficulty = wave.Supports?.FirstOrDefault(support => support.BossEscortType == row.Role)?.BossEscortDifficulty ?? new ListOrT<string>([wave.BossEscortDifficulty ?? "normal"], null)
            }).ToList() ?? wave.Supports
        };
    }
}
