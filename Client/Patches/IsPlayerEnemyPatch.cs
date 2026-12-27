using System.Reflection;
using BotPlacementSystemClient.Spawning;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace BotPlacementSystemClient.Patches;

internal class IsPlayerEnemyPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotsGroup), nameof(BotsGroup.IsEnemy));
    }

    [PatchPrefix]
    private static bool PatchPrefix(BotsGroup __instance, IPlayer __0, ref bool __result)
    {
        var player = __0;
        if (__instance.InitialBotType is WildSpawnType.pmcBEAR or WildSpawnType.pmcUSEC ||
            player.IsAI && player.Profile.Info.Settings.Role is WildSpawnType.pmcBEAR or WildSpawnType.pmcUSEC)
        {
            var leaderId = __instance._initialBot.Profile.ProfileId;
            var thisBotId = player.Profile.ProfileId;
            
            // Check our group mappings - as we spawn bots faster than the group manager can assign groups and handle them
            if (PmcGroupSpawner.AllPmcGroups.TryGetValue(leaderId, out var followers))
            {
                if (followers.Contains(thisBotId))
                {
                    __result = false;
                    return false;
                }
            }
            
            if (thisBotId == leaderId || player.IsAI && __instance.Contains(player.AIData.BotOwner))
            {
                __result = false;
                return false;
            }

            __result = !IsProtectedPmcTarget(__instance, player);
            return false;
        }

        return true;
    }

    internal static bool IsProtectedPmcTarget(BotsGroup group, IPlayer player)
    {
        return group.InitialBotType is WildSpawnType.pmcBEAR or WildSpawnType.pmcUSEC && player.IsAI &&
               player.Profile.Info.Settings.Role is not (WildSpawnType.pmcBEAR or WildSpawnType.pmcUSEC) &&
               group._initialBot.Settings.GetAlwaysFriendlyBotTypes().Contains(player.Profile.Info.Settings.Role);
    }
}
