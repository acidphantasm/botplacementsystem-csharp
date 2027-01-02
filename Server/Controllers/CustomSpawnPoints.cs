using System.Collections.Concurrent;
using System.Text.Json;
using BotPlacementSystemServer.Globals;
using BotPlacementSystemServer.Models;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Utils;

namespace BotPlacementSystemServer.Controllers;

public record CustomSpawnPoint(string Map, Guid Id, string Kind, string Cluster, string Zone, int CorePointId, Vector3 Position, float Rotation, string? Infiltration = null, string[]? ConflictingClusterIds = null, bool OverridePosition = true, bool? IsStartingPoint = null, int? CategoryMask = null, bool? AllowHumanSpawns = null, bool? AllowBotSpawns = null, SpawnClusterOptions? Options = null, float? Facing = null, string[]? AlwaysApprovedClusterIds = null, bool PathingFixesStart = false) : IRequestData;

public record MoveSpawnPoint(string Map, Guid Id, Vector3? Position, string? Cluster = null, string[]? ConflictingClusterIds = null, bool? IsStartingPoint = null, int? CategoryMask = null, bool? AllowHumanSpawns = null, bool? AllowBotSpawns = null, SpawnClusterOptions? Options = null, float? Facing = null, string[]? AlwaysApprovedClusterIds = null) : IRequestData;

public record DeleteSpawnPoint(string Map, Guid Id) : IRequestData;

public record SpawnClusterNamesRequest(string Map) : IRequestData;

public record ClusterPointEdit(Guid Id, Vector3? Position, bool Create = false, string? Infiltration = null, float Rotation = 0, float? Facing = null);

public record EditSpawnCluster(string Map, ClusterPointEdit[] Points, string Cluster, string[] ConflictingClusterIds, bool AllowHumanSpawns, bool AllowBotSpawns, bool IsStartingPoint, SpawnClusterOptions Options, bool Layout = false, string[]? AlwaysApprovedClusterIds = null) : IRequestData;

