using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using BotPlacementSystemClient.Patches;
using BotPlacementSystemServer.Models;
using Comfort.Common;
using EFT;
using EFT.Game.Spawning;
using SPTushonka.Reflection.Utils;
using UnityEngine;

namespace BotPlacementSystemClient.Utils;

internal static class Utility
{
    internal static List<T> InRandomSpawnOrder<T>(List<T> candidates)
    {
        List<(float Roll, int Index)> order = [];
        for (var index = 0; index < candidates.Count; index++)
        {
            order.Add((MyExtensions.Random(0f, 1f), index));
        }
        order.Sort();
        return order.ConvertAll(entry => candidates[entry.Index]);
    }

    private static readonly Dictionary<string, int> ScavCountsByZone = [];
    private static readonly Dictionary<string, string> PendingScavZones = [];
    private static int _scavCountFrame = -1;

    internal static void ReserveScavZone(string profileId, BotZone zone)
    {
        PendingScavZones[profileId] = zone.NameZone;
        _scavCountFrame = -1;
    }

    internal static void RefreshScavZoneCounts(BotsController controller)
    {
        if (_scavCountFrame != Time.frameCount)
        {
            ScavCountsByZone.Clear();
            if (controller.BotSpawner._inSpawnProcess == 0)
            {
                PendingScavZones.Clear();
            }

            foreach (var bot in controller.Bots.BotOwners)
            {
                if (bot == null || !bot.IsRole(WildSpawnType.assault))
                {
                    continue;
                }

                var player = bot.GetPlayer;
                if (player?.HealthController == null)
                {
                    continue;
                }

                PendingScavZones.Remove(bot.ProfileId);
                if (player.HealthController.IsAlive)
                {
                    var currentZone = controller.BotSpawner.GetClosestZone(player.Position, out float _);
                    if (currentZone != null)
                    {
                        var name = currentZone.NameZone;
                        ScavCountsByZone[name] = ScavCountsByZone.GetValueOrDefault(name) + 1;
                    }
                }
            }

            foreach (var pendingZone in PendingScavZones.Values)
            {
                ScavCountsByZone[pendingZone] = ScavCountsByZone.GetValueOrDefault(pendingZone) + 1;
            }
            _scavCountFrame = Time.frameCount;
        }

    }

    internal static int CountScavs(BotsController controller, BotZone zone)
    {
        RefreshScavZoneCounts(controller);
        return ScavCountsByZone.GetValueOrDefault(zone.NameZone);
    }

    internal static void GetPlayersForSpawnChecks(bool includeBosses, out List<Player> pmcs, out List<Player> scavs)
    {
        pmcs = [.. CachedPmcs];
        scavs = [.. CachedAssaultBots];
        if (includeBosses)
        {
            scavs.AddRange(CachedBosses);
        }

        foreach (var player in CachedConnectedPlayers)
        {
            if (player.Profile.Side is EPlayerSide.Bear or EPlayerSide.Usec)
            {
                pmcs.Add(player);
            }
            else if (player.Profile.Side == EPlayerSide.Savage)
            {
                scavs.Add(player);
            }
        }
    }
    public static bool Initialized;
    public static BotSpawner StoppedSpawner;
    private static Task<bool> _humanPlayerWait;
    private static BotSpawner _waitingSpawner;

    // Spawn Points
    private static List<ISpawnPoint> _allSpawnPoints = [];
    internal static readonly List<ISpawnPoint> ConditionalStartingPoints = [];
    public static List<ISpawnPoint> PlayerSpawnPoints = [];
    public static readonly Dictionary<string, List<ISpawnPoint>> PlayerPointsByCluster = new(StringComparer.OrdinalIgnoreCase);
    internal static readonly Dictionary<Vector3, float> SpawnHeadings = [];
    public static readonly List<ISpawnPoint> WavePlayerSpawnPoints = [];
    public static readonly Dictionary<string, int> WavePlayerDistances = [];
    public static List<ISpawnPoint> BackupPlayerSpawnPoints = [];
    public static List<ISpawnPoint> CombinedSpawnPoints = [];
    private static readonly Dictionary<string, List<ISpawnPoint>> CachedZoneSpawnPoints = new();

    // Zones
    public static List<BotZone> CurrentMapZones = [];
    public static List<BotZone> CachedNonSnipeZones = [];

    // Bot Trackers
    public static readonly HashSet<Vector3> ReservedSpawnPositions = [];
    public static readonly object SpawnPointLock = new();
    public static readonly List<Player> CachedPmcs = [];
    public static readonly List<Player> CachedAssaultBots = [];
    public static readonly List<Player> CachedBosses = [];
    public static readonly List<Player> CachedConnectedPlayers = [];
    public static double BotsSpawnedPerPlayer;

