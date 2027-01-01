using System.Reflection;
using Comfort.Common;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
// ReSharper disable InconsistentNaming

namespace BotPlacementSystemClient.Patches;

internal class SetMaxBotCountPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotsController), nameof(BotsController.SetSettings));
    }

    [PatchPostfix]
    private static void PatchPostfix(BotsController __instance, int maxCount)
    {
        if (LocalRaidStartedPatch.BotsDisabled || LocalRaidStartedPatch.UseVanillaSpawns)
        {
            return;
        }

        var gameWorld = Singleton<GameWorld>.Instance;
        if (gameWorld == null)
        {
            return;
        }

        var location = gameWorld.LocationId;
        if (string.IsNullOrEmpty(location))
        {
            return;
        }

        maxCount = location.ToLowerInvariant() switch
        {
            "bigmap" => Plugin.RaidSettings.CustomsMapLimit,
            "factory4_day" or "factory4_night" => Plugin.RaidSettings.FactoryMapLimit,
            "interchange" => Plugin.RaidSettings.InterchangeMapLimit,
            "laboratory" => Plugin.RaidSettings.LabsMapLimit,
            "lighthouse" => Plugin.RaidSettings.LighthouseMapLimit,
            "rezervbase" => Plugin.RaidSettings.ReserveMapLimit,
            "sandbox" or "sandbox_high" => Plugin.RaidSettings.GroundZeroMapLimit,
            "shoreline" => Plugin.RaidSettings.ShorelineMapLimit,
            "tarkovstreets" => Plugin.RaidSettings.StreetsMapLimit,
            "woods" => Plugin.RaidSettings.WoodsMapLimit,
            "factory_event" => Plugin.RaidSettings.FactoryEventMapLimit,
            "laboratory_dark" => Plugin.RaidSettings.LaboratoryDarkMapLimit,
            "laboratory_event" => Plugin.RaidSettings.LaboratoryEventMapLimit,
            "icebreaker" => Plugin.RaidSettings.IcebreakerMapLimit,
            "end_of_line" => Plugin.RaidSettings.EndOfLineMapLimit,
            "terminal" => Plugin.RaidSettings.TerminalMapLimit,
            "labyrinth" => Plugin.RaidSettings.LabyrinthMapLimit,
            _ => 0
        };

        Plugin.LogSource.LogInfo($"[ABPS] Setting max bots to {maxCount} on {location.ToLowerInvariant()}");
        __instance._maxCount = maxCount;

        if (__instance.BotSpawner == null)
        {
            return;
        }

        __instance.BotSpawner.SetMaxBots(__instance._maxCount);
        __instance.ZonesLeaveController.SetMaxBots(__instance._maxCount);
    }
}