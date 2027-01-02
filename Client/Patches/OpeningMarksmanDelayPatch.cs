using System;
using System.Collections.Generic;
using System.Reflection;
using EFT;
using HarmonyLib;
using SPTushonka.Reflection.Patching;
// ReSharper disable InconsistentNaming

namespace BotPlacementSystemClient.Patches;

internal class OpeningMarksmanDelayPatch : ModulePatch
{
    private static readonly HashSet<IntPtr> OpeningRequests = [];
    private static readonly HashSet<IntPtr> LoggedDelays = [];

    internal static void Track(BotCreationData data) => OpeningRequests.Add(data.Pointer);

    internal static void Reset()
    {
        OpeningRequests.Clear();
        LoggedDelays.Clear();
    }

    protected override MethodBase GetTargetMethod() =>
        AccessTools.Method(typeof(BotSpawner), nameof(BotSpawner.TryToSpawnInZoneInner));

    [PatchPrefix]
    private static void PatchPrefix(BotCreationData data, ref bool withCheckMinMax, out bool __state)
    {
        __state = OpeningRequests.Count > 0 && OpeningRequests.Contains(data.Pointer);
        if (__state)
        {
            withCheckMinMax = false;
        }
    }

    [PatchPostfix]
    private static void PatchPostfix(bool __state, BotZone botZone, BotCreationData data, int count, SimpleBotSpawnDelayModel __result)
    {
        if (!__state)
        {
            return;
        }

        if (__result != null)
        {
            if (LoggedDelays.Add(data.Pointer))
            {
                Plugin.DebugLog?.LogInfo($"Opening marksman delayed | Zone={botZone.NameZone} | Requested={count} | Queued={__result.Count}");
            }
            
            return;
        }

        OpeningRequests.Remove(data.Pointer);
        var wasDelayed = LoggedDelays.Remove(data.Pointer);
        Plugin.DebugLog?.LogInfo($"Opening marksman left placement | Zone={botZone.NameZone} | Requested={count} | Previously delayed={wasDelayed} | Spawn stopped={data.SpawnStopped}");
    }
}
