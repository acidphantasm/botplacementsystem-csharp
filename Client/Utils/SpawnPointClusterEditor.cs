using System;
using System.Collections.Generic;
using System.Text.Json;
using BotPlacementSystemClient.Patches;
using BotPlacementSystemServer.Models;
using EFT;
using EFT.Game.Spawning;
using UnityEngine;

namespace BotPlacementSystemClient.Utils;

internal static partial class SpawnPointAuthor
{
    private sealed record Coordinates(float x, float y, float z);
    private sealed record Draft(string Map, Guid Id, string Kind, string Zone, int CorePointId, Coordinates Position, float Rotation);

    private static Draft _draft;
    private static readonly Dictionary<Guid, string> LocalClusters = [];
    private static readonly Dictionary<string, string[]> ConflictEdits = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<Guid, bool> LocalStartingPoints = [];
    private static GameWorld _nameWorld;
    private static bool _namesReady;

    private static async System.Threading.Tasks.Task LoadNames(GameWorld world)
    {
        if (_nameWorld == world)
        {
            return;
        }
        _nameWorld = world;
        try
        {
            var request = JsonSerializer.Serialize(new { Map = Utility.CurrentLocation });
            var json = await SPTushonka.Common.Http.RequestHandler.PostJsonAsync("/botplacementsystem/spawnClusterNames", request);
            if (world != _world || world == null)
            {
                return;
            }
            
            var names = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
            foreach (var (key, name) in names)
            {
                var options = BossSpawnScenarioInitPatch.ClusterOptions.GetValueOrDefault(key) ?? DefaultOptions;
                LocalOptions[key] = options with { Name = name };
            }
            
            _namesReady = true;
            _status = "";
            RefreshClusterList();
        }
        catch (Exception ex)
        {
            if (_nameWorld == world)
            {
                _nameWorld = null;
                _status = "Could not load cluster names. Reopen the editor to retry.";
                Plugin.LogSource.LogError(ex);
            }
        }
    }

    private static bool _isStartingPoint;
    private static readonly Dictionary<string, SpawnClusterOptions> LocalOptions = new(StringComparer.OrdinalIgnoreCase);
    private static readonly SpawnClusterOptions DefaultOptions = new();
    private static string _clusterName;
    private static string _facing;
    private static int _facingMode;
    private static float _cameraHeading;
    private static float _mapNorth;
    private static Vector3 _authorPosition;
    private static readonly string[] FacingModes = ["Keep heading", "Camera forward", "Camera reverse", "Face each other", "North", "East", "South", "West", "Degrees", "Fan out from player", "Aim at player"];

    private static float? FacingFor(Vector3 position, Vector3 centre, Vector3 other)
    {
        if (_facingMode == 0)
        {
            return null;
        }
        
        if (_facingMode == 8)
        {
            return float.TryParse(_facing, out var degrees) && float.IsFinite(degrees) ? Mathf.Repeat(degrees, 360f) : null;
        }
        
        if (_facingMode is 1 or 2)
        {
            return _facingMode == 1 ? _cameraHeading : Mathf.Repeat(_cameraHeading + 180f, 360f);
        }
        
        if (_facingMode is >= 4 and <= 7)
        {
            return Mathf.Repeat(_mapNorth + (_facingMode - 4) * 90f, 360f);
        }

        var direction = position - _authorPosition;
        if (_facingMode == 9)
        {
            var local = Quaternion.Euler(0f, -_cameraHeading, 0f) * direction;
            var spread = Mathf.Atan2(local.x, Mathf.Max(1f, Mathf.Abs(local.z))) * Mathf.Rad2Deg;
            return Mathf.Repeat(_cameraHeading + Mathf.Clamp(spread, -45f, 45f), 360f);
        }
        
        if (_facingMode == 10)
        {
            direction = -direction;
        }
        else if (_facingMode == 3)
        {
            direction = centre - position;
            if (direction.x * direction.x + direction.z * direction.z < 0.0001f)
            {
                direction = other - position;
            }
        }
        
        if (direction.x * direction.x + direction.z * direction.z < 0.0001f)
        {
            return _cameraHeading;
        }
        
        return Mathf.Repeat(Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg, 360f);
    }
    private static string _waveDistance;
    private static bool _allowWaves;
    private static Vector2 _editorScroll;

