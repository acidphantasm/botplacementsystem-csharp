using BotPlacementSystemServer.Helpers;
using BotPlacementSystemServer.Models;
using SPTarkov.Server.Core.Models.Eft.Common;

namespace BotPlacementSystemServer.Web.Pages.Bosses;

internal static class BossMapChanges
{
    public static List<string> Compare(BossMapSettings saved, BossMapSettings current, IReadOnlyList<(string Key, BossLocationSpawn Wave)> native)
    {
        List<string> changes = [];
        if (saved.AllowTriggers != current.AllowTriggers)
        {
            changes.Add(nameof(current.AllowTriggers));
        }
        if (saved.MaximumEncounters != current.MaximumEncounters)
        {
            changes.Add(nameof(current.MaximumEncounters));
        }
        if (saved.ClearRegular != current.ClearRegular)
        {
            changes.Add(nameof(current.ClearRegular));
        }

        var labels = native.Select((row, index) => (row.Key, Label: $"{BotNames.DisplayName(row.Wave.BossName)} (#{index + 1})", IsTrigger: Controllers.BossSpawns.IsTrigger(row.Wave))).ToDictionary(row => row.Key);
        foreach (var key in saved.Overrides.Keys.Union(current.Overrides.Keys))
        {
            var before = saved.Overrides.GetValueOrDefault(key) ?? new BossEncounterEdit();
            var after = current.Overrides.GetValueOrDefault(key) ?? new BossEncounterEdit();
            var encounter = labels.GetValueOrDefault(key);
            changes.AddRange(EncounterFields(before, after, encounter.IsTrigger).Select(field => $"{encounter.Label ?? key} / {field}"));
        }

        var encounters = MatchEncounters(saved, current, native.Count);
        foreach (var (oldIndex, newIndex, number) in encounters)
        {
            var row = newIndex >= 0 ? current.Added[newIndex] : saved.Added[oldIndex];
            var label = $"{BotNames.DisplayName(row.Role)} (#{number})";
            if (newIndex < 0)
            {
                changes.Add($"{label} / Removed");
                continue;
            }
            if (oldIndex < 0)
            {
                changes.Add($"{label} / Added");
            }

            var before = oldIndex >= 0 ? saved.Added[oldIndex] : new BossEncounterEdit();
            changes.AddRange(EncounterFields(before, row).Select(field => $"{label} / {field}"));
        }
        if (OrderChanged(encounters.Select(row => (row.Saved, row.Current))))
        {
            changes.Add("Custom encounter order");
        }

        var groups = MatchRows(saved.Groups, current.Groups, (a, b) => a.Maximum == b.Maximum && a.Roles.ToHashSet().SetEquals(b.Roles), (a, b) => a.Roles.Intersect(b.Roles).Any(), (a, b) => true);
        foreach (var (oldIndex, newIndex) in groups)
        {
            var label = $"{(oldIndex < 0 ? "New selection group" : "Selection group")} #{(oldIndex >= 0 ? oldIndex : newIndex) + 1}";
            if (newIndex < 0)
            {
                changes.Add($"{label} / Removed");
                continue;
            }

            if (oldIndex < 0)
            {
                changes.Add($"{label} / Added");
            }

            var before = oldIndex >= 0 ? saved.Groups[oldIndex] : new BossSelectionGroup();
            var after = current.Groups[newIndex];

            if (before.Maximum != after.Maximum)
            {
                changes.Add($"{label} / Maximum");
            }

            changes.AddRange(after.Roles.Except(before.Roles).Select(role => $"{label} / Added {BotNames.DisplayName(role)}"));
            changes.AddRange(before.Roles.Except(after.Roles).Select(role => $"{label} / Removed {BotNames.DisplayName(role)}"));
        }

        if (OrderChanged(groups))
        {
            changes.Add("Selection group order");
        }

        return changes;
    }

    public static List<(int Saved, int Current, int Number)> MatchEncounters(BossMapSettings saved, BossMapSettings current, int nativeCount)
    {
        var matches = MatchRows(saved.Added, current.Added, (a, b) => a.Role == b.Role && !EncounterFields(a, b).Any(), (a, b) => a.Role == b.Role);
        var nextNumber = nativeCount + saved.Added.Count + 1;

        List<(int Saved, int Current, int Number)> encounters = [];
        foreach (var (original, index) in matches)
        {
            encounters.Add((original, index, original >= 0 ? nativeCount + original + 1 : nextNumber++));
        }

        return encounters;
    }

    private static IEnumerable<string> EncounterFields(BossEncounterEdit before, BossEncounterEdit after, bool isTrigger = false)
    {
        if (before.Trigger != after.Trigger)
        {
            yield return nameof(after.Trigger);
        }
        if (before.Disabled != after.Disabled)
        {
            yield return isTrigger ? after.Disabled ? "Disabled" : "Enabled" : after.Disabled ? "Removed" : "Restored";
        }
        if (!SameNumber(before.Chance, after.Chance))
        {
            yield return nameof(after.Chance);
        }
        if (!SameNumber(before.Time, after.Time))
        {
            yield return nameof(after.Time);
        }
        if (!SortedZones(before.Zone).SequenceEqual(SortedZones(after.Zone)) || before.Zone is null != after.Zone is null)
        {
            yield return nameof(after.Zone);
        }
        if (before.DisableFollowers != after.DisableFollowers)
        {
            yield return nameof(after.DisableFollowers);
        }
        if (before.EscortType != after.EscortType)
        {
            yield return nameof(after.EscortType);
        }
        if (before.EscortAmount != after.EscortAmount)
        {
            yield return nameof(after.EscortAmount);
        }
        if (before.Supports is null != after.Supports is null || !(before.Supports ?? []).SequenceEqual(after.Supports ?? []))
        {
            yield return nameof(after.Supports);
        }
    }

    private static bool SameNumber(double? before, double? after)
    {
        return before.HasValue && after.HasValue ? NumberHelper.Approximately(before.Value, after.Value) : before.HasValue == after.HasValue;
    }

    private static IEnumerable<string> SortedZones(string? zones)
    {
        return (zones ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Order(StringComparer.Ordinal);
    }

    private static bool OrderChanged(IEnumerable<(int Saved, int Current)> rows)
    {
        var originalOrder = rows.Where(row => row is { Saved: >= 0, Current: >= 0 }).Select(row => row.Saved).ToList();
        return !originalOrder.SequenceEqual(originalOrder.Order());
    }

    private static List<(int Saved, int Current)> MatchRows<T>(List<T> saved, List<T> current, Func<T, T, bool> equal, params Func<T, T, bool>[] related)
    {
        var available = Enumerable.Range(0, saved.Count).ToList();
        var matches = Enumerable.Repeat(-1, current.Count).ToArray();
        for (var i = 0; i < Math.Min(saved.Count, current.Count); i++)
        {
            if (!equal(saved[i], current[i]))
            {
                continue;
            }

            matches[i] = i;
            available.Remove(i);
        }

        foreach (var match in related.Prepend(equal))
        {
            for (var i = 0; i < current.Count; i++)
            {
                if (matches[i] >= 0)
                {
                    continue;
                }

                var index = available.FindIndex(original => match(saved[original], current[i]));
                if (index < 0)
                {
                    continue;
                }

                matches[i] = available[index];
                available.RemoveAt(index);
            }
        }
        return [.. matches.Select((original, index) => (original, index)), .. available.Select(original => (original, -1))];
    }
}
