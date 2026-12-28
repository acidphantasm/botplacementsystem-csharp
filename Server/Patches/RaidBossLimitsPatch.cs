using System.Collections.Concurrent;
using System.Reflection;
using BotPlacementSystemServer.Controllers;
using BotPlacementSystemServer.Models;
using HarmonyLib;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Eft.Match;
using SPTarkov.Server.Core.Services.InRaid;

namespace BotPlacementSystemServer.Patches;

[Injectable]
public class RaidBossLimitsPatch : AbstractPatch
{
    private static MapSpawns _maps = null!;
    public static readonly ConcurrentDictionary<MongoId, RaidBossLimits> Sessions = new();

    public RaidBossLimitsPatch(MapSpawns maps)
    {
        _maps = maps;
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(LocationLifecycleService), nameof(LocationLifecycleService.StartLocalRaidAsync));
    }

    [PatchPostfix]
    public static void Postfix(MongoId sessionId, ref Task<StartLocalRaidResponseData> __result)
    {
        __result = Capture(sessionId, __result);
    }

    private static async Task<StartLocalRaidResponseData> Capture(MongoId sessionId, Task<StartLocalRaidResponseData> request)
    {
        var response = await request;
        Sessions[sessionId] = new RaidBossLimits(response.ServerId, _maps.GetRaidLimits(response.LocationLoot));
        return response;
    }
}

public record RaidBossLimits(string? ServerId, BossLimits Limits);
