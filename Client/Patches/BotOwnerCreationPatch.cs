using System.Reflection;
using BotPlacementSystemClient.Utils;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
// ReSharper disable InconsistentNaming

namespace BotPlacementSystemClient.Patches;

internal class BotOwnerCreationPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotOwner), nameof(BotOwner.Create));
    }

    [PatchPostfix]
    private static void PatchPostfix(Player player, BotOwner __result)
    {
        if (LocalRaidStartedPatch.UseVanillaSpawns)
        {
            return;
        }

        if (Utility.IsPlayerHeadless(player) || !player.IsAI)
        {
            Plugin.DebugLog?.LogInfo($"Player hitting botOwner.Create is a player or headless");
            return;
        }

        if (Utility.SpawnHeadings.TryGetValue(player.Position, out var yaw))
        {
            player.Rotation = new UnityEngine.Vector2(yaw, 0f);
        }

        if (AbpsConfig.DebugLogging.Value && __result != null)
        {
            BotHostilityTracePatch.Track(__result, player);
            if (player.Profile.Info.Settings.Role == WildSpawnType.marksman)
            {
                Plugin.DebugLog?.LogInfo($"Marksman created | Profile={player.ProfileId} | Position={player.Position}");
            }
        }

        if (player.Profile.Side is EPlayerSide.Bear or EPlayerSide.Usec)
        {
            return;
        }
        
        if (player.Profile.Info.Settings.Role is WildSpawnType.assault or WildSpawnType.assaultGroup)
        {
            lock (Utility.SpawnPointLock)
            {
                Utility.CachedAssaultBots.Add(player);
            }
            return;
        }
        
        if (player.Profile.Info.Settings.IsBossOrFollower())
        {
            lock (Utility.SpawnPointLock)
            {
                Utility.CachedBosses.Add(player);
            }
            return;
        }
    }
}