using System.Reflection;
using BotPlacementSystemServer.Models;
using BotPlacementSystemServer.Controllers;
using BotPlacementSystemServer.Patches;
using BotPlacementSystemServer.Service;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;
using SPTarkov.Server.Core.Models.Eft.Match;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Common.Models.Logging;
using SPTarkov.Server.Core.Helpers.Server;

namespace BotPlacementSystemServer.Routers;

[Injectable(TypePriority = OnLoadOrder.Routers + 1)]
public class StaticRouters : StaticRouter
{
    private static JsonUtil _jsonUtil = null!;
    private static HttpResponseUtil _httpResponseUtil = null!;
    private static RaidLifecycleService _raidLifecycleService = null!;
    private static string _savesPath = null!;
    private static ISptLogger<StaticRouters> _logger = null!;

    private static Dictionary<string, Dictionary<string, CustomizedObject>> _bossTrackingData = null!;

    public StaticRouters(
        JsonUtil jsonUtil,
        HttpResponseUtil httpResponseUtil,
        ModHelper modHelper,
        RaidLifecycleService raidLifecycleService,
        ISptLogger<StaticRouters> logger
    ) : base(
        jsonUtil,
        GetCustomRoutes()
    )
    {
        var modPath = modHelper.GetAbsolutePathToModFolder(Assembly.GetExecutingAssembly());
        ;
        _jsonUtil = jsonUtil;
        _httpResponseUtil = httpResponseUtil;
        _savesPath = Path.Join(modPath, "Data");
        _logger = logger;
        _raidLifecycleService = raidLifecycleService;
        _ = Load();
    }

    private static List<RouteAction> GetCustomRoutes()
    {
        return
        [
            new RouteAction("/client/match/local/start",
                async (
                    _,
                    info,
                    _,
                    output,
                    _
                ) =>
                {
                    var data = (StartLocalRaidRequestData)info;
                    _raidLifecycleService.RaidStarted(data.Location!.ToLowerInvariant());

                    return output!;
                },
                typeof(StartLocalRaidRequestData)
            ),
            new RouteAction("/client/match/local/end",
                async (
                    url,
                    info,
                    sessionID,
                    output,
                    token
                ) =>
                {
                    if (!_raidLifecycleService.CacheRebuilt && !string.IsNullOrEmpty(_raidLifecycleService.CurrentMap))
                    {
                        _raidLifecycleService.RaidEnded();
                    }
                    RaidBossLimitsPatch.Sessions.TryRemove(sessionID, out _);

                    return output!;
                },
                typeof(EndLocalRaidRequestData)
            ),
            new RouteAction<SpawnClusterNamesRequest>("/botplacementsystem/spawnClusterNames",
                (
                    _,
                    info,
                    _,
                    _,
                    _
                ) => new ValueTask<string>(_jsonUtil.Serialize(CustomSpawnPoints.GetClusterNames(info.Map))!)
            ),
            new RouteAction<EditSpawnCluster>("/botplacementsystem/editSpawnCluster",
                (
                    _,
                    info,
                    _,
                    _,
                    _
                ) => new ValueTask<string>(_jsonUtil.Serialize(CustomSpawnPoints.EditCluster(info))!)
            ),
            new RouteAction<DeleteSpawnPoint>("/botplacementsystem/deleteSpawnPoint",
                (
                    _,
                    info,
                    _,
                    _,
                    _
                ) => new ValueTask<string>(_jsonUtil.Serialize(CustomSpawnPoints.Delete(info))!)
            ),
            new RouteAction<MoveSpawnPoint>("/botplacementsystem/moveSpawnPoint",
                (
                    _,
                    info,
                    _,
                    _,
                    _
                ) => new ValueTask<string>(_jsonUtil.Serialize(CustomSpawnPoints.Move(info))!)
            ),
            new RouteAction<CustomSpawnPoint>("/botplacementsystem/spawnPoint",
                (
                    _,
                    info,
                    _,
                    _,
                    _
                ) => new ValueTask<string>(_jsonUtil.Serialize(CustomSpawnPoints.Save(info))!)
            ),
            new RouteAction<BossTrackingStats>("/botplacementsystem/save",
                async (
                    _,
                    info,
                    _,
                    _,
                    _
                ) => await SaveBossTrackingData(info)
            ),
            new RouteAction("/botplacementsystem/raidLimits",
                (
                    _,
                    _,
                    sessionId,
                    _,
                    _
                ) => new ValueTask<object>(_jsonUtil.Serialize(RaidBossLimitsPatch.Sessions.GetValueOrDefault(sessionId))!)
            ),
            new RouteAction("/botplacementsystem/load",
                async (
                    _,
                    _,
                    _,
                    _,
                    _
                ) => await new ValueTask<string>(_jsonUtil.Serialize(_bossTrackingData)!)
            )
        ];
    }

    private static ValueTask<string> SaveBossTrackingData(BossTrackingStats info)
    {
        var profileId = info.ProfileId;
        _bossTrackingData[profileId] = info.Data;

        Task.Run(() => Save(profileId));
        return new ValueTask<string>(_httpResponseUtil.NullResponse());
    }

    private static async Task Save(string profileId)
    {
        try
        {
            if (!Directory.Exists(_savesPath))
            {
                Directory.CreateDirectory(_savesPath);
            }

            if (!_bossTrackingData.TryGetValue(profileId, out var data))
            {
                _logger.Warning($"No for profile '{profileId}', skipping");
                return;
            }

            var dataToSave = _jsonUtil.Serialize(data, indented: true);

            var filename = Path.Join(_savesPath, $"{profileId}.json");
            await File.WriteAllTextAsync(filename, dataToSave);
        }
        catch (Exception e)
        {
            _logger.Critical(e.Message);
            throw;
        }
    }

    private static async Task Load()
    {
        try
        {
            _bossTrackingData = new Dictionary<string, Dictionary<string, CustomizedObject>>();

            if (!Directory.Exists(_savesPath))
            {
                Directory.CreateDirectory(_savesPath);
                return;
            }

            var profileFilePaths = Directory.EnumerateFiles(_savesPath, "*.json", SearchOption.TopDirectoryOnly);

            foreach (var filePath in profileFilePaths)
            {
                var fullPath = Path.GetFullPath(filePath);
                var profileId = Path.GetFileNameWithoutExtension(fullPath);

                try
                {
                    var data = await _jsonUtil.DeserializeFromFileAsync<Dictionary<string, CustomizedObject>>(filePath);

                    if (data is null)
                    {
                        _logger.Warning($"Skipping '{profileId}' — JSON empty or unreadable.");
                        continue;
                    }

                    _bossTrackingData[profileId] = data;
                }
                catch (Exception ex)
                {
                    _logger.Warning($"Failed to load profile '{profileId}' from '{fullPath}' : {ex.Message}");
                }
            }
        }
        catch (Exception ex)
        {
            _logger.Warning($"Failed to load StatTrack Profiles: {ex.Message}");
        }
    }
}
