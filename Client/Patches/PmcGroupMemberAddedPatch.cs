using System.Reflection;
using BotPlacementSystemClient.Spawning;
using EFT;
using HarmonyLib;
using SPT.Reflection.Patching;

namespace BotPlacementSystemClient.Patches;

internal class PmcGroupMemberAddedPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotsGroup), nameof(BotsGroup.AddMember), [typeof(BotOwner)]);
    }

    [PatchPostfix]
    private static void PatchPostfix(BotsGroup __instance, BotOwner member)
    {
        if (member.BotState != EBotState.Active || member.BotsGroup != __instance || !PmcGroupSpawner.AllPmcGroups.ContainsKey(__instance._initialBot.ProfileId))
            return;

        RemoveSquadmateFromEnemies(__instance, member);
        foreach (var zone in member.BotsController.Groups().Values)
        {
            foreach (var group in zone.GetGroups(true))
            {
                if (group == __instance || !PmcGroupSpawner.AllPmcGroups.ContainsKey(group._initialBot.ProfileId))
                {
                    continue;
                }

                for (var i = 0; i < group.MembersCount; i++)
                {
                    var other = group.Member(i);
                    if (other == null || other.BotState != EBotState.Active || other.BotsGroup != group || !other.HealthController.IsAlive)
                    {
                        continue;
                    }

                    EnsureEnemy(__instance, other);
                }
                EnsureEnemy(group, member);
            }
        }
    }

    private static void RemoveSquadmateFromEnemies(BotsGroup group, BotOwner member)
    {
        if (group.Enemies.ContainsKey(member))
        {
            group.RemoveEnemy(member);
        }
        if (group.Enemies.ContainsKey(member.GetPlayer))
        {
            group.RemoveEnemy(member.GetPlayer);
        }
    }

    private static void EnsureEnemy(BotsGroup group, BotOwner enemy)
    {
        if (group.Contains(enemy) || PmcGroupSpawner.AllPmcGroups[group._initialBot.ProfileId].Contains(enemy.ProfileId))
        {
            return;
        }
        if (group.Enemies.ContainsKey(enemy) || group.Enemies.ContainsKey(enemy.GetPlayer))
        {
            return;
        }

        group.AddEnemy(enemy, EBotEnemyCause.initial);
        if (Plugin.DebugLogging)
        {
            Plugin.LogSource.LogInfo($"PMC hostility check | Leader={group._initialBot.ProfileId} | Enemy={enemy.ProfileId} | Added={group.Enemies.ContainsKey(enemy) || group.Enemies.ContainsKey(enemy.GetPlayer)}");
        }
    }
}
