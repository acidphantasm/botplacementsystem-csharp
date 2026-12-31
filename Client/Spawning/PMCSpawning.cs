using System;
using System.Collections.Generic;
using Il2CppSystem.Threading;
using System.Threading.Tasks;
using BotPlacementSystemClient.Utils;
using Comfort.Common;
using EFT;
using EFT.Game.Spawning;
using UnityEngine;
using SPTushonka.Reflection.Il2Cpp;

namespace BotPlacementSystemClient.Spawning;

public class PmcGroupSpawner : MonoBehaviour
{
    public PmcGroupSpawner(IntPtr pointer) : base(pointer)
    {
    }

    private static BotBossSpawn _bossSpawnerClass;
    private static BotSpawner _botSpawner;
    private static IBotCreator _iBotCreator;

    public static readonly Dictionary<string, HashSet<string>> AllPmcGroups = new();
    private static readonly Dictionary<string, string> FollowerToLeader = new();

    internal static bool HasApprovedStartingCluster(string profileId, string cluster, out string start)
    {
        var leader = FollowerToLeader.GetValueOrDefault(profileId) ?? profileId;
        return StartingPmcPositions.OpeningClusters.TryGetValue(leader, out start) && StartingPmcPositions.Approved(cluster, start);
    }

    private static readonly Dictionary<string, BotsGroup> LeaderGroups = new();

    public static bool Initialized;

    internal static bool TryGetSquadHostility(BotsGroup group, IPlayer player, out BotHostilityStatus status)
    {
        status = default;
        if (group.InitialBotType is not (WildSpawnType.pmcBEAR or WildSpawnType.pmcUSEC) || !player.IsAI)
        {
            return false;
        }

        var leaderId = group._initialBot?.ProfileId;
        if (leaderId == null || !AllPmcGroups.TryGetValue(leaderId, out var followers))
        {
            return false;
        }

        var targetId = player.Profile?.ProfileId;
        if (targetId == null)
        {
            return false;
        }

        if (targetId == leaderId || followers.Contains(targetId))
        {
            status = BotHostilityStatus.Ally;
            return true;
        }

        if (AllPmcGroups.ContainsKey(targetId) || FollowerToLeader.ContainsKey(targetId))
        {
            status = BotHostilityStatus.Enemy;
            return true;
        }

        return false;
    }

    public static void InitializePmcSpawner(BotBossSpawn bossSpawnerClass, BotSpawner botSpawner, IBotCreator botCreator)
    {
        AllPmcGroups.Clear();
        FollowerToLeader.Clear();
        LeaderGroups.Clear();

        _bossSpawnerClass = bossSpawnerClass;
        _botSpawner = botSpawner;
        _iBotCreator = botCreator;

        Initialized = true;
    }

