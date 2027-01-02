using System;
using System.Collections.Generic;
using BotPlacementSystemClient.Utils;
using BotPlacementSystemClient.Patches;
using BotPlacementSystemServer.Helpers;
using EFT.Game.Spawning;
using UnityEngine;

namespace BotPlacementSystemClient.Spawning;

internal static class StartingPmcPositions
{
    private static readonly HashSet<IntPtr> Opening = [];
    private static readonly HashSet<IntPtr> Placed = [];
    private static readonly List<(Vector3 Position, string Cluster)> Used = [];
    private static readonly HashSet<string> UsedClusters = new(StringComparer.OrdinalIgnoreCase);
    internal static readonly Dictionary<Vector3, string> ReservationClusters = [];
    internal static readonly Dictionary<string, string> OpeningClusters = [];
    private static readonly Dictionary<string, Vector3> HumanStartPositions = [];
    private static readonly Dictionary<string, string> HumanStartClusters = [];
    private static readonly Dictionary<string, (string Cluster, string Source)> LoggedHumanStarts = [];
    private static readonly HashSet<(string Candidate, string Other, string Source, string Profile)> LoggedApprovals = [];
    private static List<string> _planned = [];

    public static void Reset()
    {
        LoggedHumanStarts.Clear();
        LoggedApprovals.Clear();
        HumanStartPositions.Clear();
        HumanStartClusters.Clear();
        Opening.Clear();
        Placed.Clear();
        Used.Clear();
        ReservationClusters.Clear();
        OpeningClusters.Clear();
        UsedClusters.Clear();
        _planned.Clear();
    }

    public static void Register(BossLocationSpawn wave)
    {
        Opening.Add(wave.Pointer);
    }

    public static bool IsOpening(BossLocationSpawn wave)
    {
        return Opening.Contains(wave.Pointer);
    }

    internal static void RecordHumanStart(string profileId, Vector3 position)
    {
        if (!string.IsNullOrEmpty(profileId))
        {
            HumanStartPositions.TryAdd(profileId, position);
        }
    }

    internal static void LogHumanStart(string profileId, string nickname, string cluster, string source, string pointId)
    {
        if (LoggedHumanStarts.TryGetValue(profileId, out var previous) && previous == (cluster, source))
        {
            return;
        }

        LoggedHumanStarts[profileId] = (cluster, source);
        Plugin.LogSource.LogInfo($"Human raid start | Player={nickname} | Profile={profileId} | Cluster={cluster ?? "unknown or unassigned"} | Source={source} | Point={pointId ?? "unknown"}");
    }

    internal static void LogSpacingApproval(string cluster, string other, string source, string profile, float actual, float required)
    {
        if (AbpsConfig.DebugLogging.Value && actual < required && LoggedApprovals.Add((cluster, other, source, profile)))
        {
            Plugin.DebugLog?.LogInfo($"Starting PMC spacing bypass | Candidate cluster={cluster} | Approved with={other} | Source={source} | Profile={profile ?? "n/a"} | Distance={actual:F1} m | Minimum={required:F1} m");
        }
    }

    internal static void ResolveHumanStarts()
    {
        foreach (var human in Utility.CachedConnectedPlayers)
        {
            var profileId = human.ProfileId;
            var remote = human.IsYourPlayer ? null : HumanRaidRegistration.RemoteStart?.Invoke(profileId);
            var pointId = human.SpawnPoint?.Id;
            if (string.IsNullOrEmpty(pointId))
            {
                pointId = remote?.PointId;
            }
            if (remote != null)
            {
                RecordHumanStart(profileId, remote.Position);
            }
            if (!string.IsNullOrEmpty(pointId))
            {
                HumanStartClusters[profileId] = BossSpawnScenarioInitPatch.GetSpawnPointCluster(pointId);
                LogHumanStart(profileId, human.Profile.Nickname, HumanStartClusters[profileId], "assigned spawn point", pointId);
            }
            else if (!HumanStartClusters.ContainsKey(profileId) && HumanStartPositions.TryGetValue(profileId, out var position))
            {
                HumanStartClusters[profileId] = Utility.FindHumanStartCluster(position, human.Profile.Side);
                LogHumanStart(profileId, human.Profile.Nickname, HumanStartClusters[profileId], remote == null ? "registration position" : "peer registration position", null);
            }
        }
    }

    internal static string HumanStartCluster(string profileId)
    {
        return HumanStartClusters.GetValueOrDefault(profileId);
    }

    internal static Vector3 HumanStartPosition(EFT.Player human)
    {
        if (HumanStartPositions.TryGetValue(human.ProfileId, out var position))
        {
            return position;
        }

        position = human.SpawnPoint?.Position ?? human.Position;
        RecordHumanStart(human.ProfileId, position);
        return position;
    }

