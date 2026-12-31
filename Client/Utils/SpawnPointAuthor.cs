using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading.Tasks;
using BepInEx.Configuration;
using Comfort.Common;
using EFT;
using EFT.Game.Spawning;
using EFT.Communications;
using SPTushonka.Common.Http;
using UnityEngine;
using UnityEngine.AI;

namespace BotPlacementSystemClient.Utils;

internal static partial class SpawnPointAuthor
{
    internal static int SelectionRadius { get; private set; } = 30;

    private static string _cluster = "";
    private static string _status = "";
    private static string _pending;
    private static Guid _pendingId;
    private static bool _saving;

    internal sealed record Point(Guid Id, Vector3 Position, string Label, bool Zoned, Color Color, bool PlayerEligible, string Infiltration, string Zone, int CorePointId, ESpawnCategoryMask? ScavCategories, float Facing = 0f, ESpawnCategoryMask Categories = ESpawnCategoryMask.Player, EPlayerSideMask Sides = EPlayerSideMask.Pmc, bool SnipeZone = false);

    private static readonly Dictionary<Guid, Point> Edits = [];
    internal static readonly Dictionary<Guid, Point> Points = [];
    private static GameWorld _world;
    private static GameWorld _pendingWorld;
    private static Point[] _nearby = [];
    private static Point _selected;
    private static Point _destination;
    private static bool _moving;
    private static readonly HashSet<Guid> DeletedPoints = [];
    private static Guid _confirmDeleteId;
    private static float _confirmDeleteUntil;

    internal static Point Selected
    {
        get => _selected;
    }
    internal static Point[] Candidates { get; private set; } = [];
    internal static Guid? SelectedId
    {
        get => _selected?.Id;
    }
    internal static Point PendingPoint
    {
        get => _pendingWorld == _world && (_draft != null || _pending != null) ? _destination : null;
    }
    internal static string Status
    {
        get => _saving ? "Saving spawn point..." : _status;
    }

    private static void SetWorld(GameWorld world)
    {
        if (_world == world)
        {
            return;
        }

        EndClusterInput();
        if (_pending == null)
        {
            _draft = null;
        }

        LocalClusters.Clear();
        LocalStartingPoints.Clear();
        LocalHumanSpawns.Clear();
        LocalBotSpawns.Clear();
        LocalOptions.Clear();
        _nameWorld = null;
        _namesReady = false;
        
        if (_pending == null)
        {
            ClearBatch();
        }
        
        ConflictEdits.Clear();
        ApprovalEdits.Clear();
        _world = world;
        Edits.Clear();
        DeletedPoints.Clear();
        _confirmDeleteId = Guid.Empty;
        Points.Clear();

        _nearby = [];
        _selected = null;
        if (_pending == null)
        {
            _status = "";
        }
    }

    internal static void LoadPoints(GameWorld world)
    {
        SetWorld(world);
        Points.Clear();
        _ = LoadNames(world);
        
        foreach (var point in SpawnPointsCollection.CreateFromScene())
        {
            if (!Guid.TryParse(point.Id, out var id) || DeletedPoints.Contains(id))
            {
                continue;
            }

            var player = BotPlacementSystemServer.Helpers.PmcPositionPlanner.IsStartingPoint((int)point.Categories, (int)point.Sides, point.Infiltration);
            var scav = (point.Categories & ESpawnCategoryMask.Bot) != 0 && point.Sides.Contain(EPlayerSide.Savage);
            var color = player ? Color.green : scav ? Color.red : Color.gray;
            Points[id] = new Point(id, point.Position, $"{point.Sides} / {point.Categories} {point.BotZoneName}", !string.IsNullOrWhiteSpace(point.BotZoneName), color, player, point.Infiltration, point.BotZoneName, point.CorePointId, point.Sides == EPlayerSideMask.Savage ? point.Categories : null, point.Rotation.eulerAngles.y, point.Categories, point.Sides, point.IsSnipeZone);
        }

        foreach (var point in Edits.Values)
        {
            Points[point.Id] = point;
        }

        RefreshClusterList();
    }