    public static Task StartSpawnPmcGroup(BotCreationData creationData, BossLocationSpawn wave, BotSpawnParams spawnParams, int followersCount, BotZone botZone, List<ISpawnPoint> openedPositions)
    {
        var groupSpawn = new BotBossSpawn.__c__DisplayClass24_0
        {
            __4__this = _bossSpawnerClass,
            creationData = creationData,
            botZone = botZone,
            followersCount = followersCount,
            spawnParams = spawnParams,
            wave = wave,
            openedPositions = openedPositions.ToIl2CppList()
        };

        var time = groupSpawn.wave.Time;
        groupSpawn.spawnParams.ShallBeGroup = new ShallBeGroupParams(true, true, groupSpawn.followersCount + 1);
        var botProfileDataClass = new GetProfileDataParams(EPlayerSide.Savage, groupSpawn.wave.BossType, groupSpawn.wave.BossDif, time, groupSpawn.spawnParams);
        groupSpawn.side = EPlayerSide.Savage;
        var isStartingWave = groupSpawn.wave.IsStartWave();
        var spawnPoint = groupSpawn.openedPositions[0];
        groupSpawn.openedPositions.Remove(spawnPoint);
        groupSpawn.spawnProcessData = new BotBossSpawn.BossSpawnProcess(groupSpawn.wave, groupSpawn.botZone, spawnPoint);
        _bossSpawnerClass._spawnProcess.Add(groupSpawn.spawnProcessData);

        var leaderProfileId = creationData.Profiles[0].ProfileId;

        if (!AllPmcGroups.ContainsKey(leaderProfileId))
        {
            AllPmcGroups[leaderProfileId] = new HashSet<string>();
        }

        if (isStartingWave)
        {
            var canSpawn = _bossSpawnerClass._spawner.CanSpawnRole(botProfileDataClass);
            if (AbpsConfig.DebugLogging.Value)
            {
                Plugin.LogSource.LogInfo($"{creationData.Profiles[0].Nickname} | CanSpawnRole: {canSpawn}");
            }

            if (!canSpawn)
            {
                _bossSpawnerClass._spawnProcess.Remove(groupSpawn.spawnProcessData);
                return Task.CompletedTask;
            }
        }

        if (AbpsConfig.DebugLogging.Value)
        {
            Plugin.LogSource.LogInfo($"{creationData.Profiles[0].Nickname} | Starting leader activation | Leader={leaderProfileId} | Followers={followersCount}");
        }

        SpawnLeader(groupSpawn.creationData, spawnPoint, groupSpawn.botZone, groupSpawn.followersCount, botProfileDataClass, owner =>
        {
            groupSpawn._SpawnBossAndFollowers_b__0(owner);
            if (AbpsConfig.DebugLogging.Value)
            {
                Plugin.LogSource.LogInfo($"{owner.Profile.Nickname} | Leader activation callback | Leader={leaderProfileId} | State={owner.BotState}");
            }

            if (groupSpawn.followersCount > 0)
            {
                LeaderGroups[leaderProfileId] = owner.BotsGroup;
                if (AbpsConfig.DebugLogging.Value)
                {
                    Plugin.LogSource.LogInfo($"{owner.Profile.Nickname} | Starting follower spawns | Leader={leaderProfileId} | Followers={groupSpawn.followersCount}");
                }

                SpawnFollowers(groupSpawn.creationData, groupSpawn.botZone, groupSpawn.followersCount, groupSpawn.spawnParams, groupSpawn.wave, groupSpawn.side, new List<ISpawnPoint>(groupSpawn.openedPositions), true, leaderProfileId).HandleExceptions();
            }
        });

        return Task.CompletedTask;
    }

    private static void SpawnLeader(BotCreationData creationData, ISpawnPoint point, BotZone spawnZone, int followers, GetProfileDataParams data, Action<BotOwner> callback)
    {
        if (AbpsConfig.DebugLogging.Value)
        {
            Plugin.LogSource.LogInfo($"{creationData.Profiles[0].Nickname} | SpawnLeader: SpawnStopped={creationData.SpawnStopped} ProfileCount={creationData.Profiles.Count}");
        }

        var activation = new BotBossSpawn.__c__DisplayClass28_0
        {
            data = data,
            followers = followers,
            callback = callback
        };

        List<ISpawnPoint> list = [point];
        SpawnBotsInZoneOnPositions(list, spawnZone, creationData, activation._SpawnBossMain_b__0);
    }

    private static async Task SpawnFollowers(BotCreationData bossCreationData, BotZone zone, int followersCount, BotSpawnParams spawnParams, BossLocationSpawn wave, EPlayerSide side, List<ISpawnPoint> pointsToSpawn, bool forceSpawn, string leaderProfileId)
    {
        var waveEscorts = wave.GetEscors();
        List<BossLocationSpawnSubData> escorts = waveEscorts == null ? null : new List<BossLocationSpawnSubData>(waveEscorts);
        if (escorts is { Count: > 0 })
        {
            await GenerateFollowerData(bossCreationData, zone, side, wave, escorts, spawnParams, pointsToSpawn, forceSpawn, leaderProfileId);
        }
        else if (followersCount > 0)
        {
            var botCreationData = await BotCreationData.Create(new GetProfileDataParams(EPlayerSide.Savage, wave.EscortType, wave.EscortDif, wave.Time, spawnParams), _iBotCreator, followersCount, _botSpawner).AsManaged();
            RegisterFollowers(leaderProfileId, botCreationData.Profiles);
            TryToSpawnInZoneAndDelay(zone, botCreationData, false, true, pointsToSpawn, forceSpawn);
        }
    }

