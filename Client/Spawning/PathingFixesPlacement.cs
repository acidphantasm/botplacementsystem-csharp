using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using BepInEx.Unity.IL2CPP;
using BotPlacementSystemClient.Patches;
using BotPlacementSystemClient.Utils;
using EFT;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.AI;

namespace BotPlacementSystemClient.Spawning;

internal sealed class PathingFixesPlacement
{
    private const string PluginId = "com.fums.pathingfixes";
    private static PathingFixesPlacement _raid = new();
    private readonly List<Vector3> _stockAnchors = [];
    private int _agentType;
    private Il2CppStructArray<float> _areaCosts;
    private string _unavailable;
    private bool _initialized;
    private bool _startsPrepared;
    internal static readonly List<string> ApprovedStarts = [];

    internal static void Reset()
    {
        _raid = new PathingFixesPlacement();
        ApprovedStarts.Clear();
    }

    private void Initialize(string map)
    {
        if (_initialized)
        {
            return;
        }

        _initialized = true;
        if (!IL2CPPChainloader.Instance.Plugins.TryGetValue(PluginId, out var info) || info.Instance is not BasePlugin plugin)
        {
            _unavailable = "Pathing Fixes is not loaded";
            return;
        }

        try
        {
            var mapSetting = char.ToUpperInvariant(map[0]) + map.Substring(1);
            if (!plugin.Config.TryGetEntry<bool>("Navmesh fills", "Navmesh fills", out var fills) || !fills.Value
                || !plugin.Config.TryGetEntry<bool>("Navmesh fills", mapSetting, out var enabled) || !enabled.Value)
            {
                _unavailable = "map fill disabled or unavailable";
                return;
            }

            var manifest = Path.Combine(Path.GetDirectoryName(info.Location), "fills", map + "-fill.json");
            using var document = JsonDocument.Parse(File.ReadAllText(manifest));
            var root = document.RootElement;
            _agentType = root.GetProperty("agentTypeID").GetInt32();
            _areaCosts = new Il2CppStructArray<float>(32);
            
            for (var area = 0; area < _areaCosts.Length; area++)
            {
                _areaCosts[area] = NavMesh.GetAreaCost(area);
            }
            
            var fillDetected = false;
            foreach (var point in root.GetProperty("fillPoints").EnumerateArray())
            {
                var position = new Vector3(point[0].GetSingle(), point[1].GetSingle(), point[2].GetSingle());
                if (NavMesh.SamplePositionFilter(position, out _, 0.4f, _agentType, NavMesh.AllAreas))
                {
                    fillDetected = true;
                    break;
                }
            }

            if (!fillDetected)
            {
                _unavailable = "no active mesh at the map fill probes";
                return;
            }

            foreach (var point in root.GetProperty("stockPoints").EnumerateArray())
            {
                var position = new Vector3(point[0].GetSingle(), point[1].GetSingle(), point[2].GetSingle());
                _stockAnchors.Add(position);
            }
        }
        catch (Exception error)
        {
            _unavailable = $"unable to read map fill: {error.Message}";
            Plugin.LogSource.LogError($"Unable to read Pathing Fixes map fill: {error}");
        }
    }

    internal static void PrepareStartingPoints()
    {
        if (_raid._startsPrepared || Utility.ConditionalStartingPoints.Count == 0)
        {
            return;
        }

        _raid._startsPrepared = true;
        _raid.RegisterStartingPoints(Utility.CurrentLocation);
    }