    private static Point[] Nearby(GameWorld world)
    {
        var position = world.MainPlayer.Position;
        List<Point> nearby = [];
        foreach (var point in Points.Values)
        {
            if ((point.Position - position).sqrMagnitude <= SelectionRadius * SelectionRadius)
            {
                nearby.Add(point);
            }
        }
        
        nearby.Sort((first, second) =>
        {
            var distance = (first.Position - position).sqrMagnitude.CompareTo((second.Position - position).sqrMagnitude);
            return distance != 0 ? distance : first.Id.CompareTo(second.Id);
        });
        
        return nearby.ToArray();
    }

    internal static void RefreshCandidates(GameWorld world)
    {
        Candidates = Nearby(world);
    }

    private static void Discard()
    {
        EndClusterInput();
        _pending = null;
        _draft = null;
        ClearBatch();
        _status = "Pending point discarded.";
    }

    internal static void HandleKeys(GameWorld world)
    {
        if (_saving || BlockRaidInput)
        {
            return;
        }

        if (_pending != null)
        {
            if (AbpsConfig.RetryPoint.Value.IsDown())
            {
                _ = Save();
            }
            else if (AbpsConfig.DiscardPoint.Value.IsDown())
            {
                Discard();
            }
            return;
        }

        if (_draft == null)
        {
            if (AbpsConfig.DeletePoint.Value.IsDown())
            {
                ConfirmDelete(world);
                return;
            }

            if (AbpsConfig.IncreaseRadius.Value.IsDown() || AbpsConfig.DecreaseRadius.Value.IsDown())
            {
                var change = AbpsConfig.IncreaseRadius.Value.IsDown() ? 2 : -2;
                SelectionRadius = Mathf.Clamp(SelectionRadius + change, 2, 60);
                RefreshCandidates(world);
                return;
            }
            if (AbpsConfig.EditNearbyCluster.Value.IsDown())
            {
                BeginBatch(world);
                return;
            }
        }

        if (AbpsConfig.SavePoint.Value.IsDown() || Input.GetKeyDown(KeyCode.Return))
        {
            BeginClusterInput(world);
            return;
        }

        if (_draft != null && (AbpsConfig.CancelPoint.Value.IsDown() || AbpsConfig.DiscardPoint.Value.IsDown()))
        {
            Discard();
            return;
        }

        if (_draft != null && !(AbpsConfig.PlacePlayer.Value.IsDown() || AbpsConfig.PlaceScav.Value.IsDown() || AbpsConfig.MovePoint.Value.IsDown()))
        {
            return;
        }

        if (AbpsConfig.PlacePlayer.Value.IsDown())
        {
            Create(world, false);
        }
        else if (AbpsConfig.PlaceScav.Value.IsDown())
        {
            Create(world, true);
        }
        else if (AbpsConfig.SelectPoint.Value.IsDown())
        {
            RefreshCandidates(world);
            var nearby = Candidates;
            var index = Array.FindIndex(nearby, point => point.Id == SelectedId);
            _selected = nearby.Length == 0 ? null : nearby[(index + 1) % nearby.Length];
            _status = _selected == null ? $"No points within {SelectionRadius} m." : $"Selected {_selected.Label} · {_selected.Id.ToString()[..8]}";
        }
        else if (AbpsConfig.MovePoint.Value.IsDown())
        {
            if (_selected != null)
            {
                Create(world, false, _selected);
            }
            else
            {
                _status = "Select a nearby point first.";
            }
        }
        else if (AbpsConfig.CancelPoint.Value.IsDown())
        {
            _selected = null;
            _status = "Selection cleared.";
        }
    }