    private static async Task GenerateFollowerData(BotCreationData creationData, BotZone zone, EPlayerSide side, BossLocationSpawn wave, List<BossLocationSpawnSubData> escorts, BotSpawnParams spawnParams, List<ISpawnPoint> pointsToSpawn, bool forceSpawn, string leaderProfileId)
    {
        if (wave.EscortCount > pointsToSpawn.Count)
        {
            pointsToSpawn = null;
        }

        foreach (var bossLocationSpawnSubData in escorts)
        {
            List<ISpawnPoint> list = null;
            if (pointsToSpawn != null)
            {
                list = new List<ISpawnPoint>();
                for (var i = 0; i < bossLocationSpawnSubData.BossEscortAmount; i++)
                {
                    if (pointsToSpawn.Count > 0)
                    {
                        var spawnPoint = pointsToSpawn[0];
                        list.Add(spawnPoint);
                        pointsToSpawn.Remove(spawnPoint);
                    }
                }
                if (bossLocationSpawnSubData.BossEscortAmount != list.Count)
                {
                    list = null;
                }
            }

            var result = await BotCreationData.Create(new GetProfileDataParams(side, bossLocationSpawnSubData.BossEscortType, bossLocationSpawnSubData.EscortDifficulty, wave.Time, spawnParams), _iBotCreator, bossLocationSpawnSubData.BossEscortAmount, _botSpawner).AsManaged();
            RegisterFollowers(leaderProfileId, result.Profiles);
            TryToSpawnInZoneAndDelay(zone, result, false, true, list, forceSpawn);
            await Task.Yield();
            list = null;
        }
    }

    private static void RegisterFollowers(string leaderProfileId, IEnumerable<Profile> profiles)
    {
        if (!AllPmcGroups.TryGetValue(leaderProfileId, out var followerSet))
        {
            followerSet = new HashSet<string>();
            AllPmcGroups[leaderProfileId] = followerSet;
        }

        foreach (var profile in profiles)
        {
            followerSet.Add(profile.ProfileId);
            FollowerToLeader[profile.ProfileId] = leaderProfileId;
            if (AbpsConfig.DebugLogging.Value)
            {
                Plugin.LogSource.LogInfo($"{profile.Nickname} | Registered follower | Follower={profile.ProfileId} | Leader={leaderProfileId}");
            }
        }
    }

    private static void SpawnBotsInZoneOnPositions(List<ISpawnPoint> openedPositions, BotZone botZone, BotCreationData data, Action<BotOwner> callback = null)
    {
        AddSpawnPointDataAndSpawn(openedPositions, botZone, data, callback, _botSpawner._cancellationTokenSource.Token).HandleExceptions();
    }

