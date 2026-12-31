using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using Il2CppSystems.Effects;
using UnityEngine;

namespace BotPlacementSystemClient.Utils;

public class BotDespawner : MonoBehaviour
{
    public BotDespawner(IntPtr pointer) : base(pointer)
    {
    }

    private BotsController _botsController;
    private float _nextScavCheck;
    private float _nextPmcCheck;

    public void Initialize(BotsController botsController)
    {
        _botsController = botsController;
        _nextScavCheck = Time.time + Plugin.RaidSettings.ScavDespawnTimer;
        _nextPmcCheck = Time.time + Plugin.RaidSettings.PmcDespawnTimer;
    }

    private void Update()
    {
        var settings = Plugin.RaidSettings;
        var now = Time.time;
        var checkScavs = settings.DespawnScavs && now >= _nextScavCheck;
        var checkPmcs = settings.DespawnPmcs && now >= _nextPmcCheck;
        if (!checkScavs && !checkPmcs || _botsController == null || _botsController.BotSpawner == Utility.StoppedSpawner)
        {
            return;
        }

        if (checkScavs)
        {
            _nextScavCheck = now + settings.ScavDespawnTimer;
        }

        if (checkPmcs)
        {
            _nextPmcCheck = now + settings.PmcDespawnTimer;
        }

        if (!Utility.RefreshConnectedPlayers())
        {
            return;
        }

        var center = GetPlayerCountAndCenter();
        if (checkScavs)
        {
            DespawnDistantBots(Utility.CachedAssaultBots, center, settings.ScavDespawnDistance);
        }
        if (checkPmcs)
        {
            DespawnDistantBots(Utility.CachedPmcs, center, settings.PmcDespawnDistance);
        }
    }

    private void DespawnDistantBots(List<Player> bots, Vector3 center, float distance)
    {
        foreach (var bot in bots.ToArray())
        {
            if (bot == null || bot.HealthController?.IsAlive != true || bot.AIData?.BotOwner == null)
            {
                continue;
            }

            if (Vector3.Distance(bot.Position, center) >= distance)
            {
                AttemptToDespawnBot(_botsController, bot.AIData.BotOwner);
            }
        }
    }

    private static Vector3 GetPlayerCountAndCenter()
    {
        var centerPoint = Vector3.zero;
        var count = 0;

        foreach (var player in Utility.CachedConnectedPlayers)
        {
            if (player == null || !player.HealthController.IsAlive)
            {
                continue;
            }

            centerPoint += player.Position;
            count++;
        }

        return count == 0 ? centerPoint : centerPoint / count;
    }

    private static void AttemptToDespawnBot(BotsController botsController, BotOwner botToDespawn)
    {
        var gameWorld = Singleton<GameWorld>.Instance;

        if (gameWorld == null)
        {
            return;
        }

        var botPlayer = botToDespawn.GetPlayer;

        Singleton<Effects>.Instance?.EffectsCommutator?.StopBleedingForPlayer(botPlayer);
        gameWorld.UnregisterPlayer(botToDespawn);
        gameWorld.UnregisterPlayer(botPlayer);
        botToDespawn.Deactivate();
        botToDespawn.Dispose();
        botsController.BotDied(botToDespawn);
        botsController.DestroyInfo(botPlayer);
        DestroyImmediate(botToDespawn.gameObject);
        Destroy(botToDespawn);
    }
}