    public static void Draw(ConfigEntryBase entry)
    {
        GUILayout.BeginVertical();
        var world = Singleton<GameWorld>.Instance;
        SetWorld(world);

        if (_saving)
        {
            GUILayout.Label("Saving spawn point...");
        }
        else if (EditingCluster)
        {
            GUILayout.Label("Editing spawn point cluster");
        }
        else if (_pending != null)
        {
            if (GUILayout.Button("Retry saving point"))
            {
                _ = Save();
            }
            if (GUILayout.Button("Discard pending point"))
            {
                Discard();
            }
        }
        else if (world?.MainPlayer == null)
        {
            GUILayout.Label("Available in raid");
        }
        else
        {
            if ((_draft != null || _selected != null) && GUILayout.Button("Finalize position and edit cluster"))
            {
                BeginClusterInput(world);
            }

            if (_draft != null && GUILayout.Button("Discard staged point"))
            {
                Discard();
            }

            if (GUILayout.Button("Create player point"))
            {
                Create(world, false);
            }

            if (GUILayout.Button("Create scav point"))
            {
                Create(world, true);
            }

            if (GUILayout.Button($"Find points within {SelectionRadius} m"))
            {
                world.GetComponent<SpawnPointEditor>()?.Open();
                RefreshCandidates(world);
                _nearby = Candidates;
                _status = _nearby.Length == 0 ? $"No spawn points within {SelectionRadius} m." : "Select the point to move.";
            }

            foreach (var point in _nearby)
            {
                if (!GUILayout.Button($"{point.Label} · {point.Id.ToString()[..8]} · {Vector3.Distance(point.Position, world.MainPlayer.Position):0.0} m"))
                {
                    continue;
                }

                _selected = point;
                _nearby = [];
                _status = "Stand at the destination, then move the selected point.";
            }

            if (_selected != null)
            {
                GUILayout.Label($"Selected: {_selected.Label} · {_selected.Id}");
                if (GUILayout.Button("Move selected point here"))
                {
                    Create(world, false, _selected);
                }

                if (GUILayout.Button("Cancel selection"))
                {
                    _selected = null;
                }
            }
        }
        if (_status.Length > 0)
        {
            GUILayout.Label(_status);
        }

        GUILayout.EndVertical();
    }

    private static void CancelPlacement(string message)
    {
        _draft = null;
        _destination = null;
        _status = message;
        NotificationManager.DisplayMessageNotification(message, iconType: ENotificationIconType.Alert);
    }

    private const float HumanGroundClearance = 0.15f;
    private const float NavMeshProbeClearance = 0.05f;

    private static bool TryGroundPosition(Vector3 target, int mask, out Vector3 position, float clearance, float height = 1f, float depth = 2f)
    {
        if (Physics.Raycast(target + Vector3.up * height, Vector3.down, out var hit, height + depth, mask, QueryTriggerInteraction.Ignore) && hit.normal.y >= 0.4f)
        {
            position = hit.point + Vector3.up * clearance;
            return true;
        }

        position = default;
        return false;
    }

    private static bool RequiresNavMesh()
    {
        if (_destination.PlayerEligible)
        {
            return _allowBotSpawns;
        }
        return !_destination.ScavCategories.HasValue || _categories != ESpawnCategoryMask.Player;
    }

    private static bool PlacementError(string message)
    {
        _status = message;
        NotificationManager.DisplayMessageNotification(message, iconType: ENotificationIconType.Alert);
        return false;
    }

    private static ISpawnPoint FindScavAnchor(Vector3 position, NavMeshPath path)
    {
        ISpawnPoint anchor = null;
        var nearest = float.PositiveInfinity;
        foreach (var point in SpawnPointsCollection.CreateFromScene())
        {
            if (point.IsSnipeZone || point.CorePointId <= 0 || string.IsNullOrWhiteSpace(point.BotZoneName) ||
                (point.Categories & ESpawnCategoryMask.Bot) == 0 || !point.Sides.Contain(EPlayerSide.Savage))
            {
                continue;
            }

            var distance = (point.Position - position).sqrMagnitude;
            if (distance >= nearest || AICorePointHolder.GetCorePointStatic(point.CorePointId, true) == null)
            {
                continue;
            }

            if (path == null || NavMesh.CalculatePath(position, point.Position, NavMesh.AllAreas, path) && path.status == NavMeshPathStatus.PathComplete)
            {
                nearest = distance;
                anchor = point;
            }
        }

        return anchor;
    }

    private static bool WasAiEligible(Point point)
    {
        return point.PlayerEligible ? AllowsBotSpawns(point.Id) : point.ScavCategories != ESpawnCategoryMask.Player;
    }

