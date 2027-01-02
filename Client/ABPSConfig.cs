using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP.Configuration;
using BotPlacementSystemClient.Utils;
using Comfort.Common;
using EFT;
using UnityEngine;

namespace BotPlacementSystemClient;

internal static class AbpsConfig
{
    private static int _loadOrder = 200;

    private const string DebugSettings = "1. Debug Settings";
    private const string SpawnPointEdit = "2. Spawn Point Editor";
    private const string SpawnPointShow = "3. Spawn Point Display GUI";
    internal static ConfigEntry<float> HostilityRefreshInterval { get; private set; }
    internal static ConfigEntry<bool> DebugLogging { get; private set; }
    internal static ConfigEntry<bool> AllowDebugRaidBots { get; private set; }
    internal static ConfigEntry<bool> ShowSpawnPoints { get; private set; }
    internal static ConfigEntry<KeyboardShortcut> DeletePoint { get; private set; }
    internal static ConfigEntry<KeyboardShortcut> TestEligiblePoints { get; private set; }
    internal static ConfigEntry<GroundTestFilter> GroundTestRoles { get; private set; }
    internal static ConfigEntry<KeyboardShortcut> TestPoint { get; private set; }
    internal static ConfigEntry<KeyboardShortcut> ReturnFromPoint { get; private set; }
    internal static ConfigEntry<KeyboardShortcut> PreviousClusterPage { get; private set; }
    internal static ConfigEntry<KeyboardShortcut> NextClusterPage { get; private set; }
    internal static ConfigEntry<KeyboardShortcut> ToggleEditor { get; private set; }
    internal static ConfigEntry<KeyboardShortcut> SavePoint { get; private set; }
    internal static ConfigEntry<KeyboardShortcut> PlacePlayer { get; private set; }
    internal static ConfigEntry<KeyboardShortcut> PlaceScav { get; private set; }
    internal static ConfigEntry<KeyboardShortcut> MoreNearbyRows { get; private set; }
    internal static ConfigEntry<KeyboardShortcut> FewerNearbyRows { get; private set; }
    internal static ConfigEntry<KeyboardShortcut> IncreaseRadius { get; private set; }
    internal static ConfigEntry<KeyboardShortcut> DecreaseRadius { get; private set; }
    internal static ConfigEntry<KeyboardShortcut> EditNearbyCluster { get; private set; }
    internal static ConfigEntry<KeyboardShortcut> SelectPoint { get; private set; }
    internal static ConfigEntry<KeyboardShortcut> MovePoint { get; private set; }
    internal static ConfigEntry<KeyboardShortcut> CancelPoint { get; private set; }
    internal static ConfigEntry<KeyboardShortcut> RetryPoint { get; private set; }
    internal static ConfigEntry<KeyboardShortcut> DiscardPoint { get; private set; }

    private static ConfigEntry<KeyboardShortcut> BindShortcut(ConfigFile config, string name, KeyCode key, string description)
    {
        return config.Bind(SpawnPointEdit, name, new KeyboardShortcut(key), new ConfigDescription(description,
            null, new ConfigurationManagerAttributes { IsAdvanced = true, Order = _loadOrder-- }));
    }

    public static void InitAdvancedSettings(ConfigFile config)
    {
        HostilityRefreshInterval = config.Bind(DebugSettings, "Group Hostility Refresh Interval", 0.1f,
            new ConfigDescription("Minimum seconds between full hostility refreshes for each bot group in ABPS-managed raids. Set to 0 for EFT's original cadence.",
                new AcceptableValueRange<float>(0f, 1f), new ConfigurationManagerAttributes { IsAdvanced = true, Order = _loadOrder-- }));

        config.Bind(
            DebugSettings,
            "Dump Boss Zones",
            false,
            new ConfigDescription("Export spawn points, scav and marksman zones, zone markers and discovered trigger IDs to the BossZones folder beside the ABPS plugin DLL. Dump again after interacting to include events observed so far.",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = true, Order = _loadOrder--, CustomDrawer = DrawDumpBossZones }));