internal static class CustomSpawnPoints
{
    private static readonly Lock SaveLock = new();
    private static readonly ConcurrentDictionary<string, CustomSpawnPoint[]> Points = new(StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, BossZoneCatalog> Defaults = [];
    private static readonly Dictionary<string, Dictionary<Guid, CustomSpawnPoint>> BundledPoints = new(StringComparer.OrdinalIgnoreCase);

    private static readonly Dictionary<string, Helpers.InfiltrationPoint[]> Infiltrations = new(StringComparer.OrdinalIgnoreCase);

    public static Helpers.InfiltrationPoint[] GetInfiltrations(string map)
    {
        return Infiltrations.GetValueOrDefault(map) ?? [];
    }

    public static Dictionary<string, string> GetClusterNames(string map)
    {
        Dictionary<string, string> names = new(StringComparer.OrdinalIgnoreCase);
        if (Points.TryGetValue(map, out var points))
        {
            foreach (var point in points)
            {
                if (point.Options?.Name is { Length: > 0 } name)
                {
                    names[SpawnClusterOptions.Key(point.Cluster, point.Id.ToString())] = name;
                }
            }
        }
        return names;
    }

    private static string FilePath(string map)
    {
        return Path.Combine(ModConfig.ModPath, "Data", "SpawnPoints", map + ".json");
    }

    public static void Load(string map)
    {
        Defaults[map] = ModConfig.BossZones[map];
        Infiltrations[map] =
        [
            .. Defaults[map].SpawnPoints
                .Where(row => Helpers.PmcPositionPlanner.IsStartingPoint(row.CategoryMask, row.SideMask, row.Infiltration))
                .Select(row => new Helpers.InfiltrationPoint(row.Position.X, row.Position.Y, row.Position.Z, row.Infiltration!))
        ];
        
        Reload(map);
    }

    public static void Reload(string map)
    {
        lock (SaveLock)
        {
            if (!Defaults.ContainsKey(map))
            {
                throw new ArgumentException($"Unknown spawn point map '{map}'.");
            }

            var bundledPath = Path.Combine(ModConfig.ModPath, "Defaults", "SpawnPoints", map + ".json");
            var bundled = ReadPoints(map, bundledPath);
            var changes = ReadPoints(map, FilePath(map));
            var merged = new Dictionary<Guid, CustomSpawnPoint>(bundled);
            foreach (var point in changes.Values)
            {
                merged[point.Id] = point;
            }

            var overrides = GetOverrides(changes.Values, bundled);
            if (overrides.Count < changes.Count)
            {
                WriteOverrides(map, overrides);
            }

            BundledPoints[map] = bundled;
            Publish(map, [.. merged.Values]);
        }
    }

    private static Dictionary<Guid, CustomSpawnPoint> ReadPoints(string map, string path)
    {
        Dictionary<Guid, CustomSpawnPoint> points = [];
        if (!File.Exists(path))
        {
            return points;
        }
        
        var rows = JsonSerializer.Deserialize<CustomSpawnPoint[]>(File.ReadAllText(path)) ?? throw new JsonException("Expected a spawn point list.");
        foreach (var row in rows)
        {
            points.Add(row.Id, WithStartingPoint(map, row));
        }
        
        return points;
    }

    public static Guid Save(CustomSpawnPoint point)
    {
        var map = point.Map.ToLowerInvariant();
        ValidateCustomSpawnPoint(map, point);

        lock (SaveLock)
        {
            var current = Points[map];
            var cluster = point.Cluster;
            var members = current.Where(row => cluster.Length > 0 && string.Equals(row.Cluster, cluster, StringComparison.OrdinalIgnoreCase)).ToList();
            point = WithStartingPoint(map, point with
            {
                Options = point.Options ?? members.FirstOrDefault()?.Options,
                AllowBotSpawns = point.AllowBotSpawns ?? members.All(row => row.AllowBotSpawns != false),
                AllowHumanSpawns = point.AllowHumanSpawns ?? members.Any(row => row.AllowHumanSpawns != false),
                IsStartingPoint = point.IsStartingPoint ?? members.Any(row => row.IsStartingPoint == true)
            });
            
            var existing = current.FirstOrDefault(row => row.Id == point.Id);
            if (existing != null && MatchesSavedPoint(existing, point))
            {
                return point.Id;
            }

            if (existing != null || ModConfig.BossZones[map].SpawnPoints.Any(row => row.Id == point.Id.ToString()))
            {
                throw new ArgumentException("Spawn point ID already exists.");
            }

            Persist(map, [.. current, point], point, point.ConflictingClusterIds, point.AlwaysApprovedClusterIds);
            return point.Id;
        }
    }

    private static bool MatchesSavedPoint(CustomSpawnPoint savedPoint, CustomSpawnPoint incomingPoint)
    {
        var pointWithSavedLinks = incomingPoint with
        {
            ConflictingClusterIds = savedPoint.ConflictingClusterIds,
            AlwaysApprovedClusterIds = savedPoint.AlwaysApprovedClusterIds
        };

        return savedPoint == pointWithSavedLinks;
    }

    private static void ValidateCustomSpawnPoint(string map, CustomSpawnPoint point)
    {
        if (!ModConfig.BossZones.TryGetValue(map, out var catalog))
        {
            throw new ArgumentException($"Unknown spawn point map '{map}'.");
        }

        if (point.Id == Guid.Empty)
        {
            throw new ArgumentException("Spawn point ID cannot be empty.");
        }

        if (!IsFinitePosition(point.Position) || !float.IsFinite(point.Rotation) || !float.IsFinite(point.Facing ?? 0f))
        {
            throw new ArgumentException("Spawn point position and rotation must be finite.");
        }

        if (point.Kind == "Player")
        {
            if (point.CategoryMask.HasValue)
            {
                throw new ArgumentException("Player spawn points cannot specify a category mask.");
            }

            return;
        }

        if (point.Kind != "Scav")
        {
            throw new ArgumentException("Spawn point kind must be Player or Scav.");
        }

        if (point.CategoryMask is < 1 or > 7)
        {
            throw new ArgumentException("Scav category mask must be between 1 and 7 when set.");
        }

        if (point.CorePointId <= 0)
        {
            throw new ArgumentException("Scav spawn points require a positive core point ID.");
        }

        var hasScavZone = catalog.Zones.Any(zone => zone.Name == point.Zone && zone.IsSnipeZone == false);
        if (!hasScavZone)
        {
            throw new ArgumentException($"Scav spawn points require a non-sniper zone on '{map}'.");
        }
    }

    private static bool IsFinitePosition(Vector3 position)
    {
        return float.IsFinite(position.X) && float.IsFinite(position.Y) && float.IsFinite(position.Z);
    }

    public static Guid Delete(DeleteSpawnPoint request)
    {
        var map = request.Map.ToLowerInvariant();
        if (!Defaults.TryGetValue(map, out var catalog) || request.Id == Guid.Empty)
        {
            throw new ArgumentException("Invalid map or spawn point ID.");
        }

        lock (SaveLock)
        {
            var updated = new List<CustomSpawnPoint>(Points[map]);
            var existing = updated.Find(point => point.Id == request.Id);
            if (existing?.Kind == "Deleted")
            {
                return request.Id;
            }

            if (existing != null)
            {
                updated.Remove(existing);
            }

            var vanilla = catalog.SpawnPoints.Find(point => string.Equals(point.Id, request.Id.ToString(), StringComparison.OrdinalIgnoreCase));
            if (vanilla != null || BundledPoints[map].ContainsKey(request.Id))
            {
                updated.Add(new CustomSpawnPoint(map, request.Id, "Deleted", "", vanilla?.BotZoneName ?? "", 0, default, 0, OverridePosition: false));
            }
            else if (existing == null)
            {
                return request.Id;
            }

            WritePoints(map, [.. updated]);
            return request.Id;
        }
    }

    public static Guid Move(MoveSpawnPoint move)
    {
        var map = move.Map.ToLowerInvariant();
        if (!float.IsFinite(move.Facing ?? 0f) || !Defaults.TryGetValue(map, out var catalog) || move.Position is { } position && !IsFinitePosition(position))
        {
            throw new ArgumentException("Invalid spawn point destination.");
        }

        lock (SaveLock)
        {
            var current = Points[map];
            var index = Array.FindIndex(current, point => point.Id == move.Id);
            CustomSpawnPoint[] updated;
            CustomSpawnPoint edit;
            if (move.CategoryMask.HasValue)
            {
                var vanilla = catalog.SpawnPoints.FirstOrDefault(point => point.Id == move.Id.ToString());
                var customScav = index >= 0 && current[index].Kind == "Scav";
                if (move.CategoryMask is < 0 or > 7 
                    || !(customScav || vanilla?.SideMask == 4) 
                    || move.CategoryMask == 0 && (customScav || (vanilla!.CategoryMask & ~7) == 0))
                {
                    throw new ArgumentException("Invalid scav spawn categories.");
                }
            }
            
            if (index >= 0)
            {
                var original = current[index];
                if (original.Kind == "Deleted")
                {
                    throw new ArgumentException("This vanilla spawn point has been deleted.");
                }

                var infiltration = original.Kind == "Player" ? Infiltration(map, original) : original.Infiltration;
                edit = original with
                {
                    Facing = move.Facing ?? original.Facing,
                    Position = move.Position ?? original.Position,
                    OverridePosition = original.OverridePosition || move.Position.HasValue,
                    Options = move.Options ?? original.Options,
                    AllowBotSpawns = move.AllowBotSpawns ?? original.AllowBotSpawns,
                    AllowHumanSpawns = move.AllowHumanSpawns ?? original.AllowHumanSpawns,
                    IsStartingPoint = move.IsStartingPoint ?? original.IsStartingPoint,
                    Infiltration = infiltration,
                    CategoryMask = move.CategoryMask ?? original.CategoryMask,
                    Cluster = move.Cluster ?? original.Cluster
                };
                
                updated = [.. current];
                updated[index] = WithStartingPoint(map, edit);
            }
            else
            {
                var vanilla = catalog.SpawnPoints.FirstOrDefault(point => string.Equals(point.Id, move.Id.ToString(), StringComparison.OrdinalIgnoreCase)) ?? throw new ArgumentException("Spawn point does not exist on this map.");
                var origin = vanilla.Position;
                edit = new CustomSpawnPoint(map, move.Id, "Vanilla", move.Cluster ?? "", "", 0, move.Position ?? new Vector3((float)origin.X, (float)origin.Y, (float)origin.Z), 0, OverridePosition: move.Position.HasValue, IsStartingPoint: move.IsStartingPoint, CategoryMask: move.CategoryMask, AllowHumanSpawns: move.AllowHumanSpawns, AllowBotSpawns: move.AllowBotSpawns, Options: move.Options, Facing: move.Facing);
                updated = [.. current, WithStartingPoint(map, edit)];
            }
            
            Persist(map, updated, edit, move.ConflictingClusterIds, move.AlwaysApprovedClusterIds);
            return move.Id;
        }
    }

    public static Guid EditCluster(EditSpawnCluster request)
    {
        var map = request.Map.ToLowerInvariant();
        if (!Defaults.TryGetValue(map, out var catalog) || request.Points.Length == 0 || string.IsNullOrWhiteSpace(request.Cluster))
        {
            throw new ArgumentException("Select PMC points and enter a cluster ID.");
        }

        lock (SaveLock)
        {
            var updated = Points[map].ToDictionary(point => point.Id);
            HashSet<Guid> selected = [];
            CustomSpawnPoint edit = null!;
            foreach (var item in request.Points)
            {
                if (!float.IsFinite(item.Facing ?? 0f) || item.Id == Guid.Empty || !selected.Add(item.Id) || item.Position is { } position && !IsFinitePosition(position))
                {
                    throw new ArgumentException("Invalid cluster point.");
                }

                updated.TryGetValue(item.Id, out var original);
                if (original?.Kind == "Deleted")
                {
                    throw new ArgumentException("This vanilla spawn point has been deleted.");
                }

                if (item.Create)
                {
                    if (item.Position == null || !float.IsFinite(item.Rotation) || string.IsNullOrWhiteSpace(item.Infiltration)
                        || catalog.SpawnPoints.Any(point => point.Id == item.Id.ToString()))
                    {
                        throw new ArgumentException("Invalid new PMC point.");
                    }

                    var added = new CustomSpawnPoint(map, item.Id, "Player", request.Cluster, "", 0, item.Position.Value, item.Rotation, item.Infiltration);
                    if (original != null && (original.Kind != "Player" || !original.Position.Equals(added.Position) || original.Cluster != request.Cluster))
                    {
                        throw new ArgumentException("Spawn point ID already exists.");
                    }
                    
                    original ??= added;
                }
                else if (original?.Kind != "Player")
                {
                    var vanilla = catalog.SpawnPoints.FirstOrDefault(point => point.Id == item.Id.ToString());
                    if (vanilla == null || !Helpers.PmcPositionPlanner.IsStartingPoint(vanilla.CategoryMask, vanilla.SideMask, vanilla.Infiltration))
                    {
                        throw new ArgumentException("Batch edits require existing PMC player points.");
                    }

                    var origin = vanilla.Position;
                    original ??= new CustomSpawnPoint(map, item.Id, "Vanilla", "", "", 0, new Vector3((float)origin.X, (float)origin.Y, (float)origin.Z), 0, OverridePosition: false);
                }

                edit = original with
                {
                    Facing = item.Facing ?? original.Facing,
                    Position = item.Position ?? original.Position,
                    OverridePosition = item.Position != null || original.OverridePosition,
                    Cluster = request.Cluster,
                    Options = request.Options,
                    IsStartingPoint = request.IsStartingPoint && request.AllowBotSpawns,
                    AllowBotSpawns = request.AllowBotSpawns,
                    AllowHumanSpawns = request.AllowHumanSpawns
                };
                updated[item.Id] = edit;
            }

            if (request.Layout && updated.Values.Any(point => !selected.Contains(point.Id) && string.Equals(point.Cluster, request.Cluster, StringComparison.OrdinalIgnoreCase)))
            {
                throw new ArgumentException("A formation must include every existing member of the destination cluster.");
            }

            Persist(map, [.. updated.Values], edit, request.ConflictingClusterIds, request.AlwaysApprovedClusterIds);
            return request.Points[0].Id;
        }
    }

    private static CustomSpawnPoint WithStartingPoint(string map, CustomSpawnPoint point)
    {
        var eligible = point.Kind == "Player" || point.Kind == "Vanilla" 
                       && Defaults[map].SpawnPoints.Any(row => string.Equals(row.Id, point.Id.ToString(), StringComparison.OrdinalIgnoreCase) 
                                                               && Helpers.PmcPositionPlanner.IsStartingPoint(row.CategoryMask, row.SideMask, row.Infiltration));
        
        return point with
        {
            AllowBotSpawns = eligible ? point.AllowBotSpawns : null,
            IsStartingPoint = eligible && point.AllowBotSpawns != false && (point.IsStartingPoint ?? (point.Kind == "Player" || point.OverridePosition))
        };
    }

    private static void Persist(string map, CustomSpawnPoint[] points, CustomSpawnPoint edit, string[]? conflicts, string[]? approvals)
    {
        if (edit.Options is { } options && (options.MinimumPlayerDistance < 0 || options.Name == null || options.Name.Length > 80))
        {
            throw new ArgumentException("Invalid cluster name or minimum player distance.");
        }

        var cluster = edit.Cluster;
        if (!string.IsNullOrWhiteSpace(cluster))
        {
            for (var i = 0; i < points.Length; i++)
            {
                var row = points[i];
                if (!string.Equals(row.Cluster, cluster, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var mask = row.CategoryMask;
                if (edit.CategoryMask is { } categories && (row.Kind == "Scav" || row.Kind == "Vanilla" && Defaults[map].SpawnPoints.Any(point => point.Id == row.Id.ToString() && point.SideMask == 4)))
                {
                    if (categories == 0 && (row.Kind == "Scav" || !Defaults[map].SpawnPoints.Any(point => point.Id == row.Id.ToString() && (point.CategoryMask & ~7) != 0)))
                    {
                        throw new ArgumentException("Select at least one spawn category for every scav point in the cluster.");
                    }

                    mask = categories;
                }
                
                points[i] = WithStartingPoint(map, row with
                {
                    Options = edit.Options ?? row.Options,
                    AllowBotSpawns = edit.AllowBotSpawns ?? row.AllowBotSpawns,
                    AllowHumanSpawns = edit.AllowHumanSpawns ?? row.AllowHumanSpawns,
                    IsStartingPoint = edit.IsStartingPoint ?? row.IsStartingPoint,
                    CategoryMask = mask
                });
            }
        }
        UpdateClusterLinks(points, cluster, conflicts, false);
        UpdateClusterLinks(points, cluster, approvals, true);

        var clusterPoint = Array.Find(points, point => string.Equals(point.Cluster, cluster, StringComparison.OrdinalIgnoreCase));
        if (clusterPoint?.AlwaysApprovedClusterIds != null && clusterPoint.AlwaysApprovedClusterIds.Intersect(clusterPoint.ConflictingClusterIds ?? [], StringComparer.OrdinalIgnoreCase).Any())
        {
            throw new ArgumentException("A cluster cannot be both approved and conflicting.");
        }

        WritePoints(map, points);
    }

    private static void WritePoints(string map, CustomSpawnPoint[] points)
    {
        ValidateHumanSpawns(map, points);
        WriteOverrides(map, GetOverrides(points, BundledPoints[map]));
        Publish(map, points);
    }

    private static List<CustomSpawnPoint> GetOverrides(IEnumerable<CustomSpawnPoint> points, Dictionary<Guid, CustomSpawnPoint> bundled)
    {
        List<CustomSpawnPoint> overrides = [];
        foreach (var point in points)
        {
            if (bundled.TryGetValue(point.Id, out var original) && MatchesSavedPoint(original, point)
                && SameClusterLinks(original.ConflictingClusterIds, point.ConflictingClusterIds)
                && SameClusterLinks(original.AlwaysApprovedClusterIds, point.AlwaysApprovedClusterIds))
            {
                continue;
            }
            overrides.Add(point);
        }
        return overrides;
    }

    private static bool SameClusterLinks(string[]? first, string[]? second)
    {
        if (ReferenceEquals(first, second))
        {
            return true;
        }
        
        return new HashSet<string>(first ?? [], StringComparer.OrdinalIgnoreCase).SetEquals(second ?? []);
    }

    private static void WriteOverrides(string map, List<CustomSpawnPoint> overrides)
    {
        var path = FilePath(map);
        
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(overrides, new JsonSerializerOptions { WriteIndented = true }));
        File.Move(path + ".tmp", path, true);
    }

    private static void UpdateClusterLinks(CustomSpawnPoint[] points, string cluster, string[]? values, bool approval)
    {
        if (values == null)
        {
            return;
        }

        var targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                targets.Add(value.Trim());
            }
        }

        if (targets.Contains(cluster) || targets.Count > 0 && string.IsNullOrWhiteSpace(cluster))
        {
            throw new ArgumentException("Cluster links require two different cluster IDs.");
        }

        for (var index = 0; index < points.Length; index++)
        {
            var row = points[index];
            if (string.IsNullOrEmpty(row.Cluster) || string.IsNullOrEmpty(cluster))
            {
                continue;
            }

            var links = targets;
            if (!string.Equals(row.Cluster, cluster, StringComparison.OrdinalIgnoreCase))
            {
                var previous = approval ? row.AlwaysApprovedClusterIds : row.ConflictingClusterIds;
                links = new HashSet<string>(previous ?? [], StringComparer.OrdinalIgnoreCase);
                
                var changed = targets.Contains(row.Cluster) ? links.Add(cluster) : links.Remove(cluster);
                if (!changed)
                {
                    continue;
                }
            }

            points[index] = approval ? row with { AlwaysApprovedClusterIds = [.. links] } : row with { ConflictingClusterIds = [.. links] };
        }
    }

