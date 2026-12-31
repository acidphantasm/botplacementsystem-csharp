using System;
using System.Runtime.CompilerServices;
using UnityEngine;

[assembly: InternalsVisibleTo("acidphantasm-botplacementsystem.net")]

namespace BotPlacementSystemClient.Spawning;

internal static class HumanRaidRegistration
{
    internal sealed record Start(Vector3 Position, string PointId);

    internal static event Action<string, Start> LocalRegistered;
    internal static bool WaitingForOpeningRoster { get; set; }
    internal static Func<string, Start> RemoteStart { get; set; }

    internal static void RegisterLocal(string profileId, Vector3 position, string pointId)
    {
        StartingPmcPositions.RecordHumanStart(profileId, position);
        LocalRegistered?.Invoke(profileId, new Start(position, pointId));
    }
}
