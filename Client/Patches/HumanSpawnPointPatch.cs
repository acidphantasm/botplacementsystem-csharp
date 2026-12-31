using System.Reflection;
using BotPlacementSystemClient.Spawning;
using EFT;
using EFT.Game.Spawning;
using HarmonyLib;
using Il2CppSystem.Collections.Generic;
using SPTushonka.Reflection.Patching;
// ReSharper disable InconsistentNaming

namespace BotPlacementSystemClient.Patches;

internal class HumanSpawnPointPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        var matches = AccessTools.GetDeclaredMethods(typeof(SpawnSystem)).FindAll(method => method.Name.EndsWith("SelectSpawnPoint") && method.GetParameters().Length == 7);
        if (matches.Count != 1)
        {
            throw new AmbiguousMatchException("Expected exactly one seven-parameter SelectSpawnPoint method.");
        }

        return matches[0];
    }

    [PatchPrefix]
    private static void PatchPrefix(SpawnSystem __instance, ESpawnCategory category, EPlayerSide side, ref ISpawnPointsCollection __state)
    {
        if (category != ESpawnCategory.Player || side is not (EPlayerSide.Usec or EPlayerSide.Bear) || BossSpawnScenarioInitPatch.ExcludedHumanSpawns.Count == 0)
        {
            return;
        }

        var original = __instance._spawnPoints.Cast<SpawnPointsCollection>();
        var points = new Dictionary<ISpawnPoint, SpawnPointMarker>();
        foreach (var pair in original._dictionary)
        {
            if (!BossSpawnScenarioInitPatch.ExcludedHumanSpawns.Contains(pair.Key.Id))
            {
                points.Add(pair.Key, pair.Value);
            }
        }

        var filtered = new SpawnPointsCollection(points, original._logger);
        __state = __instance._spawnPoints;
        __instance._spawnPoints = filtered;
    }

    [PatchFinalizer]
    private static void PatchFinalizer(SpawnSystem __instance, ISpawnPointsCollection __state)
    {
        if (__state != null)
        {
            __instance._spawnPoints = __state;
        }
    }
}

internal class HumanSpawnRegistrationPatch : ModulePatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.DeclaredMethod(typeof(GameWorld), nameof(GameWorld.RegisterPlayer), [typeof(IPlayer)]);
    }

    [PatchPostfix]
    private static void PatchPostfix(IPlayer __0)
    {
        if (!LocalRaidStartedPatch.IsTutorial && __0 is { IsYourPlayer: true } && __0.Profile?.Info != null && !Utils.Utility.IsPlayerHeadless(__0))
        {
            var pointId = __0.TryCast<Player>()?.SpawnPoint?.Id;
            HumanRaidRegistration.RegisterLocal(__0.Profile.Id, __0.Position, pointId);
            if (AbpsConfig.DebugLogging.Value)
            {
                var source = pointId == null ? "registration (pending lookup)" : "assigned spawn point";
                StartingPmcPositions.LogHumanStart(__0.Profile.Id, __0.Profile.Nickname, BossSpawnScenarioInitPatch.GetSpawnPointCluster(pointId), source, pointId);
            }
        }
    }
}