    internal static SpawnClusterOptions OptionsFor(string cluster, Guid point)
    {
        var key = SpawnClusterOptions.Key(cluster, point.ToString());
        if (LocalOptions.TryGetValue(key, out var options) || BossSpawnScenarioInitPatch.ClusterOptions.TryGetValue(key, out options))
        {
            return options;
        }
        
        return DefaultOptions;
    }
    private static bool _allowHumanSpawns;
    private static bool _allowBotSpawns;
    private static readonly Dictionary<Guid, bool> LocalBotSpawns = [];
    private static readonly Dictionary<Guid, bool> LocalHumanSpawns = [];
    private const ESpawnCategoryMask EditableCategories = ESpawnCategoryMask.Player | ESpawnCategoryMask.Bot | ESpawnCategoryMask.Boss;
    private static ESpawnCategoryMask _categories;

    internal static bool IsStartingPoint(string id)
    {
        return Guid.TryParse(id, out var guid) && (LocalStartingPoints.TryGetValue(guid, out var saved)
        ? saved 
        : BossSpawnScenarioInitPatch.StartingPoints.TryGetValue(id, out var flagged) && flagged);
    }

    private static string _lastCluster = "";
    private static readonly Dictionary<string, string[]> ApprovalEdits = new(StringComparer.OrdinalIgnoreCase);
    private static string _approvals = "";
    private static string _conflicts = "";
    private static string _focus;
    private static int _openedFrame;
    private static bool _waitForEnterRelease;
    private static int _closedFrame = -1;
    private static CursorLockMode _cursorLock;
    private static bool _cursorVisible;

    internal static bool EditingCluster
    {
        get; private set;
    }
    internal static bool BlockRaidInput
    {
        get => EditingCluster || _closedFrame >= 0 && Time.frameCount == _closedFrame;
    }

    internal static string ClusterFor(Guid id)
    {
        return LocalClusters.GetValueOrDefault(id) ?? BossSpawnScenarioInitPatch.GetSpawnPointCluster(id.ToString()) ?? "";
    }

    internal static string[] Links(string cluster, bool approvals = false)
    {
        if (cluster.Length == 0)
        {
            return [];
        }
        
        var edits = approvals ? ApprovalEdits : ConflictEdits;
        if (edits.TryGetValue(cluster, out var edited))
        {
            return edited;
        }
        
        var graph = approvals ? BossSpawnScenarioInitPatch.ClusterApprovals : BossSpawnScenarioInitPatch.ClusterConflicts;
        HashSet<string> links = new(StringComparer.OrdinalIgnoreCase);
        if (graph.TryGetValue(cluster, out var direct))
        {
            links.UnionWith(direct);
        }

        foreach (var pair in graph)
        {
            if (HasLink(pair.Value, cluster))
            {
                links.Add(pair.Key);
            }
        }
        return new List<string>(links).ToArray();
    }

    internal static string[] ClusterRows { get; private set; } = [];
    internal static int ClusterCount
    {
        get; private set;
    }

    private static void RefreshClusterList()
    {
        var assignments = new Dictionary<string, string>(BossSpawnScenarioInitPatch.SpawnPointClusters, StringComparer.OrdinalIgnoreCase);
        foreach (var pair in LocalClusters)
        {
            assignments[pair.Key.ToString()] = pair.Value;
        }

        var groups = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var (id, cluster) in assignments)
        {
            if (string.IsNullOrWhiteSpace(cluster))
            {
                continue;
            }

            if (!groups.TryGetValue(cluster, out var members))
            {
                groups[cluster] = members = [];
            }

            members.Add(id);
        }
        List<string> names = new(groups.Keys);
        names.Sort((first, second) =>
        {
            var firstNumber = long.TryParse(first, out var a) ? a : long.MinValue;
            var secondNumber = long.TryParse(second, out var b) ? b : long.MinValue;
            var order = secondNumber.CompareTo(firstNumber);
            return order != 0 ? order : StringComparer.OrdinalIgnoreCase.Compare(first, second);
        });
        
        List<string> rows = [];
        foreach (var name in names)
        {
            var links = string.Join(", ", Links(name));
            groups[name].Sort(StringComparer.OrdinalIgnoreCase);
            foreach (var id in groups[name])
            {
                var label = OptionsFor(name, Guid.Empty).Name;
                var title = label.Length == 0 ? name : $"{name} ({label})";
                rows.Add($"{title} - {id[..6]} - [{links}]");
            }
        }
        
