using System.Reflection;
using BotPlacementSystemClient.Utils;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;

namespace BotPlacementSystemClient.Patches;

internal class PlayerOnDeadPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(Player), nameof(Player.OnDead));
    }

    [PatchPrefix]
    private static void PatchPrefix(Player __instance)
    {
        if (__instance == null || Utility.IsPlayerHeadless(__instance)) 
            return;
            
        if (!__instance.IsAI)
        {
                
            lock (Utility.SpawnPointLock)
            {
                Utility.CachedConnectedPlayers.Remove(__instance);
            }
            return;
        }
        if (__instance.Profile.Side is EPlayerSide.Bear or EPlayerSide.Usec)
        {
                
            lock (Utility.SpawnPointLock)
            {
                Utility.CachedPmcs.Remove(__instance);
            }
            return;
        }
        if (__instance.Profile.Info.Settings.Role is WildSpawnType.assault or WildSpawnType.assaultGroup)
        {
                
            lock (Utility.SpawnPointLock)
            {
                Utility.CachedAssaultBots.Remove(__instance);
            }
            return;
        }
            
        if (__instance.Profile.Info.Settings.IsBossOrFollower())
        {
                
            lock (Utility.SpawnPointLock)
            {
                Utility.CachedBosses.Remove(__instance);
            }
            return;
        }
    }
}