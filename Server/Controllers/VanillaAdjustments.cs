using BotPlacementSystemServer.Globals;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Utils.Cloners;

namespace BotPlacementSystemServer.Controllers;

[Injectable]
public class VanillaAdjustments(
    ICloner cloner,
    LocationConfig locationConfig,
    PmcConfig pmcConfig,
    BotConfig botConfig)
{

    public void DisableVanillaSettings()
    {
        // LocationConfig.SplitWaveIntoSingleSpawnSettins.Enabled = false;
        locationConfig.RogueLighthouseSpawnTimeSettings.Enabled = false;
        locationConfig.AddOpenZonesToAllMaps = false;
        locationConfig.EnableBotTypeLimits = false;
    }

    public void DisableNewSpawnSystem(LocationBase locationBase)
    {
        locationBase.NewSpawn = false;
        locationBase.OfflineNewSpawn = false;
        locationBase.OldSpawn = true;
        locationBase.OfflineOldSpawn = true;
    }

    public void DisableOldSpawnSystem(LocationBase locationBase)
    {
        locationBase.NewSpawn = true;
        locationBase.OfflineNewSpawn = true;
        locationBase.OldSpawn = false;
        locationBase.OfflineOldSpawn = false;
    }

    public void EnableAllSpawnSystems(LocationBase locationBase)
    {
        locationBase.NewSpawn = true;
        locationBase.OfflineNewSpawn = true;
        locationBase.OldSpawn = true;
        locationBase.OfflineOldSpawn = true;
        locationBase.NonWaveGroupScenario.Chance = 0;
    }

    public void DisableAllSpawnSystems(LocationBase locationBase)
    {
        locationBase.NewSpawn = false;
        locationBase.OfflineNewSpawn = false;
        locationBase.OldSpawn = false;
        locationBase.OfflineOldSpawn = false;
    }

    public void AdjustNewWaveSettings(LocationBase locationBase, Models.ScavWaveConfig settings)
    {
        var stopTime = (int)Math.Clamp(Math.Truncate(locationBase.EscapeTimeLimit) * 60 - settings.StopSpawns, 0, int.MaxValue);
        if (settings.EnableCustomTimers && (locationBase.Id.Contains("factory") || locationBase.Id.Contains("labyrinth") || locationBase.Id.Contains("laboratory")))
        {
            // Start-Stop Time for spawns
            locationBase.BotStart = settings.StartSpawns;
            locationBase.BotStop = stopTime;

            // Start-Stop wave times for active spawning
            locationBase.BotSpawnTimeOnMin = 45;
            locationBase.BotSpawnTimeOnMax = 75;

            // Start-Stop wave wait times between active spawning
            locationBase.BotSpawnTimeOffMin = 120;
            locationBase.BotSpawnTimeOffMax = 240;

            // Probably how often it checks to spawn while active spawning
            locationBase.BotSpawnPeriodCheck = 15;

            // Bot count required to trigger a spawn
            locationBase.BotSpawnCountStep = 1;
        }
        else
        {
            // Start-Stop Time for spawns
            locationBase.BotStart = settings.StartSpawns;
            locationBase.BotStop = stopTime;

            // Start-Stop wave times for active spawning
            locationBase.BotSpawnTimeOnMin = settings.ActiveTimeMin;
            locationBase.BotSpawnTimeOnMax = settings.ActiveTimeMax;

            // Start-Stop wave wait times between active spawning
            locationBase.BotSpawnTimeOffMin = settings.QuietTimeMin;
            locationBase.BotSpawnTimeOffMax = settings.QuietTimeMax;

            // Probably how often it checks to spawn while active spawning
            locationBase.BotSpawnPeriodCheck = settings.CheckToSpawnTimer;

            // Bot count required to trigger a spawn
            locationBase.BotSpawnCountStep = settings.PendingBotsToTrigger;
        }

        locationBase.BotLocationModifier.NonWaveSpawnBotsLimitPerPlayer = settings.NonWaveSpawnBotsLimitPerPlayer;
        locationBase.BotLocationModifier.NonWaveSpawnBotsLimitPerPlayerPvE = settings.NonWaveSpawnBotsLimitPerPlayer;
    }


    public void CheckAndAddScavBrainTypes()
    {
        foreach (var (map, source) in new[] { ("labyrinth", "laboratory"), ("icebreaker", "shoreline"), ("terminal", "shoreline") })
        {
            foreach (var brains in pmcConfig.PmcType.Values)
            {
                if (!brains.ContainsKey(map))
                {
                    brains[map] = cloner.Clone(brains[source])!;
                }
            }

            if (!botConfig.PlayerScavBrainType.ContainsKey(map))
            {
                botConfig.PlayerScavBrainType[map] = cloner.Clone(botConfig.PlayerScavBrainType[source])!;
            }

            if (!botConfig.AssaultBrainType.ContainsKey(map))
            {
                botConfig.AssaultBrainType[map] = cloner.Clone(botConfig.AssaultBrainType[source])!;
            }
        }
    }

    public void FixPmcHostility(LocationBase locationBase)
    {
        if (locationBase.BotLocationModifier.AdditionalHostilitySettings is { } settings)
        {
            var hostility = settings.ToList();
            for (var bot = 0; bot < hostility.Count; bot++)
            {
                if (hostility[bot].BotRole != "pmcUSEC" && hostility[bot].BotRole != "pmcBEAR")
                {
                    continue;
                }
                
                var newHostilitySettings = cloner.Clone(ModConfig.HostilityDefaults)!;
                newHostilitySettings.BotRole = hostility[bot].BotRole;
                newHostilitySettings.AlwaysEnemies = hostility[bot].AlwaysEnemies ?? newHostilitySettings.AlwaysEnemies;
                newHostilitySettings.AlwaysFriends = hostility[bot].AlwaysFriends ?? newHostilitySettings.AlwaysFriends;
                hostility[bot] = newHostilitySettings;
            }
            locationBase.BotLocationModifier.AdditionalHostilitySettings = hostility;
        }
    }

    public static void ApplyPmcHostility(LocationBase location)
    {
        foreach (var data in location.BotLocationModifier.AdditionalHostilitySettings ?? [])
        {
            if (data.BotRole is not ("pmcUSEC" or "pmcBEAR"))
            {
                continue;
            }

            data.SavageEnemyChance = 100;
            data.BearEnemyChance = 100;
            data.UsecEnemyChance = 100;
            data.SavagePlayerBehaviour = "AlwaysEnemies";

            if (data.ChancedEnemies != null)
            {
                data.ChancedEnemies = data.ChancedEnemies.ConvertAll(enemy => enemy with { EnemyChance = 100 });
            }
        }
    }
}
