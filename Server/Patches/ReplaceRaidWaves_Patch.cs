using System.Reflection;
using BotPlacementSystemServer.Controllers;
using HarmonyLib;
using SPTarkov.DI.Annotations;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Services.InRaid;

namespace BotPlacementSystemServer.Patches;

[Injectable]
public class ReplaceRaidWavesPatch : AbstractPatch
{
    private static MapSpawns _mapSpawns = null!;

    public ReplaceRaidWavesPatch(MapSpawns mapSpawns)
    {
        _mapSpawns = mapSpawns;
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(LocationLifecycleService),"RollBossWaves");
    }

    [PatchPrefix]
    public static bool Prefix(string name, LocationBase locationBase)
    {
        return !_mapSpawns.ApplyRaidWaves(name, locationBase);
    }
}