        AllowDebugRaidBots = config.Bind(
            DebugSettings,
            "Allow Bots in Debug Raids",
            false,
            new ConfigDescription("Use normal bot spawning when launching a debug map. Applies to the next debug raid.",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = true, Order = _loadOrder-- }));

        config.Bind(
            DebugSettings,
            "Load Debug Map",
            "bigmap",
            new ConfigDescription("Start a local PMC raid from the main menu using a location from the SPT server. Skips the map selection and entry requirements.",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = true, Order = _loadOrder--, CustomDrawer = DebugMapLauncher.Draw }));

        DebugLogging = config.Bind(
            DebugSettings,
            "Enable Debug Logging",
            false,
            new ConfigDescription("Log ABPS client diagnostics. Exceptions, map caps, human raid starts, and connection wait status are always logged.",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = true, Order = _loadOrder-- }));

        DeletePoint = BindShortcut(config, "Delete Selected Spawn Point", KeyCode.Delete, "Press twice to remove the selected point from future raids on this map.");
        TestEligiblePoints = BindShortcut(config, "Test Eligible Spawn Points", KeyCode.KeypadDivide, "Start or cancel a grounding test of all matching points in the editor.");
        GroundTestRoles = config.Bind(SpawnPointEdit, "Ground Test Roles", GroundTestFilter.All, new ConfigDescription("Choose which spawn points to visit. Each result lists every eligible role.", null, new ConfigurationManagerAttributes { IsAdvanced = true, Order = _loadOrder-- }));
        TestPoint = BindShortcut(config, "Test Spawn Point", KeyCode.Keypad8, "Teleport to the staged or selected point and check the ground under your player.");
        ReturnFromPoint = BindShortcut(config, "Return From Spawn Point", KeyCode.Keypad9, "Return to your position before the first test.");
        PreviousClusterPage = BindShortcut(config, "Previous Cluster Page", KeyCode.PageUp, "Show the previous page of clustered points.");
        NextClusterPage = BindShortcut(config, "Next Cluster Page", KeyCode.PageDown, "Show the next page of clustered points.");
        ToggleEditor = BindShortcut(config, "Toggle Point Editor", KeyCode.Keypad0, "Toggle the in-raid spawn point editor and its markers.");
        SavePoint = BindShortcut(config, "Finalize Spawn Point", KeyCode.KeypadEnter, "Finalize the position and edit its cluster. Press again to submit.");
        PlacePlayer = BindShortcut(config, "Place Player Point", KeyCode.Keypad1, "Stage a player point at your feet.");
        PlaceScav = BindShortcut(config, "Place Scav Point", KeyCode.Keypad2, "Stage a scav point at your feet.");
        MoreNearbyRows = BindShortcut(config, "Show More Nearby Rows", KeyCode.RightBracket, "Show one more point in the nearby list.");
        FewerNearbyRows = BindShortcut(config, "Show Fewer Nearby Rows", KeyCode.LeftBracket, "Show one fewer point in the nearby list.");
        IncreaseRadius = BindShortcut(config, "Increase Nearby Radius", KeyCode.KeypadPlus, "Increase the nearby selection radius by 2 metres.");
        DecreaseRadius = BindShortcut(config, "Decrease Nearby Radius", KeyCode.KeypadMinus, "Decrease the nearby selection radius by 2 metres.");
        EditNearbyCluster = BindShortcut(config, "Edit Nearby PMC Cluster", KeyCode.KeypadMultiply, "Select all PMC player points in range and edit their cluster together.");
        SelectPoint = BindShortcut(config, "Select Nearby Point", KeyCode.Keypad3, $"Select the nearest point inside the editor radius. Press again to cycle.");
        MovePoint = BindShortcut(config, "Move Selected Point", KeyCode.Keypad4, "Move the selected point to your feet.");
        CancelPoint = BindShortcut(config, "Cancel Selection", KeyCode.Keypad5, "Clear the selected point.");
        RetryPoint = BindShortcut(config, "Retry Point Save", KeyCode.Keypad6, "Retry the pending save using the same point ID.");
        DiscardPoint = BindShortcut(config, "Discard Pending Point", KeyCode.Keypad7, "Discard a point whose save failed.");

        config.Bind(
            SpawnPointEdit,
            "Create Spawn Point",
            false,
            new ConfigDescription("Stage a point on the NavMesh at your feet. Finalize to edit its cluster, then submit for future raids. Find nearby points to move an existing one. Green marks player points, red marks scav points and cyan marks moved points.",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = true, Order = _loadOrder--, CustomDrawer = SpawnPointAuthor.Draw }));

        ShowSpawnPoints = config.Bind(
            SpawnPointShow,
            "Show Spawn Points",
            false,
            new ConfigDescription("Show spawn point markers and labels in the current raid.",
                null,
                new ConfigurationManagerAttributes { IsAdvanced = true, Order = _loadOrder-- }));
        ShowSpawnPoints.SettingChanged += (sender, args) =>
        {
            var world = Singleton<GameWorld>.Instance;
            var overlay = world != null ? world.GetComponent<SpawnPointGetter>() : null;
            if (overlay != null)
            {
                overlay.enabled = ShowSpawnPoints.Value;
            }
        };

    }

    private static void DrawDumpBossZones(ConfigEntryBase entry)
    {
        var world = Singleton<GameWorld>.Instance;
        var overlay = world != null ? world.GetComponent<SpawnPointGetter>() : null;
        if (overlay == null)
        {
            GUILayout.Label("Available in raid");
        }
        else if (GUILayout.Button("Dump boss zones"))
        {
            overlay.DumpBossZones();
        }
    }
}
