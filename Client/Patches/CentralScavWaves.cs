using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using BotPlacementSystemClient.Utils;
using BotPlacementSystemServer.Models;
using EFT;
using EFT.Game.Spawning;
using SPTushonka.Reflection.Il2Cpp;
using UnityEngine;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace BotPlacementSystemClient.Patches;

internal static class CentralScavWaves
{
    private sealed record WaveRequest(string Zone, bool SelectedHotzone);

    private const int PointsPerZone = 4;
    private const int ZonesPerRedirect = 4;
    private static readonly long StageTicks = Math.Max(1, Stopwatch.Frequency / 1000);
    private static readonly long FrameBudgetTicks = StageTicks * 3;
    private static int _searchFrame = -1;
    private static long _remainingFrameTicks;

    private static readonly Dictionary<float, WaveRequest> Requests = [];
    private sealed record ZonePoints(List<ISpawnPoint> Inside, List<ISpawnPoint> Outside);
    private static readonly Dictionary<string, ZonePoints> PointsByZone = [];

    internal static void Reset()
    {
        Requests.Clear();
        PointsByZone.Clear();
        _searchFrame = -1;
    }

    internal static void CacheInsidePoints(BotZone[] zones)
    {
        PointsByZone.Clear();
        var area = BossSpawnScenarioInitPatch.ScavWaveArea;
        if (area?.Enabled != true)
        {
            return;
        }

        foreach (var zone in zones)
        {
            if (zone.SnipeZone || string.IsNullOrWhiteSpace(zone.NameZone))
            {
                continue;
            }

            List<ISpawnPoint> inside = [];
            List<ISpawnPoint> outside = [];
            foreach (var point in Utility.GetZoneSpawnPoints(zone))
            {
                if (area.Contains(point.Position.x, point.Position.z))
                {
                    inside.Add(point);
                }
                else
                {
                    outside.Add(point);
                }
            }
            PointsByZone[zone.NameZone] = new ZonePoints(inside, outside);
        }
    }

    internal static async Task Dispatch(BotsController controller, SpawnWave wave, bool selectedHotzone)
    {
        var request = new WaveRequest(wave.SpawnAreaName, selectedHotzone);
        var waveTime = wave.Time;
        Requests.Add(waveTime, request);
        try
        {
            await controller.ActivateBotsByWave(wave).AsManaged();
        }
        finally
        {
            if (ReferenceEquals(Requests.GetValueOrDefault(waveTime), request))
            {
                Requests.Remove(waveTime);
            }
        }
    }

    internal static bool TryPlace(BotSpawner spawner, BotZone requestedZone, BotCreationData data)
    {
        if (Requests.Count == 0 || data._profileData.TryCast<GetProfileDataParams>() is not { } profile 
                                || !Requests.TryGetValue(profile._spawnTime, out var request) || request.Zone != requestedZone?.NameZone)
        {
            return false;
        }

        if (_searchFrame != Time.frameCount)
        {
            _searchFrame = Time.frameCount;
            _remainingFrameTicks = FrameBudgetTicks;
        }
        
        if (_remainingFrameTicks <= 0)
        {
            if (AbpsConfig.DebugLogging.Value)
            {
                Plugin.LogSource.LogInfo($"Scav wave skipped | Requested={request.Zone} | Frame search budget exhausted | Points checked=0 | ElapsedMs=0.000");
            }
            return true;
        }

        var started = Stopwatch.GetTimestamp();
        try
        {
            PlaceWave(spawner, requestedZone, data, request, started, _remainingFrameTicks);
        }
        catch (Exception exception)
        {
            Plugin.LogSource.LogError($"Scav wave skipped | Requested={request.Zone} | {exception}");
        }
        finally
        {
            _remainingFrameTicks -= Stopwatch.GetTimestamp() - started;
        }
        
        return true;
    }