    private static bool CheckNewAiEligibility(Guid id)
    {
        if (!Points.TryGetValue(id, out var point))
        {
            return true;
        }

        var enablingPmc = _destination.PlayerEligible && _allowBotSpawns && point.PlayerEligible && !AllowsBotSpawns(id);
        var enablingScav = _destination.ScavCategories.HasValue && _categories != ESpawnCategoryMask.Player && point.ScavCategories == ESpawnCategoryMask.Player;
        if (!enablingPmc && !enablingScav)
        {
            return true;
        }

        if (NavMesh.SamplePosition(point.Position, out _, 0.1f, NavMesh.AllAreas))
        {
            return true;
        }
        return PlacementError($"Cannot enable AI for {id.ToString()[..8]}: move it onto the NavMesh first.");
    }

    private static bool CheckClusterAiEligibility()
    {
        if (!RequiresNavMesh())
        {
            return true;
        }

        foreach (var id in ClusterMembers(_cluster))
        {
            if (id == _pendingId || _editingBatch && BatchIds.Contains(id))
            {
                continue;
            }
            if (!CheckNewAiEligibility(id))
            {
                return false;
            }
        }

        if (_editingBatch)
        {
            if (_layout == 0)
            {
                foreach (var point in _batch)
                {
                    if (!CheckNewAiEligibility(point.Id))
                    {
                        return false;
                    }
                }
            }
            return true;
        }
        return _draft.Position != null || CheckNewAiEligibility(_pendingId);
    }

    private static bool FinalizePlacement()
    {
        if (_draft.Position == null)
        {
            return true;
        }

        var target = new Vector3(_draft.Position.x, _draft.Position.y, _draft.Position.z);
        var needsMesh = RequiresNavMesh();
        var clearance = needsMesh ? NavMeshProbeClearance : HumanGroundClearance;
        if (!TryGroundPosition(target, _world.MainPlayer.MovementContext.GroundMask, out var position, clearance, 0.1f, 0.3f))
        {
            return PlacementError("Cannot save: no ground collider at the staged point.");
        }

        NavMeshPath path = null;
        if (needsMesh)
        {
            if (!NavMesh.SamplePosition(position, out var hit, 0.4f, NavMesh.AllAreas))
            {
                return PlacementError("Cannot save an AI spawn here: no NavMesh at the staged point.");
            }
            position = hit.position;
            if (_destination.Zoned)
            {
                path = new NavMeshPath();
                if (_moving && (!Points.TryGetValue(_pendingId, out var original)
                    || WasAiEligible(original) && (!NavMesh.CalculatePath(original.Position, position, NavMesh.AllAreas, path)
                        || path.status != NavMeshPathStatus.PathComplete)))
                {
                    return PlacementError("Cannot move this AI spawn: the destination is unreachable from its zone.");
                }
            }
        }

        if (!_moving && _draft.Kind == "Scav")
        {
            var anchor = FindScavAnchor(position, path);
            if (anchor == null)
            {
                return PlacementError("Cannot save: no eligible scav anchor with a valid zone and core ID.");
            }
            _draft = _draft with { Zone = anchor.BotZoneName, CorePointId = anchor.CorePointId };
            _destination = _destination with { Zone = anchor.BotZoneName, CorePointId = anchor.CorePointId };
        }

        _destination = _destination with { Position = position };
        _draft = _draft with { Position = new Coordinates(position.x, position.y, position.z) };
        return true;
    }

