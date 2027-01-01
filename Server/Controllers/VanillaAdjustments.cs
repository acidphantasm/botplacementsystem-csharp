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
        locationBase.BotStart = settings.StartSpawns;
        locationBase.BotStop = stopTime;
        locationBase.BotSpawnTimeOnMin = settings.ActiveTimeMin;
        locationBase.BotSpawnTimeOnMax = settings.ActiveTimeMax;
        locationBase.BotSpawnTimeOffMin = settings.QuietTimeMin;
        locationBase.BotSpawnTimeOffMax = settings.QuietTimeMax;
        locationBase.BotSpawnPeriodCheck = settings.CheckToSpawnTimer;
        locationBase.BotSpawnCountStep = settings.PendingBotsToTrigger;
        locationBase.BotLocationModifier.NonWaveSpawnBotsLimitPerPlayer = settings.NonWaveSpawnBotsLimitPerPlayer;
        locationBase.BotLocationModifier.NonWaveSpawnBotsLimitPerPlayerPvE = settings.NonWaveSpawnBotsLimitPerPlayer;
    }


    public void CheckAndAddScavBrainTypes()
    {
        List<(string Map, string Source)> brainDefaults = [("labyrinth", "laboratory"), ("icebreaker", "shoreline"), ("terminal", "shoreline")];
        if (ModConfig.SeasonBackportInstalled)
        {
            brainDefaults.Add(("end_of_line", "laboratory"));
        }

        foreach (var (map, source) in brainDefaults)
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
