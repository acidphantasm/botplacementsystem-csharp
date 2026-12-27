using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Comfort.Common;
using EFT;
using EFT.Game.Spawning;
using SPTushonka.Reflection.Utils;
using UnityEngine;

namespace BotPlacementSystemClient.Utils;

internal static class Utility
{
    public static bool Initialized;
    public static BotSpawner StoppedSpawner;
    private static Task<bool> _humanPlayerWait;
    private static BotSpawner _waitingSpawner;
        
    // Spawn Points
    private static List<ISpawnPoint> _allSpawnPoints = [];
    public static List<ISpawnPoint> PlayerSpawnPoints = [];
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

    public static readonly Dictionary<string, string[]> MapHotSpots = new()
    {
        {"rezervbase", ["ZoneSubStorage", "ZoneBarrack"]},
        {"shoreline", ["ZoneSanatorium1", "ZoneSanatorium2"]},
        {"lighthouse", ["Zone_LongRoad", "Zone_Chalet", "Zone_Village"]},
        {"interchange", ["ZoneCenter", "ZoneCenterBot"]},
        {"bigmap", ["ZoneDormitory", "ZoneScavBase", "ZoneOldAZS", "ZoneGasStation"]}
    };

    public static Profile GetPlayerProfile()
    {
        return ClientAppUtils.GetClientApp().GetClientBackEndSession().Profile;
    }

    public static string CurrentLocation
    {
        get
        {
            var gameWorld = Singleton<GameWorld>.Instance;
            return gameWorld != null ? gameWorld.LocationId.ToLowerInvariant() : "default";
        }
    }
        
    public static void InitializeSpawnPoints(BotZone[] allBotZones)
    {
        _allSpawnPoints.Clear();
        PlayerSpawnPoints.Clear();
        BackupPlayerSpawnPoints.Clear();
        CombinedSpawnPoints.Clear();
            
        CachedNonSnipeZones.Clear();
        CurrentMapZones.Clear();
            
        ReservedSpawnPositions.Clear();
        CachedPmcs.Clear();
        CachedAssaultBots.Clear();
        CachedBosses.Clear();
        CachedConnectedPlayers.Clear();
            
        CachedZoneSpawnPoints.Clear();
            
        BotsSpawnedPerPlayer = 0.0;
            
        // Recache spawn points now
        _allSpawnPoints = [.. SpawnPointsCollection.CreateFromScene()];
    
        PlayerSpawnPoints =
        [
            .. _allSpawnPoints
                .Where(x => x.Categories.ContainPlayerCategory() && x.Infiltration != null)
        ];
        
        BackupPlayerSpawnPoints =
        [
            .. _allSpawnPoints
                .Where(x => x.Categories.ContainBotCategory()
                            && !x.Categories.ContainBossCategory()
                            && !x.IsSnipeZone)
        ];
        
        CombinedSpawnPoints =
        [
            .. PlayerSpawnPoints,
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
            if (player == null || player.IsAI || player.Profile?.Info == null || IsPlayerHeadless(player) || (!player.IsYourPlayer && player.Profile.Info.Settings?.Role == WildSpawnType.marksman))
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
            spawn();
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
        var warningTime = DateTime.UtcNow.AddSeconds(Plugin.ConnectedPlayerTimeout);
        var warned = false;
        while (!spawner._gameEnd && !token.IsCancellationRequested && _waitingSpawner == spawner)
        {
            if (RefreshConnectedPlayers())
            {
                if (Plugin.DebugLogging)
                    Plugin.LogSource.LogInfo("Human player ready, resuming pending spawns");

                return true;
            }

            if (!warned && DateTime.UtcNow >= warningTime)
            {
                Plugin.LogSource.LogWarning("Still waiting for a human player. PMC and scav placements will resume when one is ready.");
                warned = true;
            }

            await Task.Delay(Plugin.ConnectedPlayerCheckTimer);
        }

        return false;
    }
}