    private static void ValidateHumanSpawns(string map, CustomSpawnPoint[] points)
    {
        var assignments = points.ToDictionary(point => point.Id.ToString(), StringComparer.OrdinalIgnoreCase);
        var vanilla = Defaults[map].SpawnPoints;
        
        foreach (var side in new[] { 1, 2, 4 })
        {
            if (!vanilla.Any(point => (point.SideMask & side) != 0 && (point.CategoryMask & 1) != 0))
            {
                continue;
            }

            if (vanilla.Any(point => (point.SideMask & side) != 0 && (!assignments.TryGetValue(point.Id, out var edit)
                                ? (point.CategoryMask & 1) != 0 
                                : edit.Kind != "Deleted" && edit.AllowHumanSpawns != false && ((edit.CategoryMask ?? point.CategoryMask) & 1) != 0)))
            {
                continue;
            }

            if (points.Any(point => point.AllowHumanSpawns != false && (side == 4
                                ? point.Kind == "Scav" && ((point.CategoryMask ?? 2) & 1) != 0 
                                : point.Kind == "Player")))
            {
                continue;
            }

            throw new ArgumentException("At least one human spawn must remain available for each player side.");
        }
    }

    private static void Publish(string map, CustomSpawnPoint[] points)
    {
        var defaults = Defaults[map];
        var deleted = points.Where(point => point.Kind == "Deleted").Select(point => point.Id.ToString()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var moves = points.Where(point => point.Kind == "Vanilla" && (point.OverridePosition || point.CategoryMask.HasValue)).ToDictionary(point => point.Id.ToString(), StringComparer.OrdinalIgnoreCase);
        List<MapSpawnPoint> locations = [];
        HashSet<string?> affected = [];
        foreach (var point in defaults.SpawnPoints)
        {
            if (deleted.Contains(point.Id))
            {
                affected.Add(point.BotZoneName);
                continue;
            }

            if (!moves.TryGetValue(point.Id, out var move))
            {
                locations.Add(point);
                continue;
            }

            locations.Add(point with
            {
                Position = move.OverridePosition ? Marker(move) : point.Position,
                CategoryMask = move.CategoryMask is { } mask ? (point.CategoryMask & ~7) | mask : point.CategoryMask
            });
            
            affected.Add(point.BotZoneName);
        }
        
        foreach (var point in points)
        {
            if (point.Kind is "Vanilla" or "Deleted")
            {
                continue;
            }

            if (point.Kind == "Scav")
            {
                affected.Add(point.Zone);
            }

            locations.Add(point.Kind == "Player"
                            ? new MapSpawnPoint(point.Id.ToString(), Marker(point), 1, 3, Infiltration(map, point), null)
                            : new MapSpawnPoint(point.Id.ToString(), Marker(point), point.CategoryMask ?? 2, 4, "", point.Zone));
        }
        
        var zones = defaults.Zones.Select(zone =>
        {
            if (!affected.Contains(zone.Name))
            {
                return zone;
            }

            var positions = locations.Where(point => point.BotZoneName == zone.Name).Select(point => point.Position).ToList();
            if (positions.Count == 0)
            {
                return zone with { PointBounds = null, Marker = null };
            }

            var min = new BossZoneMarker { X = positions.Min(p => p.X), Y = positions.Min(p => p.Y), Z = positions.Min(p => p.Z) };
            var max = new BossZoneMarker { X = positions.Max(p => p.X), Y = positions.Max(p => p.Y), Z = positions.Max(p => p.Z) };
            return zone with
            {
                PointBounds = new BossZoneBounds { Min = min, Max = max },
                Marker = new BossZoneMarker { X = (min.X + max.X) / 2, Y = (min.Y + max.Y) / 2, Z = (min.Z + max.Z) / 2 }
            };
        }).ToList();
        
        var assignments = points.ToDictionary(point => point.Id.ToString(), StringComparer.OrdinalIgnoreCase);
        for (var index = 0; index < locations.Count; index++)
        {
            var point = locations[index];
            if (assignments.TryGetValue(point.Id, out var assignment))
            {
                locations[index] = point with
                {
                    ClusterId = string.IsNullOrEmpty(assignment.Cluster) ? null : assignment.Cluster,
                    PathingFixesStart = BundledPoints[map].TryGetValue(assignment.Id, out var bundled)
                        && bundled.PathingFixesStart && bundled.Cluster == assignment.Cluster
                        && Math.Abs(point.Position.X - bundled.Position.X) < 0.001
                        && Math.Abs(point.Position.Y - bundled.Position.Y) < 0.001
                        && Math.Abs(point.Position.Z - bundled.Position.Z) < 0.001,
                    IsStartingPoint = assignment.IsStartingPoint == true,
                    AllowWaves = assignment.Options?.AllowWaves ?? true,
                    MinimumPlayerDistance = assignment.Options?.MinimumPlayerDistance ?? 0,
                    ConflictingClusterIds = assignment.ConflictingClusterIds,
                    AlwaysApprovedClusterIds = assignment.AlwaysApprovedClusterIds,
                    HumanOnly = assignment.AllowHumanSpawns != false && IsBotSpawnExcluded(assignment) && Helpers.PmcPositionPlanner.IsStartingPoint(point.CategoryMask, point.SideMask, point.Infiltration)
                };
            }
        }
        
        ModConfig.BossZones[map] = defaults with
        {
            SpawnPoints = locations,
            Zones = zones
        };
        
        ModConfig.PmcSpawnPoints[map] =
        [
            .. locations.Where(point => !assignments.TryGetValue(point.Id, out var assignment) || !IsBotSpawnExcluded(assignment))
                .Where(point => Helpers.PmcPositionPlanner.IsStartingPoint(point.CategoryMask, point.SideMask, point.Infiltration))
                .DistinctBy(point => point.Id).OrderBy(point => point.Id, StringComparer.Ordinal)
        ];
        
        Points[map] = points;
    }

    private static bool IsBotSpawnExcluded(CustomSpawnPoint point)
    {
        return point.AllowBotSpawns == false || point.CategoryMask == 1 && point.Kind is "Scav" or "Vanilla";
    }

    private static BossZoneMarker Marker(CustomSpawnPoint point)
    {
        return new BossZoneMarker
        {
            X = point.Position.X,
            Y = point.Position.Y,
            Z = point.Position.Z
        };
    }

    private static string Infiltration(string map, CustomSpawnPoint point)
    {
        if (point.Infiltration != null)
        {
            return point.Infiltration;
        }

        return Helpers.PmcPositionPlanner.FindInfiltration(GetInfiltrations(map), point.Position.X, point.Position.Y, point.Position.Z);
    }

    private static IEnumerable<string> ScavCategories(int mask)
    {
        if ((mask & 1) != 0)
        {
            yield return "Player";
        }

        if ((mask & 2) != 0)
        {
            yield return "Bot";
        }

        if ((mask & 4) != 0)
        {
            yield return "Boss";
        }
    }

    public static Dictionary<Guid, PmcWavePool>? GetPmcWavePoints(string map, LocationBase location, HashSet<string> excludedBotSpawns)
    {
        if (!ModConfig.SeasonBackportInstalled || map == "end_of_line" || !ModConfig.BossZones.TryGetValue(map, out var catalog))
        {
            return null;
        }

        const int playerCategory = 1;
        const int botCategory = 2;
        const int bossCategory = 4;
        const double positionTolerance = 0.001;

        var authoredPoints = catalog.SpawnPoints.ToDictionary(point => point.Id, StringComparer.OrdinalIgnoreCase);
        var sniperZones = catalog.Zones.Where(zone => zone.IsSnipeZone == true).Select(zone => zone.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var allowed = new Dictionary<Guid, PmcWavePool>();
        foreach (var livePoint in location.SpawnPointParams)
        {
            if (!authoredPoints.TryGetValue(livePoint.Id, out var point) || !point.AllowWaves || excludedBotSpawns.Contains(point.Id))
            {
                continue;
            }

            // A backport move can retain the GUID while pointing at a different spawn location.
            if (Math.Abs(livePoint.Position.X - point.Position.X) > positionTolerance
                || Math.Abs(livePoint.Position.Y - point.Position.Y) > positionTolerance
                || Math.Abs(livePoint.Position.Z - point.Position.Z) > positionTolerance)
            {
                continue;
            }

            var pool = PmcWavePool.None;
            if ((point.CategoryMask & playerCategory) != 0 && !string.IsNullOrWhiteSpace(point.Infiltration))
            {
                pool |= PmcWavePool.Player;
            }

            if ((point.CategoryMask & botCategory) != 0 && (point.CategoryMask & bossCategory) == 0 && !sniperZones.Contains(point.BotZoneName ?? ""))
            {
                pool |= PmcWavePool.Fallback;
            }

            if (pool != PmcWavePool.None && Guid.TryParse(point.Id, out var id))
            {
                allowed[id] = pool;
            }
        }

        return allowed;
    }

    public static Dictionary<string, string> Apply(LocationBase location, out List<string> movedIds, out Dictionary<string, string[]> conflicts, out Dictionary<string, string[]> approvals, out Dictionary<string, bool> startingPoints, out HashSet<string> excludedHumanSpawns, out HashSet<string> excludedBotSpawns, out Dictionary<string, SpawnClusterOptions> clusterOptions)
    {
        clusterOptions = new(StringComparer.OrdinalIgnoreCase);
        excludedBotSpawns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        excludedHumanSpawns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        startingPoints = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        movedIds = [];
        approvals = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        conflicts = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        
        if (!Points.TryGetValue(location.Id, out var points) || points.Length == 0)
        {
            return [];
        }

        var map = location.Id.ToLowerInvariant();
        var result = location.SpawnPointParams.ToList();
        var clusters = new Dictionary<string, string>();
        var ids = result.Select(point => point.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var point in points)
        {
            if (point.Kind == "Deleted")
            {
                result.RemoveAll(row => string.Equals(row.Id, point.Id.ToString(), StringComparison.OrdinalIgnoreCase));
                continue;
            }

            if (point.Options is { } options && (!options.AllowWaves || options.MinimumPlayerDistance > 0))
            {
                clusterOptions[SpawnClusterOptions.Key(point.Cluster, point.Id.ToString())] = options with { Name = "" };
            }

            if (IsBotSpawnExcluded(point))
            {
                excludedBotSpawns.Add(point.Id.ToString());
            }

            if (point.AllowHumanSpawns == false)
            {
                excludedHumanSpawns.Add(point.Id.ToString());
            }

            if (point.IsStartingPoint == true || point.Kind == "Player" || point.OverridePosition)
            {
                startingPoints[point.Id.ToString()] = point.IsStartingPoint == true;
            }

            if (!string.IsNullOrWhiteSpace(point.Cluster))
            {
                clusters[point.Id.ToString()] = point.Cluster;
            }

            if (!string.IsNullOrEmpty(point.Cluster) && point.AlwaysApprovedClusterIds is { Length: > 0 } approved)
            {
                approvals[point.Cluster] = approved;
            }
            if (!string.IsNullOrEmpty(point.Cluster) && point.ConflictingClusterIds is { Length: > 0 } links)
            {
                conflicts[point.Cluster] = links;
            }

            if (point.Kind == "Vanilla")
            {
                var index = result.FindIndex(row => string.Equals(row.Id, point.Id.ToString(), StringComparison.OrdinalIgnoreCase));
                if (index >= 0 && point.CategoryMask is { } mask)
                {
                    var categories = result[index].Categories.Where(category => category is not ("Player" or "Bot" or "Boss")).Concat(ScavCategories(mask)).ToArray();
                    result[index] = result[index] with
                    {
                        Categories = categories
                    };
                }
                
                if (index >= 0 && (point.OverridePosition || point.Facing.HasValue))
                {
                    result[index] = result[index] with
                    {
                        Position = point.OverridePosition ? point.Position : result[index].Position,
                        Rotation = point.Facing ?? result[index].Rotation
                    };
                    movedIds.Add(result[index].Id);
                }
                
                continue;
            }
            
            if (!ids.Add(point.Id.ToString()))
            {
                continue;
            }

            var scav = point.Kind == "Scav";
            var template = location.SpawnPointParams.Where(row => scav
                    ? row.BotZoneName == point.Zone && row.CorePointId == point.CorePointId && row.Categories.Contains("Bot")
                    : row.Categories.Contains("Player") && !string.IsNullOrWhiteSpace(row.Infiltration))
                .MinBy(row => Math.Pow(row.Position.X - point.Position.X, 2) + Math.Pow(row.Position.Y - point.Position.Y, 2) + Math.Pow(row.Position.Z - point.Position.Z, 2));
            
            result.Add(new SpawnPointParam
            {
                Id = point.Id.ToString(),
                Position = point.Position,
                Rotation = point.Facing ?? point.Rotation,
                Categories = scav ? ScavCategories(point.CategoryMask ?? 2).ToArray() : ["Player"],
                Sides = [scav ? "Savage" : "Pmc"],
                BotZoneName = scav ? point.Zone : "",
                Infiltration = scav ? "" : Infiltration(map, point),
                CorePointId = scav ? point.CorePointId : 0,
                DelayToCanSpawnSec = template?.DelayToCanSpawnSec ?? 4,
                ColliderParams = template?.ColliderParams ?? new ColliderParams { Parent = "SpawnSphereParams", Properties = new ColliderProperties { Center = new Vector3(), Radius = 2 } }
            });
        }
        
        location.SpawnPointParams = result;
        return clusters;
    }
}