    internal static bool Conflict(string a, string b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b))
        {
            return false;
        }

        var graph = BossSpawnScenarioInitPatch.ClusterConflicts;
        return string.Equals(a, b, StringComparison.OrdinalIgnoreCase) ||
            graph.TryGetValue(a, out var firstLinks) && Array.Exists(firstLinks, link => string.Equals(link, b, StringComparison.OrdinalIgnoreCase)) ||
            graph.TryGetValue(b, out var secondLinks) && Array.Exists(secondLinks, link => string.Equals(link, a, StringComparison.OrdinalIgnoreCase));
    }

    internal static bool Approved(string first, string second)
    {
        if (string.IsNullOrEmpty(first) || string.IsNullOrEmpty(second) || Conflict(first, second))
        {
            return false;
        }

        var approvals = BossSpawnScenarioInitPatch.ClusterApprovals;
        return approvals.TryGetValue(first, out var links) && Array.Exists(links, id => string.Equals(id, second, StringComparison.OrdinalIgnoreCase)) ||
            approvals.TryGetValue(second, out links) && Array.Exists(links, id => string.Equals(id, first, StringComparison.OrdinalIgnoreCase));
    }

    private static bool HasUsedConflict(string cluster)
    {
        foreach (var used in UsedClusters)
        {
            if (Conflict(used, cluster))
            {
                return true;
            }
        }
        return false;
    }

    public static List<ISpawnPoint> Place(BossLocationSpawn wave, List<string> ids, int size, float spacing, Func<ISpawnPoint, bool> valid)
    {
        if (Placed.Contains(wave.Pointer))
        {
            return [];
        }

        var selected = new HashSet<string>(ids, StringComparer.Ordinal);
        var eligible = new Dictionary<string, ISpawnPoint>();
        foreach (var point in Utility.PlayerSpawnPoints)
        {
            if (point == null || !selected.Contains(point.Id) || !PmcPositionPlanner.IsStartingPoint((int)point.Categories, (int)point.Sides, point.Infiltration) || !valid(point))
            {
                continue;
            }

            var cluster = BossSpawnScenarioInitPatch.GetSpawnPointCluster(point.Id);
            if (HasUsedConflict(cluster) || Used.Exists(previous => Vector3.Distance(previous.Position, point.Position) < spacing && !Approved(cluster, previous.Cluster)))
            {
                continue;
            }

            eligible.TryAdd(point.Id, point);
        }

        if (_planned.Count == 0 || !_planned.TrueForAll(eligible.ContainsKey))
        {
            ISpawnPoint[] points = new ISpawnPoint[eligible.Count];
            eligible.Values.CopyTo(points, 0);
            System.Random.Shared.Shuffle(points);

            var positions = new System.Numerics.Vector3[points.Length];
            var clusters = new string[points.Length];
            for (var index = 0; index < points.Length; index++)
            {
                var point = points[index];
                positions[index] = new System.Numerics.Vector3(point.Position.x, point.Position.y, point.Position.z);
                clusters[index] = BossSpawnScenarioInitPatch.GetSpawnPointCluster(point.Id);
            }
            
            var plan = PmcPositionPlanner.Plan(positions, Opening.Count - Placed.Count, spacing, out _, Array.Exists(clusters, cluster => cluster != null) ? (a, b) => Conflict(clusters[a], clusters[b]) : null,
                (a, b) => Approved(clusters[a], clusters[b]));

            _planned.RemoveAll(id => !eligible.ContainsKey(id));
            if (plan.Count >= _planned.Count)
            {
                _planned = plan.ConvertAll(index => points[index].Id);
            }

            Plugin.DebugLog?.LogInfo($"Starting PMC positions | {selected.Count} marked, {eligible.Count} eligible, {_planned.Count} group starts planned at {spacing}m for {Opening.Count - Placed.Count} pending groups.");
        }

        Placed.Add(wave.Pointer);
        if (_planned.Count == 0)
        {
            return [];
        }

        var leader = eligible[_planned[0]];
        _planned.RemoveAt(0);
        var clusterId = BossSpawnScenarioInitPatch.GetSpawnPointCluster(leader.Id);
        if (clusterId != null)
        {
            UsedClusters.Add(clusterId);
        }

        List<ISpawnPoint> followers = [];
        IEnumerable<ISpawnPoint> candidates = eligible.Values;
        if (clusterId != null && Utility.PlayerPointsByCluster.TryGetValue(clusterId, out var members))
        {
            candidates = members;
        }
        
        foreach (var point in candidates)
        {
            if (!eligible.ContainsKey(point.Id) || point.Id == leader.Id || !string.Equals(clusterId, BossSpawnScenarioInitPatch.GetSpawnPointCluster(point.Id), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (clusterId == null && Vector3.Distance(point.Position, leader.Position) > PmcPositionPlanner.GroupDistance)
            {
                continue;
            }

            if (_planned.Exists(id => Vector3.Distance(point.Position, eligible[id].Position) < spacing && !Approved(clusterId, BossSpawnScenarioInitPatch.GetSpawnPointCluster(id))))
            {
                continue;
            }

            followers.Add(point);
        }
        
        System.Random.Shared.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(followers));
        List<ISpawnPoint> group = [leader];
        group.AddRange(followers.GetRange(0, Math.Clamp(size - 1, 0, followers.Count)));
        foreach (var point in group)
        {
            if (AbpsConfig.DebugLogging.Value && clusterId != null)
            {
                foreach (var previous in Used)
                {
                    var actual = Vector3.Distance(previous.Position, point.Position);
                    if (actual < spacing && Approved(clusterId, previous.Cluster))
                    {
                        LogSpacingApproval(clusterId, previous.Cluster, "previous opening squad", null, actual, spacing);
                    }
                }
            }

            Used.Add((point.Position, clusterId));
        }

        return group;
    }
}
