using System;
using System.Threading.Tasks;
using BepInEx.Configuration;
using Comfort.Common;
using EFT;
using EFT.UI;
using JsonType;
using SPTushonka.Reflection.Il2Cpp;
using UnityEngine;

namespace BotPlacementSystemClient.Utils;

internal static class DebugMapLauncher
{
    internal const int RaidMinutes = 180;
    internal static bool BotsAllowed { get; private set; }
    private static bool _showMaps;
    private static bool _loading;
    private static LocationSettings _locationSettings;
    private static LocationSettings.Location[] _maps = [];
    private static string _message;
    internal static LocationSettings.Location RequestedLocation
    {
        get; private set;
    }

    internal static void Draw(ConfigEntryBase entry)
    {
        if (_loading)
        {
            GUILayout.Label("Loading debug raid...");
            return;
        }

        if (Singleton<GameWorld>.Instance != null || !TarkovApplication.Exist(out var application) || application._menuOperation == null || application.Session?.LocationSettings?.locations == null)
        {
            GUILayout.Label("Available from the main menu");
            return;
        }

        var settings = application.Session.LocationSettings;
        if (_locationSettings?.Pointer != settings.Pointer)
        {
            _locationSettings = settings;
            System.Collections.Generic.List<LocationSettings.Location> maps = [];
            foreach (var location in settings.locations.Values)
            {
                if (location != null && !string.IsNullOrWhiteSpace(location.Id))
                {
                    maps.Add(location);
                }
            }
            maps.Sort((first, second) => StringComparer.OrdinalIgnoreCase.Compare(first.Id, second.Id));
            _maps = maps.ToArray();
        }

        GUILayout.BeginVertical();
        DrawMapSelection(application, (ConfigEntry<string>)entry);
        GUILayout.EndVertical();
    }

    private static void DrawMapSelection(TarkovApplication application, ConfigEntry<string> selection)
    {
        if (GUILayout.Button($"Map: {selection.Value}"))
        {
            _showMaps = !_showMaps;
        }

        if (_showMaps)
        {
            foreach (var location in _maps)
            {
                if (GUILayout.Button(location.Id))
                {
                    selection.Value = location.Id;
                    _message = null;
                    _showMaps = false;
                }
            }
        }

        var selected = Array.Find(_maps, location => location.Id == selection.Value);
        if (selected == null || selected.Scene == null || string.IsNullOrWhiteSpace(selected.Scene.path))
        {
            GUILayout.Label(selected == null ? "Select a server location" : "This location has no raid scene");
        }
        else if (GUILayout.Button(AbpsConfig.AllowDebugRaidBots.Value ? "Load 3-hour local PMC raid with normal spawns" : "Load 3-hour local PMC raid without bots"))
        {
            var menu = UnityEngine.Object.FindObjectOfType<MenuScreen>();
            if (menu == null || !menu.isActiveAndEnabled || application.CurrentRaidSettings == null)
            {
                _message = "Return to the main menu to load a raid.";
            }
            else
            {
                LoadMap(application, selected).HandleExceptions();
            }
        }

        if (!string.IsNullOrEmpty(_message))
        {
            GUILayout.Label(_message);
        }
    }

    private static async Task LoadMap(TarkovApplication application, LocationSettings.Location location)
    {
        var map = location.Id;
        var originalMinutes = location.EscapeTimeLimit;
        RequestedLocation = location;
        BotsAllowed = AbpsConfig.AllowDebugRaidBots.Value;
        _loading = true;
        _showMaps = false;
        _message = null;

        try
        {
            location.EscapeTimeLimit = RaidMinutes;
            application.CurrentRaidSettings.Side = ESideType.Pmc;
            application.CurrentRaidSettings.isInTransition = false;
            application.CurrentRaidSettings.IsPveOffline = true;
            Utility.SetHalloweenInfection(map);
            application.Matchmaker.ResetMatchingTimeUI();
            
            Plugin.DebugLog?.LogInfo($"Starting local debug raid on {map} for {RaidMinutes} minutes | Allow bots={BotsAllowed}");
            await application.InternalStartGame(map, isLocalGame: true, isBotEnabled: BotsAllowed).AsManaged();
        }
        catch (Exception ex)
        {
            _message = $"Could not load {map}. See the BepInEx log.";
            Plugin.LogSource.LogError($"Unable to start local debug raid on {map}: {ex}");
        }
        finally
        {
            location.EscapeTimeLimit = originalMinutes;
            RequestedLocation = null;
            BotsAllowed = false;
            _loading = false;
        }
    }
}
