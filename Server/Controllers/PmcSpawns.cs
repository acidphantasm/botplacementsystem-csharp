using BotPlacementSystemServer.Globals;
using BotPlacementSystemServer.Models;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Helpers;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Utils.Cloners;

namespace BotPlacementSystemServer.Controllers;

using SPTarkov.Common.Models.Logging;

[Injectable]
public class PmcSpawns(
    ISptLogger<PmcSpawns> logger,
    ICloner cloner,
    WeightedRandomHelper weightedRandomHelper,
    RandomUtil randomUtil)
{
    public const int MinimumWaveInterval = 90;
    internal const double OpeningSpawnTime = 1.5d;
    internal const string OpeningIdPrefix = "abps-opening-pmc-";

    public List<BossLocationSpawn> GetCustomMapData(string location, double escapeTimeLimit, AbpsConfig config, out PmcWavePreview preview)
    {
        location = location.ToLowerInvariant();

        preview = new PmcWavePreview(escapeTimeLimit, Random.Shared.Next(), []);
        var pmcSpawnInfo = new List<BossLocationSpawn>();

        if (config.PmcConfig.StartingPmcs.Enable)
        {
            pmcSpawnInfo.AddRange(GenerateStartingPmcWaves(location, config));
        }

        var settings = config.PmcConfig.GetMapWaves(location);
        if (settings.Enable)
        {
            pmcSpawnInfo.AddRange(GeneratePmcWaves(settings, preview, config));
        }

        return pmcSpawnInfo;
    }

    private List<BossLocationSpawn> GeneratePmcWaves(WaveConfig settings, PmcWavePreview preview, AbpsConfig config)
    {
        var pmcWaveSpawnInfo = new List<BossLocationSpawn>();
        var difficultyWeights = config.PmcDifficulty;
        var schedule = GetSchedule(settings, preview.RaidMinutes, config.MaxTimedWaves, preview.Seed).ToList();
        var lastEligible = schedule.FindLastIndex(wave => wave.MaxPmcs > 0);
        
        for (var index = 0; index < schedule.Count; index++)
        {
            var wave = schedule[index];
            if (wave.MaxPmcs <= 0)
            {
                continue;
            }

            var minimum = index == lastEligible && pmcWaveSpawnInfo.Count == 0 ? Math.Max(1, wave.MinPmcs) : wave.MinPmcs;
            var pmcCount = randomUtil.GetInt(minimum, wave.MaxPmcs);
            if (pmcCount == 0)
            {
                continue;
            }

            List<PmcWaveGroup> groups = [];
            preview.Groups.Add(new GeneratedPmcWave(index + 1, groups));
            var requiredGroups = Math.Min(wave.MinGroups, pmcCount / 2);
            var currentPmcCount = 0;
            var groupCount = 0;
            var currentSpawnOffset = 0;

            while (currentPmcCount < pmcCount)
            {
                var canBeAGroup = groupCount < wave.MaxGroups;
                var followerCount = 0;
                var remainingSpots = pmcCount - currentPmcCount;
                var isAGroup = remainingSpots > 1 && (groupCount < requiredGroups || settings.MaxFollowerCount > 0 && randomUtil.GetChance100(settings.GroupChance));
                if (isAGroup && canBeAGroup)
                {
                    var reserved = 2 * Math.Max(0, requiredGroups - groupCount - 1);
                    followerCount = Math.Min(remainingSpots - reserved - 1, randomUtil.GetInt(1, Math.Max(1, settings.MaxFollowerCount)));
                    groupCount++;
                }

                var pmcType = randomUtil.GetChance100(config.PmcType.UsecChance) ? "pmcUSEC" : "pmcBEAR";
                var bossDefaultData = cloner.Clone(GetDefaultValuesForBoss(pmcType));
                if (bossDefaultData is null)
                {
                    return pmcWaveSpawnInfo;
                }

                var spawnTime = wave.Time + currentSpawnOffset;
                bossDefaultData[0].BossEscortAmount = followerCount.ToString();
                bossDefaultData[0].Time = spawnTime;
                bossDefaultData[0].BossDifficulty = weightedRandomHelper.GetWeightedValue(difficultyWeights);
                bossDefaultData[0].BossEscortDifficulty = weightedRandomHelper.GetWeightedValue(difficultyWeights);
                bossDefaultData[0].BossZone = "";
                bossDefaultData[0].IgnoreMaxBots = settings.IgnoreMaxBotCaps;

                currentPmcCount += followerCount + 1;
                pmcWaveSpawnInfo.Add(bossDefaultData[0]);
                groups.Add(new PmcWaveGroup(pmcType, followerCount + 1, spawnTime));

                currentSpawnOffset += randomUtil.GetInt(5, 15);
            }

            var lastSecond = (int)(preview.RaidMinutes * 60) - 1;
            if (settings.Schedule == null)
            {
                lastSecond = Math.Min(lastSecond, (int)(preview.RaidMinutes * 60) - settings.StopWavesBeforeEndOfRaidLimit);
            }
            
            if (index + 1 < schedule.Count)
            {
                lastSecond = Math.Min(lastSecond, schedule[index + 1].Time - 1);
            }
            
            var window = Math.Max(0, lastSecond - wave.Time);
            var spread = groups[^1].Time - wave.Time;
            if (spread > window)
            {
                var firstGroup = pmcWaveSpawnInfo.Count - groups.Count;
                for (var i = 0; i < groups.Count; i++)
                {
                    var time = wave.Time + (int)((long)(groups[i].Time - wave.Time) * window / spread);
                    pmcWaveSpawnInfo[firstGroup + i].Time = time;
                    groups[i] = groups[i] with
                    {
                        Time = time
                    };
                }
            }
        }

        return pmcWaveSpawnInfo;
    }

    public static IEnumerable<PmcTimedWave> GetSchedule(WaveConfig settings, double raidMinutes, int maximumWaves, int seed)
    {
        if (!settings.Enable)
        {
            yield break;
        }
        
        if (settings.Schedule != null)
        {
            var previousTime = -MinimumWaveInterval;
            var count = 0;
            foreach (var wave in settings.Schedule.OrderBy(wave => wave.Time))
            {
                if (count >= maximumWaves)
                {
                    yield break;
                }

                if ((long)wave.Time - previousTime < MinimumWaveInterval)
                {
                    continue;
                }

                previousTime = wave.Time;
                count++;
                yield return wave;
            }

            yield break;
        }
        
        var interval = Math.Max(MinimumWaveInterval, settings.SecondsBetweenWaves);
        var available = raidMinutes * 60 - settings.StopWavesBeforeEndOfRaidLimit - settings.DelayBeforeFirstWave;
        var waves = available >= 0 ? Math.Min(maximumWaves, Math.Max(1, Math.Floor(available / interval))) : 0;
        var random = new Random(seed);
        var variance = Math.Min(15, (interval - MinimumWaveInterval) / 2);
        var maximumPmcs = Math.Max(0, settings.MaxBotsPerWave);
        var minimumPmcs = Math.Clamp(settings.MinBotsPerWave, 0, maximumPmcs);
        for (var number = 0; number < waves; number++)
        {
            var time = settings.DelayBeforeFirstWave + number * interval;
            if (number > 0)
            {
                time += random.Next(-variance, variance + 1);
            }

            yield return new PmcTimedWave(time, minimumPmcs, maximumPmcs, 0, settings.MaxGroupCount);
        }
    }

    private List<BossLocationSpawn> GenerateStartingPmcWaves(string location, AbpsConfig config)
    {
        var startingPmcWaveInfo = new List<BossLocationSpawn>();
        var ignoreMaxBotCaps = config.PmcConfig.StartingPmcs.IgnoreMaxBotCaps;
        var mapAsMinMax = config.PmcConfig.StartingPmcs.MapLimits[location];
        var minPmcCount = mapAsMinMax.Min;
        var maxPmcCount = mapAsMinMax.Max;
        var generatedPmcCount = randomUtil.GetInt(minPmcCount, maxPmcCount);
        var groupChance = config.PmcConfig.StartingPmcs.GroupChance;
        var groupLimit = config.PmcConfig.StartingPmcs.MaxGroupCount;
        var maxFollowerCount = config.PmcConfig.StartingPmcs.MaxFollowerCount;
        var difficultyWeights = config.PmcDifficulty;

        var currentPmcCount = 0;
        var groupCount = 0;

        while (currentPmcCount < generatedPmcCount)
        {
            var canBeAGroup = groupCount < groupLimit;
            var followerCount = 0;
            var remainingSpots = generatedPmcCount - currentPmcCount;

            var isAGroup = maxFollowerCount > 0 && remainingSpots > 1 && randomUtil.GetChance100(groupChance);
            if (isAGroup && canBeAGroup)
            {
                followerCount = Math.Min(remainingSpots - 1, randomUtil.GetInt(1, maxFollowerCount));
                groupCount++;
            }

            var pmcType = randomUtil.GetChance100(config.PmcType.UsecChance) ? "pmcUSEC" : "pmcBEAR";
            var bossDefaultData = cloner.Clone(this.GetDefaultValuesForBoss(pmcType));

            if (bossDefaultData is null)
            {
                continue;
            }

            bossDefaultData[0].BossEscortAmount = followerCount.ToString();
            bossDefaultData[0].BossDifficulty = weightedRandomHelper.GetWeightedValue(difficultyWeights);
            bossDefaultData[0].BossEscortDifficulty = weightedRandomHelper.GetWeightedValue(difficultyWeights);
            bossDefaultData[0].BossZone = "";
            bossDefaultData[0].IgnoreMaxBots = ignoreMaxBotCaps;
            bossDefaultData[0].Time = OpeningSpawnTime;
            bossDefaultData[0].SptId = OpeningIdPrefix + startingPmcWaveInfo.Count;
            currentPmcCount += followerCount + 1;
            startingPmcWaveInfo.Add(bossDefaultData[0]);
        }
        return startingPmcWaveInfo;
    }

    private List<BossLocationSpawn>? GetDefaultValuesForBoss(string boss)
    {
        switch (boss)
        {
            case "pmcUSEC":
                return ModConfig.PmcDefaults!.PmcUsec;
            case "pmcBEAR":
                return ModConfig.PmcDefaults!.PmcBear;
            default:
                logger.Error($"[ABPS] PMC not found in config {boss}");
                return null;
        }
    }
}

public record PmcWaveGroup(string Role, int Size, int Time);
public record GeneratedPmcWave(int Number, List<PmcWaveGroup> Groups);
public record PmcWavePreview(double RaidMinutes, int Seed, List<GeneratedPmcWave> Groups);
