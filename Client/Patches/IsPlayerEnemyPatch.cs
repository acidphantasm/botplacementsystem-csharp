using System.Reflection;
using BotPlacementSystemClient.Spawning;
using EFT;
using HarmonyLib;
using SPT.Reflection.Patching;

namespace BotPlacementSystemClient.Patches;

internal class IsPlayerEnemyPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotsGroup), nameof(BotsGroup.IsPlayerEnemy));
    }

    [PatchPrefix]
    private static bool PatchPrefix(BotsGroup __instance, IPlayer player, ref bool __result)
    {
        if (player.IsAI && player.Profile.Info.Settings.Role is WildSpawnType.pmcBEAR or WildSpawnType.pmcUSEC)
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
            
            if (thisBotId == leaderId || __instance.Contains(player.AIData.BotOwner))
            {
                __result = false;
                return false;
            }

            __result = true;
            return false;
        }

        return true;
    }
}
