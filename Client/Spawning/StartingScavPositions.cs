using System;
using System.Collections.Generic;
using BotPlacementSystemClient.Patches;
using BotPlacementSystemClient.Utils;
using BotPlacementSystemServer.Models;
using EFT;
using EFT.Game.Spawning;
using UnityEngine;

namespace BotPlacementSystemClient.Spawning;

internal static class StartingScavPositions
{
    private const float MinimumHumanDistanceMultiplier = 2f;
    private const float MaximumHumanDistanceMultiplier = 5f;
    private const float FanHalfAngleDegrees = 60f;
    private const int MaximumFanPlacements = 3;
    private static Vector2? _mapCenter;
    private static readonly List<BotZone> Zones = [];
    private static readonly Dictionary<string, int> SelectionsByZone = [];
    private static readonly List<Vector3> SelectedPositions = [];
    private static int _requests;
    private static int _fanPlacements;

    internal static void Initialize(BotZone[] zones, List<ISpawnPoint> points)
    {
        Zones.Clear();
        SelectedPositions.Clear();
        SelectionsByZone.Clear();
        _requests = 0;
        _fanPlacements = 0;
        
        var minimum = Vector2.positiveInfinity;
        var maximum = Vector2.negativeInfinity;
        foreach (var point in points)
        {
            if (!point.Categories.ContainPlayerCategory() || (point.Sides & EPlayerSideMask.Pmc) == 0 ||
                string.IsNullOrEmpty(point.Infiltration))
            {
                continue;
            }

            var position = Horizontal(point.Position);
            minimum = Vector2.Min(minimum, position);
            maximum = Vector2.Max(maximum, position);
        }
        
        _mapCenter = minimum.x <= maximum.x ? (minimum + maximum) * 0.5f : null;
        foreach (var zone in zones)
        {
            if (!zone.SnipeZone && !string.IsNullOrWhiteSpace(zone.NameZone))
            {
                Zones.Add(zone);
            }
        }
    }