    private void RegisterStartingPoints(string map)
    {
        Initialize(map);
        if (_unavailable != null)
        {
            Plugin.DebugLog?.LogInfo($"Pathing Fixes starting PMCs | Map={map} | {_unavailable}");
            return;
        }

        HashSet<string> marked = null;
        if (Plugin.RaidSettings.StartingPmcPositions.TryGetValue(map, out var selection) && selection.Enabled)
        {
            marked = new HashSet<string>(selection.PointIds, StringComparer.OrdinalIgnoreCase);
        }

        foreach (var point in Utility.ConditionalStartingPoints)
        {
            if (marked != null && !marked.Contains(point.Id))
            {
                continue;
            }

            ApprovedStarts.Add(point.Id);
            Utility.PlayerSpawnPoints.Add(point);
            
            var cluster = BossSpawnScenarioInitPatch.GetSpawnPointCluster(point.Id);
            if (!Utility.PlayerPointsByCluster.TryGetValue(cluster, out var members))
            {
                members = [];
                Utility.PlayerPointsByCluster.Add(cluster, members);
            }
            members.Add(point);
        }

        Plugin.DebugLog?.LogInfo($"Pathing Fixes starting PMCs | Map={map} | Fill active | Mode={(marked == null ? "automatic" : "marked")} | Eligible={ApprovedStarts.Count}");
    }

    internal static bool SampleEditorPosition(Vector3 position, float radius, out NavMeshHit hit)
    {
        _raid.Initialize(Utility.CurrentLocation);
        if (_raid._unavailable == null)
        {
            return NavMesh.SamplePositionFilter(position, out hit, radius, _raid._agentType, NavMesh.AllAreas);
        }

        return NavMesh.SamplePosition(position, out hit, radius, NavMesh.AllAreas);
    }

    internal static bool HasCompleteEditorPath(Vector3 start, Vector3 end, NavMeshPath path)
    {
        _raid.Initialize(Utility.CurrentLocation);
        path.ClearCorners();
        var found = _raid._unavailable == null
            ? NavMesh.CalculatePathFilterInternal(start, end, path, _raid._agentType, NavMesh.AllAreas, _raid._areaCosts)
            : NavMesh.CalculatePath(start, end, NavMesh.AllAreas, path);

        return found && path.status == NavMeshPathStatus.PathComplete;
    }

    internal static bool TestPoint(string id, Vector3 position, string stage)
    {
        var map = Utility.CurrentLocation;
        _raid.Initialize(map);
        return _raid.Check(map, id, position, stage);
    }

    private bool Check(string map, string id, Vector3 position, string stage)
    {
        var reason = _unavailable;
        var passed = false;
        if (reason == null)
        {
            reason = "no AI mesh at point";
            if (NavMesh.SamplePositionFilter(position, out var start, 0.4f, _agentType, NavMesh.AllAreas)
                && new Vector2(start.position.x - position.x, start.position.z - position.z).sqrMagnitude <= 0.01f)
            {
                reason = "no complete path to stock mesh";
                _stockAnchors.Sort((first, second) => (first - position).sqrMagnitude.CompareTo((second - position).sqrMagnitude));
                var path = new NavMeshPath();
                foreach (var anchor in _stockAnchors)
                {
                    if ((anchor - position).sqrMagnitude < 400f || !NavMesh.SamplePositionFilter(anchor, out var stockHit, 1f, _agentType, NavMesh.AllAreas))
                    {
                        continue;
                    }

                    path.ClearCorners();
                    bool complete;
                    try
                    {
                        complete = NavMesh.CalculatePathFilterInternal(start.position, stockHit.position, path, _agentType, NavMesh.AllAreas, _areaCosts)
                                   && path.status == NavMeshPathStatus.PathComplete;
                    }
                    catch (Exception error)
                    {
                        reason = $"path query failed: {error.Message}";
                        Plugin.LogSource.LogError($"Pathing Fixes path query failed for point {id}: {error}");
                        break;
                    }

                    if (complete)
                    {
                        passed = true;
                        reason = $"complete path to stock anchor {anchor}";
                        break;
                    }
                }
            }
        }

        var cluster = BossSpawnScenarioInitPatch.GetSpawnPointCluster(id);
        Plugin.DebugLog?.LogInfo($"Pathing Fixes path check | Map={map} | Cluster={cluster} | Point={id} | Stage={stage} | Position={position} | Pass={passed} | {reason}");
        return passed;
    }
}
