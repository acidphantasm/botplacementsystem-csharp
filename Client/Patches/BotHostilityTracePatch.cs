using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
using UnityEngine;

namespace BotPlacementSystemClient.Patches;

internal class BotHostilityTracePatch : ModulePatch
{
    private sealed record BotIdentity(string ProfileId, WildSpawnType Role, IntPtr Owner, IntPtr Player);

    private static readonly Dictionary<string, BotIdentity> Bots = [];
    private static readonly Dictionary<(IntPtr Group, string Player), int> Failures = [];
    private static readonly Dictionary<IntPtr, float> LastRefresh = [];

    internal static void Track(BotOwner owner, Player player)
    {
        Bots[player.name] = new BotIdentity(player.ProfileId, player.Profile.Info.Settings.Role, owner.Pointer, player.Pointer);
    }

    internal static void Reset()
    {
        LastRefresh.Clear();
        foreach (var (key, count) in Failures)
        {
            if (count > 1)
            {
                Plugin.LogSource.LogInfo($"Bot hostility failure summary | Group=0x{key.Group:X} | Key={key.Player} | Repeats={count - 1}");
            }
        }

        Failures.Clear();
        Bots.Clear();
    }

    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(BotGroupHostility), nameof(BotGroupHostility.UpdateHostilityStatusForAllPlayers));
    }

    [PatchPrefix]
    private static bool AllowGroupRefresh(BotGroupHostility __instance)
    {
        var interval = AbpsConfig.HostilityRefreshInterval.Value;
        if (interval <= 0f || LocalRaidStartedPatch.UseVanillaSpawns)
        {
            return true;
        }

        var group = __instance.Pointer;
        var now = Time.time;
        if (LastRefresh.TryGetValue(group, out var previous) && now >= previous && now - previous < interval)
        {
            return false;
        }

        LastRefresh[group] = now;
        return true;
    }

    [PatchFinalizer]
    private static void PatchFinalizer(BotGroupHostility __instance, Exception __exception)
    {
        if (__exception == null || !AbpsConfig.DebugLogging.Value)
        {
            return;
        }

        // IL2CPP includes the native missing key in the managed exception message.
        const string keyPrefix = "The given key '";
        var message = __exception.Message;
        var start = message.IndexOf(keyPrefix, StringComparison.Ordinal);
        if (start < 0)
        {
            return;
        }

        start += keyPrefix.Length;
        var end = message.IndexOf("' was not present in the dictionary", start, StringComparison.Ordinal);
        if (end < 0)
        {
            return;
        }

        var playerKey = message.Substring(start, end - start);
        var key = (__instance.Pointer, playerKey);
        if (Failures.TryGetValue(key, out var count))
        {
            Failures[key] = count + 1;
            return;
        }

        Failures.Add(key, 1);
        var typeIndex = playerKey.LastIndexOf(" (", StringComparison.Ordinal);
        var name = typeIndex < 0 ? playerKey : playerKey.Substring(0, typeIndex);
        var identity = Bots.TryGetValue(name, out var bot)
            ? $" | Profile={bot.ProfileId} | Role={bot.Role} | BotOwner=0x{bot.Owner:X} | LocalPlayer=0x{bot.Player:X}"
            : string.Empty;
        Plugin.LogSource.LogWarning($"Bot hostility refresh failed | Frame={Time.frameCount} | Group=0x{__instance.Pointer:X} | GroupLeader={__instance.OwnedGroup?._initialBot?.ProfileId} | Key={playerKey}{identity}");
    }
}