    internal static ISpawnPoint Select(ref BotZone requestedZone, List<Player> pmcs, List<Player> scavs)
    {
        var map = Utility.CurrentLocation;
        var singleZone = Zones.Count == 1 || ScavWaveArea.IsSingleZoneMap(map);
        var human = singleZone ? null : SelectHuman();
        var humanPosition = singleZone ? Vector3.zero : human.Position;
        var towardCenter = _mapCenter.GetValueOrDefault() - Horizontal(humanPosition);
        var pmcDistance = TryToSpawnInZonePatch.GetDistanceForMap(map);
        var humanDistance = pmcDistance * MinimumHumanDistanceMultiplier;
        var maximumDistance = pmcDistance * MaximumHumanDistanceMultiplier;
        var spacing = Plugin.RaidSettings.GetScavSpacing(map);
        var hotzones = Plugin.RaidSettings.EnableHotzones ? Plugin.RaidSettings.GetHotzones(map) : [];
        _requests++;

        if (!singleZone && (!_mapCenter.HasValue || towardCenter.sqrMagnitude < 0.000001f))
        {
            Plugin.DebugLog?.LogInfo($"Starting scav skipped | Map={map} | No direction to map center");
            return null;
        }

        var zones = Utility.InRandomSpawnOrder(Zones);
        for (var index = 1; index < zones.Count; index++)
        {
            var zone = zones[index];
            var used = SelectionsByZone.GetValueOrDefault(zone.NameZone);
            var insert = index;
            while (insert > 0 && SelectionsByZone.GetValueOrDefault(zones[insert - 1].NameZone) > used)
            {
                zones[insert] = zones[insert - 1];
                insert--;
            }
            
            zones[insert] = zone;
        }

        var tryFan = !singleZone && _fanPlacements < MaximumFanPlacements;
        if (tryFan)
        {
            var fanPoint = FindPoint(true, out var fanZone);
            if (fanPoint != null)
            {
                requestedZone = fanZone;
                return fanPoint;
            }
        }

        var pointElsewhere = FindPoint(false, out var otherZone);
        if (pointElsewhere != null)
        {
            requestedZone = otherZone;
            return pointElsewhere;
        }

        if (AbpsConfig.DebugLogging.Value)
        {
            var area = singleZone ? "single zone" : "opposite half";
            if (tryFan)
            {
                area = "fan and opposite half";
            }
            Plugin.DebugLog?.LogInfo($"Starting scav skipped | Map={map} | No eligible point | Selection={area} | Human minimum={humanDistance:F1} m | Selected={SelectedPositions.Count}/{_requests}");
        }
        
        return null;

        ISpawnPoint FindPoint(bool useFan, out BotZone selectedZone)
        {
            selectedZone = null;
            foreach (var zone in zones)
            {
                var hotzone = Array.IndexOf(hotzones, zone.NameZone) >= 0;
                var scavDistance = hotzone ? spacing.Hotzone : spacing.Regular;
                foreach (var point in Utility.InRandomSpawnOrder(Utility.GetZoneSpawnPoints(zone)))
                {
                    var position = point.Position;
                    if (!singleZone)
                    {
                        var beyondCenter = Vector2.Dot(Horizontal(position) - _mapCenter.Value, towardCenter) > 0f;
                        if (useFan)
                        {
                            var offset = position - humanPosition;
                            var horizontalOffset = Horizontal(offset);
                            if (beyondCenter || offset.sqrMagnitude > maximumDistance * maximumDistance 
                                             || horizontalOffset.sqrMagnitude < 0.000001f 
                                             || Vector2.Angle(towardCenter, horizontalOffset) > FanHalfAngleDegrees)
                            {
                                continue;
                            }
                        }
                        else if (!beyondCenter)
                        {
                            continue;
                        }
                    }

                    if (!IsSpacedFromSelections(position, scavDistance) 
                        || !TryToSpawnInZonePatch.IsValid(point, Utility.CachedConnectedPlayers, humanDistance) 
                        || !TryToSpawnInZonePatch.IsValid(point, pmcs, pmcDistance) 
                        || !TryToSpawnInZonePatch.IsValid(point, scavs, scavDistance))
                    {
                        continue;
                    }

                    SelectedPositions.Add(position);
                    if (useFan)
                    {
                        _fanPlacements++;
                    }
                    
                    SelectionsByZone[zone.NameZone] = SelectionsByZone.GetValueOrDefault(zone.NameZone) + 1;
                    selectedZone = zone;
                    if (AbpsConfig.DebugLogging.Value)
                    {
                        var closest = float.PositiveInfinity;
                        foreach (var connectedHuman in Utility.CachedConnectedPlayers)
                        {
                            closest = Mathf.Min(closest, Vector3.Distance(position, connectedHuman.Position));
                        }

                        var area = singleZone ? "single zone" : "opposite half";
                        if (useFan)
                        {
                            area = $"center-facing fan {humanDistance:F1}-{maximumDistance:F1} m";
                        }
                        Plugin.DebugLog?.LogInfo($"Starting scav placement | Map={map} | Zone={zone.NameZone} | Point={point.Id} | Selection={area} | Closest human={closest:F1} m | Minimum={humanDistance:F1} m | Selected={SelectedPositions.Count}/{_requests}");
                    }
                    
                    return point;
                }
            }
            
            return null;
        }
    }

    private static Player SelectHuman()
    {
        StartingPmcPositions.ResolveHumanStarts();
        HashSet<string> clusters = new(StringComparer.OrdinalIgnoreCase);
        List<Player> humans = [];
        foreach (var human in Utility.CachedConnectedPlayers)
        {
            var cluster = StartingPmcPositions.HumanStartCluster(human.ProfileId);
            if (clusters.Add(cluster ?? human.ProfileId))
            {
                humans.Add(human);
            }
        }

        return humans[_requests % humans.Count];
    }

    private static Vector2 Horizontal(Vector3 position) => new(position.x, position.z);

    private static bool IsSpacedFromSelections(Vector3 position, float distance)
    {
        foreach (var previous in SelectedPositions)
        {
            if ((position - previous).sqrMagnitude <= distance * distance)
            {
                return false;
            }
        }
        
        return true;
    }
}