    private static void PlaceWave(BotSpawner spawner, BotZone requestedZone, BotCreationData data, WaveRequest request, long placementStarted, long availableSearchTicks)
    {
        if (data.SpawnStopped || data.Count != 1 || !Utility.RefreshConnectedPlayers())
        {
            return;
        }
        
        var controller = spawner.BotGame.BotsController;
        if (Utility.BotsSpawnedPerPlayer >= controller.BotLocationModifier.NonWaveSpawnBotsLimitPerPlayerPvE)
        {
            return;
        }
        
        var map = Utility.CurrentLocation;
        var singleZoneMap = ScavWaveArea.IsSingleZoneMap(map);
        var area = BossSpawnScenarioInitPatch.ScavWaveArea;
        var hotzones = Plugin.RaidSettings.EnableHotzones ? Plugin.RaidSettings.GetHotzones(map) : [];
        var smallMap = map.Contains("factory") || map.Contains("sandbox") || map.Contains("labyrinth") || map.Contains("laboratory");
        var pmcDistance = TryToSpawnInZonePatch.GetDistanceForMap(map);
        List<Player> pmcs;
        List<Player> scavs;
        lock (Utility.SpawnPointLock)
        {
            Utility.GetPlayersForSpawnChecks(false, out pmcs, out scavs);
        }

        var occupancyStarted = Stopwatch.GetTimestamp();
        if (!singleZoneMap)
        {
            Utility.RefreshScavZoneCounts(controller);
        }

        var searchStarted = Stopwatch.GetTimestamp();
        var frameDeadline = searchStarted + availableSearchTicks;
        var pointsChecked = 0;
        var cappedZones = 0;
        var pmcCheckFailures = 0;
        var scavCheckFailures = 0;
        var eftCheckFailures = 0;
        var delayedPlacements = 0;
        var stageStarted = searchStarted;
        var outerFallback = false;

        string SearchTiming()
        {
            var finished = Stopwatch.GetTimestamp();
            var elapsedMs = (finished - placementStarted) * 1000d / Stopwatch.Frequency;
            var setupMs = (searchStarted - placementStarted) * 1000d / Stopwatch.Frequency;
            var occupancyMs = (searchStarted - occupancyStarted) * 1000d / Stopwatch.Frequency;
            var stageMs = (finished - stageStarted) * 1000d / Stopwatch.Frequency;
            
            return FormattableString.Invariant($"ElapsedMs={elapsedMs:F3} | StageMs={stageMs:F3} | SetupMs={setupMs:F3} | OccupancyMs={occupancyMs:F3}");
        }

        bool Place(BotZone zone, bool insideOnly, long deadline)
        {
            if (Stopwatch.GetTimestamp() >= deadline || !PointsByZone.TryGetValue(zone.NameZone, out var zonePoints))
            {
                return false;
            }
            
            var hotzone = Array.IndexOf(hotzones, zone.NameZone) >= 0;
            if (!singleZoneMap)
            {
                var cap = hotzone ? Plugin.RaidSettings.HotzoneScavCap : Plugin.RaidSettings.ZoneScavCap;
                var outside = zonePoints.Inside.Count == 0;
                if (!request.SelectedHotzone && outside)
                {
                    cap = Math.Min(cap, area.OuterZoneCap);
                }

                var occupied = Utility.CountScavs(controller, zone);
                if (occupied >= cap)
                {
                    cappedZones++;
                    if (zone == requestedZone && AbpsConfig.DebugLogging.Value)
                    {
                        Plugin.LogSource.LogInfo($"Scav zone at cap | Zone={zone.NameZone} | Occupied={occupied} | Cap={cap} | Outside={outside}");
                    }
                    return false;
                }
            }

            var points = insideOnly ? zonePoints.Inside : Utility.GetZoneSpawnPoints(zone);
            if (singleZoneMap && !insideOnly)
            {
                points = zonePoints.Outside;
            }
            
            var firstPoint = UnityEngine.Random.Range(0, points.Count);
            var scavDistance = hotzone ? 10f : smallMap ? 20f : 40f;
            var pointLimit = Math.Min(points.Count, PointsPerZone);
            for (var offset = 0; offset < pointLimit && Stopwatch.GetTimestamp() < deadline; offset++)
            {
                pointsChecked++;
                var point = points[(firstPoint + offset) % points.Count];
                if (!TryToSpawnInZonePatch.IsValid(point, pmcs, pmcDistance))
                {
                    pmcCheckFailures++;
                    continue;
                }
                
                if (!TryToSpawnInZonePatch.IsValid(point, scavs, scavDistance))
                {
                    scavCheckFailures++;
                    continue;
                }
                
                if (!spawner._spawnSystem.IsValidSpawn(point, data, Time.time))
                {
                    eftCheckFailures++;
                    continue;
                }

                var profileId = data.Profiles[0].Id;
                var spawnPoints = new Il2CppSystem.Collections.Generic.List<ISpawnPoint>();
                spawnPoints.Add(point);
                
                var delay = spawner.TryToSpawnInZoneInner(zone, data, 1, false, true, spawnPoints, false);
                if (delay != null)
                {
                    delayedPlacements++;
                    return false;
                }

                if (!singleZoneMap)
                {
                    Utility.ReserveScavZone(profileId, zone);
                }
                
                Utility.BotsSpawnedPerPlayer += 1d / Math.Max(1, Utility.CachedConnectedPlayers.Count);
                if (AbpsConfig.DebugLogging.Value)
                {
                    var timing = SearchTiming();
                    Plugin.LogSource.LogInfo($"Scav wave placement | Requested={request.Zone} | Selected={zone.NameZone} | Point={point.Id} | Inside={area.Contains(point.Position.x, point.Position.z)} | Hotzone roll={request.SelectedHotzone} | Points checked={pointsChecked} | OuterFallback={outerFallback} | {timing}");
                }
                return true;
            }
            return false;
        }

        long StageDeadline()
        {
            stageStarted = Stopwatch.GetTimestamp();
            return Math.Min(frameDeadline, stageStarted + StageTicks);
        }

        bool TryOtherZones(bool insideOnly)
        {
            var deadline = StageDeadline();
            var zones = Utility.CachedNonSnipeZones;
            var firstZone = UnityEngine.Random.Range(0, zones.Count);
            var attemptedZones = 0;
            for (var offset = 0; offset < zones.Count && attemptedZones < ZonesPerRedirect; offset++)
            {
                if (Stopwatch.GetTimestamp() >= deadline)
                {
                    break;
                }
                
                var zone = zones[(firstZone + offset) % zones.Count];
                if (zone == requestedZone || !PointsByZone.TryGetValue(zone.NameZone, out var zonePoints))
                {
                    continue;
                }
                
                if (request.SelectedHotzone)
                {
                    if (Array.IndexOf(hotzones, zone.NameZone) < 0)
                    {
                        continue;
                    }
                }
                else if (insideOnly != (zonePoints.Inside.Count > 0))
                {
                    continue;
                }

                attemptedZones++;
                if (Place(zone, insideOnly, deadline))
                {
                    return true;
                }
            }
            return false;
        }

        if (singleZoneMap)
        {
            if (Place(requestedZone, true, StageDeadline()))
            {
                return;
            }

            outerFallback = true;
            if (Place(requestedZone, false, StageDeadline()))
            {
                return;
            }
        }
        else if (Place(requestedZone, false, StageDeadline()) || TryOtherZones(!request.SelectedHotzone))
        {
            return;
        }
        else if (!request.SelectedHotzone)
        {
            outerFallback = true;
            if (TryOtherZones(false))
            {
                return;
            }
        }
        if (AbpsConfig.DebugLogging.Value)
        {
            Plugin.LogSource.LogInfo($"Scav wave skipped | Requested={request.Zone} | No placement within search limits | Points checked={pointsChecked} | Capped zones={cappedZones} | PMC check failures={pmcCheckFailures} | Scav check failures={scavCheckFailures} | EFT check failures={eftCheckFailures} | Delayed placements={delayedPlacements} | {SearchTiming()}");
        }
    }

}