    private static void Create(GameWorld world, bool scav, Point selected = null)
    {
        try
        {
            world.GetComponent<SpawnPointEditor>()?.Open();
            var player = world.MainPlayer;
            if (!TryGroundPosition(player.Position, player.MovementContext.GroundMask, out var position, HumanGroundClearance))
            {
                CancelPlacement("Spawn point placement canceled: no ground collider at your feet.");
                return;
            }

            var zone = "";
            var core = 0;
            _pendingWorld = world;
            _moving = selected != null;
            _pendingId = selected?.Id ?? Guid.NewGuid();

            var categories = selected?.ScavCategories ?? (scav ? ESpawnCategoryMask.Bot | ESpawnCategoryMask.Boss : (ESpawnCategoryMask?)null);

            _destination = new Point(_pendingId, position, selected?.Label ?? (scav ? $"Savage / {categories} {zone}" : "Player"), selected?.Zoned ?? scav, selected != null ? Color.cyan : scav ? Color.red : Color.green, selected?.PlayerEligible ?? !scav, selected != null ? selected.Infiltration : scav ? null : Patches.BossSpawnScenarioInitPatch.FindInfiltration(position), selected?.Zone ?? zone, selected?.CorePointId ?? core, categories, selected?.Facing ?? player.Transform.rotation.eulerAngles.y, selected?.Categories ?? ESpawnCategoryMask.Player, selected?.Sides ?? (scav ? EPlayerSideMask.Savage : EPlayerSideMask.Pmc), selected?.SnipeZone ?? false);
            _draft = new Draft(Utility.CurrentLocation, _pendingId, scav ? "Scav" : "Player", zone, core, new Coordinates(position.x, position.y, position.z), player.Transform.rotation.eulerAngles.y);
            _status = $"Position staged. Press {AbpsConfig.SavePoint.Value} to edit its cluster.";
        }
        catch (Exception ex)
        {
            CancelPlacement($"Spawn point placement canceled: {ex.Message}");
            Plugin.LogSource.LogError(ex);
        }
    }

    private static void ConfirmDelete(GameWorld world)
    {
        if (_selected == null)
        {
            _status = "Select a nearby point to delete first.";
            return;
        }

        var id = _selected.Id;
        if (_confirmDeleteId == id && Time.unscaledTime < _confirmDeleteUntil)
        {
            _confirmDeleteId = Guid.Empty;
            _ = DeletePoint(world, id);
            return;
        }

        _confirmDeleteId = id;
        _confirmDeleteUntil = Time.unscaledTime + 5f;
        _status = $"Press {AbpsConfig.DeletePoint.Value} again within 5 s to delete {id.ToString()[..8]} from future raids.";
    }

    private static async Task DeletePoint(GameWorld world, Guid id)
    {
        _saving = true;
        try
        {
            var payload = JsonSerializer.Serialize(new { Map = Utility.CurrentLocation, Id = id });
            var response = await RequestHandler.PostJsonAsync("/botplacementsystem/deleteSpawnPoint", payload);
            if (JsonSerializer.Deserialize<Guid>(response) != id)
            {
                throw new InvalidOperationException("Server did not confirm the deleted point.");
            }

            if (world != null && world == _world)
            {
                DeletedPoints.Add(id);
                Edits.Remove(id);
                Points.Remove(id);
                LocalClusters[id] = "";
                _selected = null;
                _nearby = [];
                RefreshCandidates(world);
                RefreshClusterList();
            }

            _status = $"Deleted {id} for future raids.";
            Plugin.LogSource.LogInfo(_status);
        }
        catch (Exception ex)
        {
            _status = $"Delete failed: {ex.Message}";
            Plugin.LogSource.LogError(_status);
        }
        finally
        {
            _saving = false;
        }
    }

    private static async Task Save()
    {
        _saving = true;
        try
        {
            var route = _batch.Count > 0 ? "/botplacementsystem/editSpawnCluster" : _moving ? "/botplacementsystem/moveSpawnPoint" : "/botplacementsystem/spawnPoint";
            var response = await RequestHandler.PostJsonAsync(route, _pending);
            if (JsonSerializer.Deserialize<Guid>(response) != _pendingId)
            {
                throw new InvalidOperationException("Server did not confirm the spawn point.");
            }

            if (_pendingWorld != null && _pendingWorld == _world)
            {
                foreach (var point in _batch)
                {
                    LocalClusters[point.Id] = _cluster;
                    Points[point.Id] = Edits[point.Id] = point;
                }
                RememberAssignment();
                Edits[_pendingId] = _destination;
                Points[_pendingId] = _destination;
                _selected = null;
                _nearby = [];
            }

            _pending = null;
            _draft = null;
            _status = _batch.Count == 0 ? $"Saved {_pendingId} for the next raid." : $"Saved {_batch.Count} points in cluster {_cluster} for the next raid.";
            ClearBatch();
            Plugin.LogSource.LogInfo(_status);
        }
        catch (Exception ex)
        {
            _status = $"Save failed: {ex.Message}";
            Plugin.LogSource.LogError(_status);
        }
        finally
        {
            _saving = false;
        }
    }
}