    private static async Task AddSpawnPointDataAndSpawn(List<ISpawnPoint> spawnPoints, BotZone botZone, BotCreationData data, Action<BotOwner> callback, CancellationToken cancellationToken)
    {
        _botSpawner._inSpawnProcess += spawnPoints.Count;
        if (!data.SpawnStopped)
        {
            if (!cancellationToken.IsCancellationRequested)
            {
                var headings = new Dictionary<string, float>(spawnPoints.Count);
                for (var i = 0; i < spawnPoints.Count; i++)
                {
                    var spawnPoint = spawnPoints[i];
                    headings[data.Profiles[i].ProfileId] = spawnPoint.Rotation.eulerAngles.y;

                    if (spawnPoint.Categories.ContainPlayerCategory())
                    {
                        var corePointID = Singleton<IBotGame>.Instance.BotsController.CoversData.GetClosest(spawnPoint.Position).CorePointInGame.Id;
                        if (AbpsConfig.DebugLogging.Value)
                        {
                            Plugin.LogSource.LogInfo(
                                $"{data.Profiles[i].Nickname} - {i} | CorePoint ContainPlayerCategory, old {spawnPoint.CorePointId} -> {corePointID}");
                        }
                        data.AddPosition(spawnPoint.Position, corePointID);
                    }
                    else
                    {
                        if (AbpsConfig.DebugLogging.Value)
                        {
                            Plugin.LogSource.LogInfo(
                                $"{data.Profiles[i].Nickname} - {i} | CorePoint is good ({spawnPoint.CorePointId})");
                        }
                        data.AddPosition(spawnPoint.Position, spawnPoint.CorePointId);
                    }
                }
                spawnPoints.Clear();
                SpawnBot(botZone, data, owner =>
                {
                    if (headings.TryGetValue(owner.ProfileId, out var yaw))
                    {
                        owner.GetPlayer.Rotation = new Vector2(yaw, 0f);
                    }
                    callback?.Invoke(owner);
                }, cancellationToken);
                await Task.Yield();
            }
        }
    }

    private static void TryToSpawnInZoneAndDelay(BotZone botZone, BotCreationData data, bool withCheckMinMax, bool newWave, List<ISpawnPoint> pointsToSpawn = null, bool forcedSpawn = false)
    {
        if (data.SpawnStopped)
        {
            return;
        }

        if (TryToSpawnInZoneInner(botZone, data, data.Count, withCheckMinMax, newWave, pointsToSpawn, forcedSpawn))
        {
            return;
        }

        var delayService = _botSpawner.SpawnDelaysService;
        var pendingSpawn = new SimpleBotSpawnDelayModel(botZone, data.Count, data, new Action<SimpleBotSpawnDelayModel>(RetrySpawn));
        delayService.Add(pendingSpawn);
        if (AbpsConfig.DebugLogging.Value)
        {
            LogFollowerDelay(data, delayService.DelaysModels.Contains(pendingSpawn) ? "Follower deferred" : "Follower delay rejected");
        }

        void RetrySpawn(SimpleBotSpawnDelayModel delay)
        {
            if (AbpsConfig.DebugLogging.Value)
            {
                LogFollowerDelay(data, "Retrying follower spawn");
            }

            if (TryToSpawnInZoneInner(botZone, data, delay.Count, withCheckMinMax, false, pointsToSpawn, forcedSpawn))
            {
                delayService.Remove(delay, SpawnDelaysService.ERemoveDelayReason.NoOneToSpawn);
            }
        }
    }

    private static void LogFollowerDelay(BotCreationData data, string message)
    {
        foreach (var profile in data.Profiles)
        {
            if (FollowerToLeader.TryGetValue(profile.ProfileId, out var leaderId))
            {
                Plugin.LogSource.LogInfo($"{profile.Nickname} | {message} | Follower={profile.ProfileId} | Leader={leaderId}");
            }
        }
    }