    public static Profile GetPlayerProfile()
    {
        return ClientAppUtils.GetClientApp().GetClientBackEndSession().Profile;
    }

    public static string CurrentLocation
    {
        get => GetLocationId(Singleton<GameWorld>.Instance);
    }

    private static string GetLocationId(GameWorld gameWorld)
    {
        return gameWorld != null ? gameWorld.LocationId.ToLowerInvariant() : "default";
    }

    public static void SetHalloweenInfection(string map)
    {
        var infection = Singleton<GlobalConfiguration>.Instance?.SeasonEventsConfig?.InfectionHalloweenConfig;
        if (infection == null)
        {
            Plugin.LogSource.LogWarning($"Could not set InfectionHalloween.Enabled for {map}: client globals unavailable.");
            return;
        }

        infection.Enabled = string.Equals(map, "factory_event", StringComparison.OrdinalIgnoreCase) || string.Equals(map, "laboratory_event", StringComparison.OrdinalIgnoreCase);
        if (AbpsConfig.DebugLogging.Value)
        {
            Plugin.LogSource.LogInfo($"{map} | InfectionHalloween.Enabled={infection.Enabled}");
        }
    }

    internal static string FindHumanStartCluster(Vector3 position, EPlayerSide side)
    {
        // Networked players may only expose their initial position. Require an unambiguous match.
        string cluster = null;
        var matched = false;
        foreach (var point in _allSpawnPoints)
        {
            if ((point.Position - position).sqrMagnitude > 1f || !point.Categories.ContainPlayerCategory() ||
                !point.Sides.Contain(side) || BossSpawnScenarioInitPatch.ExcludedHumanSpawns.Contains(point.Id))
            {
                continue;
            }

            var candidate = BossSpawnScenarioInitPatch.GetSpawnPointCluster(point.Id);
            if (matched && !string.Equals(cluster, candidate, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            cluster = candidate;
            matched = true;
        }

        return cluster;
    }

    public static void InitializeSpawnPoints(BotZone[] allBotZones)
    {
        _allSpawnPoints.Clear();
        ConditionalStartingPoints.Clear();
        PlayerSpawnPoints.Clear();
        BackupPlayerSpawnPoints.Clear();
        CombinedSpawnPoints.Clear();
        SpawnHeadings.Clear();
        PlayerPointsByCluster.Clear();
        WavePlayerSpawnPoints.Clear();
        WavePlayerDistances.Clear();

        CachedNonSnipeZones.Clear();
        CurrentMapZones.Clear();

        ReservedSpawnPositions.Clear();
        CachedPmcs.Clear();
        CachedAssaultBots.Clear();
        CachedBosses.Clear();
        CachedConnectedPlayers.Clear();

        CachedZoneSpawnPoints.Clear();
        PendingScavZones.Clear();
        ScavCountsByZone.Clear();
        _scavCountFrame = -1;

        BotsSpawnedPerPlayer = 0.0;

        // Recache spawn points now
        _allSpawnPoints = [.. SpawnPointsCollection.CreateFromScene()];

        PlayerSpawnPoints = [];
        BackupPlayerSpawnPoints = [];
        foreach (var point in _allSpawnPoints)
        {
            SpawnHeadings.TryAdd(point.Position, point.Rotation.eulerAngles.y);
            if (BossSpawnScenarioInitPatch.PathingFixesCandidates?.Contains(point.Id) == true)
            {
                ConditionalStartingPoints.Add(point);
                continue;
            }

            if (BossSpawnScenarioInitPatch.ExcludedBotSpawns.Contains(point.Id))
            {
                continue;
            }

            var cluster = BossSpawnScenarioInitPatch.GetSpawnPointCluster(point.Id);
            var playerPoint = point.Categories.ContainPlayerCategory() && point.Infiltration != null;
            if (playerPoint)
            {
                PlayerSpawnPoints.Add(point);
                if (cluster != null)
                {
                    if (!PlayerPointsByCluster.TryGetValue(cluster, out var members))
                    {
                        members = [];
                        PlayerPointsByCluster.Add(cluster, members);
                    }
                    members.Add(point);
                }
            }

            var key = BotPlacementSystemServer.Models.SpawnClusterOptions.Key(cluster, point.Id);
            if (BossSpawnScenarioInitPatch.ClusterOptions.TryGetValue(key, out var options))
            {
                if (!options.AllowWaves)
                {
                    continue;
                }
                if (options.MinimumPlayerDistance > 0)
                {
                    WavePlayerDistances[point.Id] = options.MinimumPlayerDistance;
                }
            }

            var wavePool = BossSpawnScenarioInitPatch.GetPmcWavePool(point.Id);
            if (playerPoint && (wavePool & PmcWavePool.Player) != 0)
            {
                WavePlayerSpawnPoints.Add(point);
            }

            if ((wavePool & PmcWavePool.Fallback) != 0 && point.Categories.ContainBotCategory() && !point.Categories.ContainBossCategory() && !point.IsSnipeZone)
            {
                BackupPlayerSpawnPoints.Add(point);
            }
        }

        CombinedSpawnPoints =
        [
            .. WavePlayerSpawnPoints,
            .. BackupPlayerSpawnPoints
        ];

        foreach (var botZone in allBotZones)
        {
            var zoneName = botZone.NameZone;
            foreach (var spawnPoint in botZone.SpawnPoints)
            {
                if (spawnPoint.Categories != ESpawnCategoryMask.All && !spawnPoint.Categories.ContainBotCategory())
                {
                    continue;
                }
                if (!CachedZoneSpawnPoints.TryGetValue(zoneName, out var list))
                {
                    list = [];
                    CachedZoneSpawnPoints[zoneName] = list;
                }

                list.Add(spawnPoint);
            }
        }

        Initialized = true;
    }

    public static List<ISpawnPoint> GetZoneSpawnPoints(BotZone botZone)
    {
        return CachedZoneSpawnPoints.TryGetValue(botZone.NameZone, out var points) ? points : [];
    }

    public static BotZone GetNewValidBotZone()
    {
        var randomIndex = UnityEngine.Random.Range(0, CachedNonSnipeZones.Count);
        return CachedNonSnipeZones[randomIndex];
    }

    public static bool IsPlayerHeadless(Player player)
    {
        return player.Profile.Info.MemberCategory == EMemberCategory.UnitTest;
    }

    public static bool IsPlayerHeadless(IPlayer player)
    {
        return player.Profile.Info.MemberCategory == EMemberCategory.UnitTest;
    }

    public static bool RefreshConnectedPlayers()
    {
        var gameWorld = Singleton<GameWorld>.Instance;
        CachedConnectedPlayers.Clear();
        if (gameWorld == null)
        {
            return false;
        }

        foreach (var player in gameWorld.AllAlivePlayersList)
        {
            if (player == null || player.Profile?.Info == null || IsPlayerHeadless(player))
            {
                continue;
            }
            if (!player.IsYourPlayer && Spawning.HumanRaidRegistration.RemoteStart?.Invoke(player.ProfileId) == null)
            {
                continue;
            }
            if (player.HealthController?.IsAlive == true)
            {
                CachedConnectedPlayers.Add(player);
            }
        }

        return CachedConnectedPlayers.Count > 0;
    }

    public static async Task RunWhenHumanReady(BotSpawner spawner, BotCreationData data, Action spawn)
    {
        var token = spawner._cancellationTokenSource.Token;
        if (_waitingSpawner != spawner || _humanPlayerWait == null || _humanPlayerWait.IsCompleted)
        {
            _waitingSpawner = spawner;
            _humanPlayerWait = WaitForHumanPlayer(spawner);
        }

        if (await _humanPlayerWait && _waitingSpawner == spawner && !token.IsCancellationRequested && !spawner._gameEnd && !data.SpawnStopped)
        {
            spawn();
        }
    }

    public static async void HandleExceptions(this Task task)
    {
        try
        {
            await task;
        }
        catch (Exception e)
        {
            Plugin.LogSource.LogError(e);
        }
    }

    public static void StopWaitingForHumanPlayer()
    {
        _waitingSpawner = null;
        _humanPlayerWait = null;
    }

    private static async Task<bool> WaitForHumanPlayer(BotSpawner spawner)
    {
        var token = spawner._cancellationTokenSource.Token;
        var warningTime = DateTime.UtcNow.AddSeconds(Plugin.RaidSettings.ConnectedPlayerTimeout);
        var warned = false;
        while (!spawner._gameEnd && !token.IsCancellationRequested && _waitingSpawner == spawner)
        {
            if (!Spawning.HumanRaidRegistration.WaitingForOpeningRoster && RefreshConnectedPlayers())
            {
                if (AbpsConfig.DebugLogging.Value)
                {
                    Plugin.LogSource.LogInfo("Human player ready, resuming pending spawns");
                }

                return true;
            }

            if (!warned && DateTime.UtcNow >= warningTime)
            {
                Plugin.LogSource.LogWarning("Still waiting for a human player. Pmc and scav placements will resume when one is ready.");
                warned = true;
            }

            await Task.Delay(Plugin.RaidSettings.ConnectedPlayerCheckTimer);
        }

        return false;
    }
}
