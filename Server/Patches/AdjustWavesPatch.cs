using System.Reflection;
using BotPlacementSystemServer.Controllers;
using BotPlacementSystemServer.Helpers;
using HarmonyLib;
using SPTarkov.Reflection.Patching;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Utils;

namespace BotPlacementSystemServer.Patches;

using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.Services.InRaid;

[Injectable]
public class AdjustWavesPatch : AbstractPatch
{
    private static RandomUtil _randomUtil = null!;

    private static LocationTable _locationTable = null!;

    private static MapSpawns _maps = null!;

    public AdjustWavesPatch(RandomUtil randomUtil, LocationTable locationTable, MapSpawns maps)
    {
        _randomUtil = randomUtil;
        _locationTable = locationTable;
        _maps = maps;
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(LocationLifecycleService), "AdjustExtracts");
    }

    [PatchPrefix]
    public static void Prefix(string location, LocationBase locationData)
    {
        if (!BossSpawns.Maps.ContainsKey(location.ToLowerInvariant()))
        {
            return;
        }

        _maps.RefreshCachedRaid(location, locationData);
        if (!_maps.GetRaidLimits(locationData).UseVanillaSpawns)
        {
            VanillaAdjustments.ApplyPmcHostility(locationData);
        }
    }

    [PatchPostfix]
    public static void Postfix(string playerSide, string location, LocationBase locationData)
    {
        if (!BossSpawns.Maps.ContainsKey(location.ToLowerInvariant()) || _maps.GetRaidLimits(locationData).UseVanillaSpawns || !string.Equals(playerSide, "savage", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var mapBase = locationData;
        var simulatedStart = (_locationTable.GetDictionary()[MapSpawns.LocationKey(_locationTable, location)].Base.EscapeTimeLimit - mapBase.EscapeTimeLimit) * 60d;
        if (simulatedStart <= 0)
        {
            return;
        }

        var remainingSeconds = Math.Max(0d, mapBase.EscapeTimeLimit * 60);
        var openingCount = mapBase.BossLocationSpawn.Where(spawn => spawn.Time is { } time && NumberHelper.Approximately(time, PmcSpawns.OpeningSpawnTime) && IsPmc(spawn)).Sum(GetPmcCount);
        var expectedPmcs = GetExpectedOpeningPmcCount(openingCount, simulatedStart, remainingSeconds);
        var openingPmcSlots = (int)expectedPmcs;
        if (expectedPmcs > openingPmcSlots && _randomUtil.GetDouble(0, 1) < expectedPmcs - openingPmcSlots)
        {
            openingPmcSlots++;
        }

        var remainingSpawns = new List<BossLocationSpawn>();
        foreach (var spawn in mapBase.BossLocationSpawn)
        {
            var time = spawn.Time ?? -1;
            if (BossSpawns.IsTrigger(spawn) || BotNames.IsIgnored(spawn.BossName))
            {
                remainingSpawns.Add(spawn);
                continue;
            }

            if (remainingSeconds <= 0)
            {
                continue;
            }

            var openingPmc = NumberHelper.Approximately(time, PmcSpawns.OpeningSpawnTime) && IsPmc(spawn);
            if ((time > 0 || NumberHelper.Approximately(time, 0) && IsPmc(spawn)) && !openingPmc)
            {
                var shiftedTime = time - simulatedStart;
                if (shiftedTime >= 0 && shiftedTime <= remainingSeconds)
                {
                    remainingSpawns.Add(spawn with
                    {
                        Time = shiftedTime
                    });
                }
                continue;
            }

            if (openingPmc)
            {
                var count = Math.Min(openingPmcSlots, GetPmcCount(spawn));
                if (count > 0)
                {
                    remainingSpawns.Add(spawn with
                    {
                        BossEscortAmount = (count - 1).ToString()
                    });
                    openingPmcSlots -= count;
                }
                continue;
            }

            remainingSpawns.Add(spawn);
        }

        mapBase.BossLocationSpawn = remainingSpawns;
    }

    private static double GetExpectedOpeningPmcCount(int openingCount, double elapsedSeconds, double remainingSeconds)
    {
        var elapsedMinutes = Math.Max(0d, elapsedSeconds - 120d) / 60d;
        var survivors = openingCount * Math.Pow(0.5d, elapsedMinutes / 20d);

        var clockLimit = Math.Max(openingCount - elapsedMinutes, remainingSeconds / 300d);
        return Math.Min(survivors, clockLimit);
    }

    private static bool IsPmc(BossLocationSpawn spawn)
    {
        return string.Equals(spawn.BossName, "pmcUSEC", StringComparison.OrdinalIgnoreCase) || string.Equals(spawn.BossName, "pmcBEAR", StringComparison.OrdinalIgnoreCase);
    }

    private static int GetPmcCount(BossLocationSpawn spawn)
    {
        return int.TryParse(spawn.BossEscortAmount, out var escorts) ? 1 + escorts : 1;
    }
}