        ClusterCount = names.Count;
        ClusterRows = rows.ToArray();
    }

    private static IEnumerable<Guid> ClusterMembers(string cluster)
    {
        if (cluster.Length == 0)
        {
            yield break;
        }
        foreach (var pair in BossSpawnScenarioInitPatch.SpawnPointClusters)
        {
            if (Guid.TryParse(pair.Key, out var id) && !LocalClusters.ContainsKey(id) && string.Equals(pair.Value, cluster, StringComparison.OrdinalIgnoreCase))
            {
                yield return id;
            }
        }

        foreach (var pair in LocalClusters)
        {
            if (string.Equals(pair.Value, cluster, StringComparison.OrdinalIgnoreCase))
            {
                yield return pair.Key;
            }
        }
    }

    internal static bool AllowsBotSpawns(Guid id)
    {
        return LocalBotSpawns.TryGetValue(id, out var allowed) ? allowed : !BossSpawnScenarioInitPatch.ExcludedBotSpawns.Contains(id.ToString());
    }

    internal static bool AllowsHumanSpawns(Guid id)
    {
        return LocalHumanSpawns.TryGetValue(id, out var allowed) ? allowed : !BossSpawnScenarioInitPatch.ExcludedHumanSpawns.Contains(id.ToString());
    }

    private static void ReadClusterSettings(string cluster)
    {
        List<Guid> members = new(ClusterMembers(cluster));

        var options = OptionsFor(cluster, _pendingId);
        _clusterName = options.Name;
        _allowWaves = options.AllowWaves;
        _waveDistance = options.MinimumPlayerDistance.ToString();
        _allowBotSpawns = !members.Exists(id => !AllowsBotSpawns(id));
        _allowHumanSpawns = members.Exists(AllowsHumanSpawns);
        _isStartingPoint = _destination.PlayerEligible && members.Exists(id => IsStartingPoint(id.ToString()));
        _conflicts = string.Join(", ", Links(cluster));
        _approvals = string.Join(", ", Links(cluster, true));

        if (_destination.ScavCategories is { } categories)
        {
            var source = Points.GetValueOrDefault(members.Find(id => id != _pendingId && Points.GetValueOrDefault(id)?.ScavCategories != null));
            _categories = source?.ScavCategories is { } shared ? (categories & ~EditableCategories) | (shared & EditableCategories) : categories;
        }
    }

    private static void RememberAssignment()
    {
        if (_destination.PlayerEligible)
        {
            LocalOptions[SpawnClusterOptions.Key(_cluster, _pendingId.ToString())] = new SpawnClusterOptions(_allowWaves, int.Parse(_waveDistance), _clusterName.Trim());
        }
        LocalClusters[_pendingId] = _cluster;
        LocalStartingPoints[_pendingId] = _isStartingPoint;
        if (_destination.PlayerEligible)
        {
            LocalBotSpawns[_pendingId] = _allowBotSpawns;
        }
        LocalHumanSpawns[_pendingId] = _allowHumanSpawns;
        
        foreach (var member in ClusterMembers(_cluster))
        {
            LocalStartingPoints[member] = _isStartingPoint && (!Points.TryGetValue(member, out var point) || point.PlayerEligible);
            if (_destination.PlayerEligible && Points.GetValueOrDefault(member)?.PlayerEligible == true)
            {
                LocalBotSpawns[member] = _allowBotSpawns;
            }
            LocalHumanSpawns[member] = _allowHumanSpawns;
            if (_destination.ScavCategories.HasValue && Points.GetValueOrDefault(member) is { ScavCategories: { } categories } scav)
            {
                categories = (categories & ~EditableCategories) | (_categories & EditableCategories);
                Points[member] = Edits[member] = scav with
                {
                    ScavCategories = categories,
                    Label = $"Savage / {categories} {scav.Zone}"
                };
            }
        }

        RememberLinks(ParseLinks(_conflicts), false);
        RememberLinks(ParseLinks(_approvals), true);

        RefreshClusterList();
        if (!_destination.ScavCategories.HasValue)
        {
            _lastCluster = _cluster;
        }
    }

    private static void RememberLinks(string[] links, bool approvals)
    {
        var edits = approvals ? ApprovalEdits : ConflictEdits;
        if (_cluster.Length > 0)
        {
            var targets = new HashSet<string>(Links(_cluster, approvals), StringComparer.OrdinalIgnoreCase);
            targets.UnionWith(links);
            foreach (var target in targets)
            {
                var reverse = new HashSet<string>(Links(target, approvals), StringComparer.OrdinalIgnoreCase);
                if (HasLink(links, target))
                {
                    reverse.Add(_cluster);
                }
                else
                {
                    reverse.Remove(_cluster);
                }

                edits[target] = new List<string>(reverse).ToArray();
            }

            edits[_cluster] = links;
        }
    }

    private static bool HasLink(string[] links, string cluster)
    {
        return Array.Exists(links, link => string.Equals(link, cluster, StringComparison.OrdinalIgnoreCase));
    }

    private static string[] ParseLinks(string value)
    {
        var links = new HashSet<string>(value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
        return new List<string>(links).ToArray();
    }

    private static void BeginClusterInput(GameWorld world)
    {
        if (EditingCluster)
        {
            return;
        }
        world.GetComponent<SpawnPointEditor>()?.Open();

        if (!_namesReady)
        {
            _ = LoadNames(world);
            _status = "Waiting for cluster names. Try editing again when loaded.";
            return;
        }
        
        if (_draft == null)
        {
            if (_selected == null)
            {
                _status = "Select or place a point first.";
                return;
            }

            _moving = true;
            _pendingWorld = world;
            _pendingId = _selected.Id;
            _destination = _selected;
            _draft = new Draft(Utility.CurrentLocation, _selected.Id, "", "", 0, null, 0f);
        }

        _categories = _destination.ScavCategories.GetValueOrDefault();
        var current = ClusterFor(_pendingId);
        var reuseCluster = !_moving && !_destination.ScavCategories.HasValue;
        _cluster = reuseCluster ? _lastCluster : current;
        ReadClusterSettings(_cluster);

        if (_moving && _cluster.Length == 0)
        {
            _allowBotSpawns = AllowsBotSpawns(_pendingId);
            _allowHumanSpawns = AllowsHumanSpawns(_pendingId);
            _isStartingPoint = _destination.PlayerEligible && IsStartingPoint(_pendingId.ToString());
        }

        _status = "";
        _cursorVisible = Cursor.visible;
        _cursorLock = Cursor.lockState;
        EditingCluster = true;
        _authorPosition = world.MainPlayer.Position;
        
        var camera = Camera.main;
        _cameraHeading = camera != null ? camera.transform.eulerAngles.y : world.MainPlayer.Transform.rotation.eulerAngles.y;
        _mapNorth = Comfort.Common.Singleton<LevelSettings>.Instance?.NorthDirection ?? 0f;
        _facing = _destination.Facing.ToString("0.##");
        _facingMode = !_editingBatch && _draft.Position != null ? 1 : 0;
        _editorScroll = Vector2.zero;
        _openedFrame = Time.frameCount;
        _waitForEnterRelease = Input.GetKey(KeyCode.KeypadEnter) || Input.GetKey(KeyCode.Return);
        _focus = "ABPSCluster";

        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    internal static void EndClusterInput()
    {
        if (!EditingCluster)
        {
            return;
        }
        EditingCluster = false;
        _closedFrame = Time.frameCount;

        Cursor.lockState = _cursorLock;
        Cursor.visible = _cursorVisible;
    }

    internal static void HandleClusterInput()
    {
        if (_dropValidation != null && !_dropValidation.MoveNext())
        {
            _dropValidation = null;
        }
        
        if (Input.GetKeyDown(KeyCode.Escape))
        {
            Discard();
            return;
        }

        if (Time.frameCount == _openedFrame)
        {
            return;
        }

        if (_waitForEnterRelease)
        {
            _waitForEnterRelease = Input.GetKey(KeyCode.KeypadEnter) || Input.GetKey(KeyCode.Return);
            if (_waitForEnterRelease)
            {
                return;
            }
        }
        if (AbpsConfig.SavePoint.Value.IsDown() || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
        {
            SubmitCluster();
        }
    }

    private static void SubmitCluster()
    {
        if (!EditingCluster || _draft == null || _saving || _pending != null)
        {
            return;
        }

        _cluster = _cluster.Trim();
        var links = ParseLinks(_conflicts);
        var approvals = ParseLinks(_approvals);
        if (_cluster.Contains(',') || (links.Length + approvals.Length > 0 && _cluster.Length == 0) || HasLink(links, _cluster) || HasLink(approvals, _cluster))
        {
            _status = "Enter one cluster ID and list only other clusters as links.";
            return;
        }

        if (Array.Exists(approvals, id => HasLink(links, id)))
        {
            _status = "A cluster cannot be both approved and conflicting.";
            return;
        }

        SpawnClusterOptions options = null;
        if (_destination.PlayerEligible)
        {
            if (!int.TryParse(_waveDistance, out var distance) || distance < 0)
            {
                _status = "Enter a whole minimum distance of 0 metres or more.";
                return;
            }
            options = new SpawnClusterOptions(_allowWaves, distance, _clusterName.Trim());
        }

        var facing = FacingFor(_destination.Position, _destination.Position, _world.MainPlayer.Position);
        if (_facingMode == 8)
        {
            if (!float.TryParse(_facing, out var degrees) || !float.IsFinite(degrees))
            {
                _status = "Enter a facing angle in degrees.";
                return;
            }
            facing = Mathf.Repeat(degrees, 360f);
        }

        if (!CheckClusterAiEligibility())
        {
            return;
        }
        if (_editingBatch)
        {
            SubmitBatch(options, links, approvals);
            return;
        }

        if (!FinalizePlacement())
        {
            return;
        }

        int? categoryMask = null;
        if (_destination.ScavCategories.HasValue)
        {
            if (_categories == ESpawnCategoryMask.None)
            {
                _status = "Select at least one spawn category.";
                return;
            }

            categoryMask = (int)(_categories & EditableCategories);
            _destination = _destination with
            {
                ScavCategories = _categories,
                Label = $"Savage / {_categories} {_destination.Zone}"
            };
        }

        if (facing.HasValue)
        {
            _destination = _destination with { Facing = facing.Value };
        }
        _pending = JsonSerializer.Serialize(new
        {
            _draft.Map,
            _draft.Id,
            _draft.Kind,
            _draft.Zone,
            _draft.CorePointId,
            _draft.Position,
            Rotation = _destination.Facing,
            Facing = facing,
            Cluster = _cluster,
            ConflictingClusterIds = links,
            AlwaysApprovedClusterIds = approvals,
            AllowBotSpawns = _destination.PlayerEligible ? _allowBotSpawns : (bool?)null,
            IsStartingPoint = _isStartingPoint && _allowBotSpawns,
            AllowHumanSpawns = _allowHumanSpawns,
            Options = options,
            CategoryMask = categoryMask
        });

        EndClusterInput();
        _ = Save();
    }

    private static void DrawCategory(ESpawnCategoryMask category)
    {
        if (GUILayout.Toggle((_categories & category) != 0, category.ToString()))
        {
            _categories |= category;
        }
        else
        {
            _categories &= ~category;
        }
    }

    internal static void DrawClusterInput()
    {
        var current = Event.current;
        if (current.type == EventType.KeyDown && current.keyCode == KeyCode.Escape)
        {
            current.Use();
            GUI.FocusControl(null);
            Discard();
            return;
        }

        var requiredMesh = RequiresNavMesh();
        var width = Mathf.Min(470f, Screen.width - 24f);
        var height = Mathf.Min(Screen.height - 32f, _editingBatch ? 628f : _destination.PlayerEligible ? 526f : 322f);
        var area = new Rect(_editingBatch ? 12f : (Screen.width - width) / 2f, (Screen.height - height) / 2f, width, height);

        if (_editingBatch && _layout != 0)
        {
            DrawDropPreview(area);
        }

        GUI.Box(area, _editingBatch ? $"Edit {_batch.Count} nearby PMC points" : "Edit spawn point");
        GUILayout.BeginArea(new Rect(area.x + 12f, area.y + 24f, width - 24f, area.height - 24f));

        _editorScroll = GUILayout.BeginScrollView(_editorScroll);
        var submit = false;
        if (current.keyCode is KeyCode.Return or KeyCode.KeypadEnter)
        {
            switch (current.type)
            {
                case EventType.KeyUp:
                    _waitForEnterRelease = false;
                    break;
                case EventType.KeyDown:
                    submit = !_waitForEnterRelease && Time.frameCount != _openedFrame;
                    current.Use();
                    break;
            }
        }
        if (current.type == EventType.KeyDown && current.keyCode == KeyCode.Tab)
        {
            _focus = GUI.GetNameOfFocusedControl() switch
            {
                "ABPSCluster" => "ABPSConflicts",
                "ABPSConflicts" when _destination.PlayerEligible => "ABPSApprovals",
                _ => "ABPSCluster"
            };
            current.Use();
        }

        if (_editingBatch)
        {
            DrawBatchLayout();
        }
        else if (_destination.PlayerEligible)
        {
            GUILayout.Label($"{_destination.Id.ToString()[..8]} · Infiltration: {_destination.Infiltration}");
        }

        if (_destination.ScavCategories.HasValue)
        {
            GUILayout.Label("Spawn categories");
            GUILayout.BeginHorizontal();
            DrawCategory(ESpawnCategoryMask.Player);
            DrawCategory(ESpawnCategoryMask.Bot);
            DrawCategory(ESpawnCategoryMask.Boss);
            GUILayout.EndHorizontal();
        }

        GUILayout.Label(_editingBatch ? "Spawn facing" : $"Spawn facing (current {_destination.Facing:0.#}°)");
        _facingMode = GUILayout.SelectionGrid(_facingMode, FacingModes, 3);
        if (_facingMode == 8)
        {
            GUILayout.BeginHorizontal();
            _facing = GUILayout.TextField(_facing, 12);
            if (GUILayout.Button("Use my heading"))
            {
                _facing = _cameraHeading.ToString("0.##");
            }
            GUILayout.EndHorizontal();
        }

        GUILayout.Label("Cluster ID");
        GUI.SetNextControlName("ABPSCluster");

        var cluster = GUILayout.TextField(_cluster, 80);
        if (cluster != _cluster)
        {
            _cluster = cluster;
            ReadClusterSettings(cluster.Trim());
        }

        if (_destination.PlayerEligible)
        {
            GUILayout.Label("Cluster name (optional)");
            _clusterName = GUILayout.TextField(_clusterName, 80);
        }

        GUILayout.Label("Conflicting cluster IDs (comma-separated)");
        GUI.SetNextControlName("ABPSConflicts");

        _conflicts = GUILayout.TextField(_conflicts);
        if (_destination.PlayerEligible)
        {
            GUILayout.Label("Always approved cluster IDs (opening PMC spacing, including human starts)");
            GUI.SetNextControlName("ABPSApprovals");
            _approvals = GUILayout.TextField(_approvals);
        }

        _allowHumanSpawns = GUILayout.Toggle(_allowHumanSpawns, "Allow human spawns");

        if (_destination.PlayerEligible)
        {
            _allowBotSpawns = GUILayout.Toggle(_allowBotSpawns, "Allow AI PMC spawns");
            var enabled = GUI.enabled;
            GUI.enabled = enabled && _allowBotSpawns;
            _isStartingPoint = GUILayout.Toggle(_allowBotSpawns && _isStartingPoint, "Use for automatic starting PMCs");
            _allowWaves = GUILayout.Toggle(_allowWaves, "Allow AI PMC waves");
            
            if (_allowWaves && _allowBotSpawns)
            {
                GUILayout.Label("Wave distance from human and AI PMCs (m, 0 uses map settings)");
                _waveDistance = GUILayout.TextField(_waveDistance, 9);
            }
            
            GUI.enabled = enabled;
        }

        if (_editingBatch && requiredMesh != RequiresNavMesh())
        {
            InvalidatePreview();
        }
        if (_focus != null && current.type != EventType.Layout)
        {
            GUI.FocusControl(_focus);
            _focus = null;
        }

        GUILayout.Label(_status.Length > 0 ? _status : "Tab switches fields · Enter saves · Esc cancels");

        if (GUILayout.Button(_editingBatch && _layout != 0 ? "Finalize drop" : "Save"))
        {
            submit = true;
        }

        GUILayout.EndScrollView();
        GUILayout.EndArea();
        if (submit)
        {
            SubmitCluster();
        }
    }
}