    private static bool TryToSpawnInZoneInner(BotZone botZone, BotCreationData data, int count, bool withCheckMinMax, bool newWave, List<ISpawnPoint> pointsToSpawn = null, bool forcedSpawn = false)
    {
        if (data.SpawnStopped)
        {
            return true;
        }

        if (DebugBotData.UseDebugData && DebugBotData.Instance.spawnInstantly)
        {
            forcedSpawn = true;
        }

        if (!_botSpawner._botCreator.StartProfilesLoaded)
        {
            return false;
        }

        if (DebugBotData.UseDebugData && DebugBotData.Instance.spawnInstantly)
        {
            var array = pointsToSpawn ?? new List<ISpawnPoint>(_botSpawner._spawnSystem.SelectAISpawnPoints(data, botZone, count, null, ActionIfNotEnoughPoints.DuplicateIfAtLeastOne));
            SpawnBotsInZoneOnPositions(array, botZone, data);
            return true;
        }

        if (!data.CanAtZoneByType(botZone, _botSpawner.BotGame.BotsController.ZonesLeaveController))
        {
            return false;
        }

        _botSpawner._bots.GetListByZone(botZone);
        var isTimedBossOrFollower = data.IsBossOrFollowerByTime();

        if (withCheckMinMax && !botZone.HaveFreeSpace(count) && !isTimedBossOrFollower && !forcedSpawn)
        {
            return false;
        }

        if (newWave)
        {
            var count1 = count;
            void OnSpawnedWave(SpawnedWave x) => new SpawnedWave(botZone, count1, data);
            _botSpawner.OnSpawnedWave += OnSpawnedWave;
        }

        int blockedCount;
        int allowedCount;
        if (withCheckMinMax && !forcedSpawn)
        {
            _botSpawner.CheckOnMax(count, out blockedCount, out allowedCount);
        }
        else
        {
            blockedCount = 0;
            allowedCount = count;
        }

        if (AbpsConfig.DebugLogging.Value)
        {
            var alive = 0;
            foreach (var owner in _botSpawner._bots.BotOwners)
            {
                alive++;
            }

            Plugin.LogSource.LogInfo($"{data.Profiles[0].Nickname} | SpawnCheck Req:{count} Block:{blockedCount} Allow:{allowedCount} Alive:{alive} InProcess:{_botSpawner._inSpawnProcess} Max:{_botSpawner.MaxBots}");
        }

        if (blockedCount > 0)
        {
            return false;
        }

        if (allowedCount > 0)
        {
            if (isTimedBossOrFollower)
            {
                data.IsSpawnOnStart();
            }

            count = allowedCount;
            List<ISpawnPoint> selectedPoints;
            if (pointsToSpawn != null)
            {
                selectedPoints = pointsToSpawn;
            }
            else
            {
                selectedPoints = new List<ISpawnPoint>(_botSpawner._spawnSystem.SelectAISpawnPoints(data, botZone, count, null, ActionIfNotEnoughPoints.DuplicateIfAtLeastOne));
                if (count > selectedPoints.Count)
                {
                    if (!forcedSpawn)
                    {
                        return false;
                    }
                    selectedPoints = new List<ISpawnPoint>(_botSpawner._spawnSystem.SelectAISpawnPoints(data, botZone, count, null, ActionIfNotEnoughPoints.ReturnFoundPoints));
                }
            }
            SpawnBotsInZoneOnPositions(selectedPoints, botZone, data);
        }
        return true;
    }

    private static void SpawnBot(BotZone zone, BotCreationData data, Action<BotOwner> callback, CancellationToken cancellationToken)
    {
        var activation = new BotSpawner.__c__DisplayClass102_0
        {
            __4__this = _botSpawner,
            data = data,
            callback = callback
        };

        if (_botSpawner._gameEnd)
        {
            return;
        }

        if (activation.data.SpawnStopped)
        {
            if (AbpsConfig.DebugLogging.Value)
            {
                Plugin.LogSource.LogInfo($"{data.Profiles[0].Nickname} | SpawnStopped");
            }

            _botSpawner._inSpawnProcess--;
            return;
        }

        activation.stopWatch = new Il2CppSystem.Diagnostics.Stopwatch();
        activation.stopWatch.Start();
        activation.shallBeGroup = activation.data.SpawnParams != null && activation.data.SpawnParams.ShallBeGroup != null && activation.data.SpawnParams.ShallBeGroup.Group && activation.data.SpawnParams.ShallBeGroup.RemainCount > 0;

        if (activation.shallBeGroup)
        {
            activation.data.SpawnParams?.ShallBeGroup?.DescreaseCount();
        }

        _botSpawner._botCreator.ActivateBot(activation.data, zone, new BotSpawnBossAndGroupParams(data.Profiles[0].Info.Settings.Role.IsBoss(), activation.shallBeGroup), new Func<BotOwner, BotZone, BotSpawnBossAndGroupParams, BotsGroup>(GetGroupAndSetEnemies), new Action<BotOwner>(owner =>
        {
            if (AbpsConfig.DebugLogging.Value && FollowerToLeader.TryGetValue(owner.ProfileId, out var leaderId))
            {
                LogFollowerWhenActive(owner, leaderId);
            }

            activation._ActivateBotFromPool_b__0(owner);
        }), cancellationToken);
    }

