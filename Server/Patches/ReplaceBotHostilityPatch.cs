using System.Reflection;
using HarmonyLib;
using SPTarkov.Reflection.Patching;

namespace BotPlacementSystemServer.Patches;

using SPTarkov.Server.Core.Services.Server.SeasonalEvents;
using SPTarkov.Server.Core.Models.Eft.Common;
using SPTarkov.DI.Annotations;

[Injectable]
public class ReplaceBotHostilityPatch : AbstractPatch
{
    protected override MethodBase GetTargetMethod()
    {
        return AccessTools.Method(typeof(SeasonalEventEffects), "ReplaceBotHostility");
    }

    [PatchPrefix]
    public static void Prefix(ref Dictionary<string, List<AdditionalHostilitySettings>> hostilitySettings)
    {
        var original = hostilitySettings;
        hostilitySettings = hostilitySettings.ToDictionary(
            entry => entry.Key,
            entry => entry.Value.Where(settings => settings.BotRole is not ("pmcUSEC" or "pmcBEAR")).ToList(),
            hostilitySettings.Comparer);

        foreach (var location in new[] { "sandbox_start", "icebreaker", "terminal" })
        {
            if (original.TryGetValue(location, out var settings) || original.TryGetValue("default", out settings))
            {
                hostilitySettings[location] = settings;
            }
        }
    }
}