    private static void LogFollowerWhenActive(BotOwner owner, string leaderId)
    {
        if (owner.BotState == EBotState.Active)
        {
            OnBotStateChange(owner.BotState);
        }
        else
        {
            owner.OnBotStateChange += OnBotStateChange;
        }

        void OnBotStateChange(EBotState state)
        {
            if (state != EBotState.Active)
            {
                return;
            }

            owner.OnBotStateChange -= OnBotStateChange;
            if (!AbpsConfig.DebugLogging.Value)
            {
                return;
            }

            var actualLeaderId = owner.BotsGroup?._initialBot?.ProfileId;
            Plugin.LogSource.LogInfo($"{owner.Profile.Nickname} | Follower reached Active | Frame={Time.frameCount} | Object={owner.GetPlayer?.name} | Follower={owner.ProfileId} | Leader={leaderId} | ActualLeader={actualLeaderId ?? "unknown"} | LeaderMatches={actualLeaderId == leaderId}");
        }
    }

    private static BotsGroup GetGroupAndSetEnemies(BotOwner bot, BotZone zone, BotSpawnBossAndGroupParams spawnBossGroup)
    {
        var botProfileId = bot.Profile.ProfileId;

        if (AbpsConfig.DebugLogging.Value)
        {
            Plugin.LogSource.LogInfo($"{bot.Profile.Nickname} | GetGroupAndSetEnemies: IsLeader={AllPmcGroups.ContainsKey(botProfileId)} | IsFollower={FollowerToLeader.ContainsKey(botProfileId)}");
        }

        lock (Utility.SpawnPointLock)
        {
            if (!Utility.CachedPmcs.Contains(bot.GetPlayer))
            {
                Utility.CachedPmcs.Add(bot.GetPlayer);
            }

            Utility.ReservedSpawnPositions.RemoveWhere(pos => Vector3.Distance(pos, bot.Position) < 10f);
        }

        if (AllPmcGroups.ContainsKey(botProfileId))
        {
            var botsGroup = _botSpawner.CreateNewGroup(bot, zone, true);

            if (bot.SpawnProfileData.SpawnParams.ShallBeGroup != null)
            {
                botsGroup.TargetMembersCount = bot.SpawnProfileData.SpawnParams.ShallBeGroup.StartCount;
            }

            return botsGroup;
        }

        if (FollowerToLeader.TryGetValue(botProfileId, out var leaderId) && LeaderGroups.TryGetValue(leaderId, out var leaderGroup))
        {
            if (AbpsConfig.DebugLogging.Value)
            {
                Plugin.LogSource.LogInfo($"{bot.Profile.Nickname} | Assigned leader group | Follower={botProfileId} | Leader={leaderId}");
            }

            return leaderGroup;
        }

        if (AbpsConfig.DebugLogging.Value)
        {
            Plugin.LogSource.LogWarning($"{bot.Profile.Nickname} | Falling back to EFT group assignment | Profile={botProfileId} | Leader={leaderId ?? "unregistered"}");
        }

        return _botSpawner.GetGroupAndSetEnemies(bot, zone, spawnBossGroup);
    }
}
