using System;
using System.Collections.Generic;
using System.Text.Json;
using BotPlacementSystemServer.Models;
using EFT;
using EFT.Communications;
using UnityEngine;

namespace BotPlacementSystemClient.Utils;

internal static partial class SpawnPointAuthor
{
    private static readonly List<Point> _batch = [];
    private static readonly HashSet<Guid> BatchIds = [];
    private static readonly string[] Layouts = ["Free move", "Circle", "Balanced", "Row", "Column", "Paired rows", "Paired columns"];
    private static string _selectionSummary;
    private static bool _editingBatch;
    private static int _layout;
    private static string _pointCount;
    private static bool _cursorPlacement;
    private static readonly List<Vector3> DropPositions = [];
    private static float _previewYaw;
    private static bool _cursorPinned;
    private static Vector2 _lastCursor;
    private static float _nextCursorPreview;

    private static void InvalidatePreview()
    {
        _dropValidation = null;
        DropPositions.Clear();
        _cursorPinned = false;
        _nextCursorPreview = 0f;
    }
    private static string _spacing = "2";

    internal static bool IsBatchSelected(Guid id)
    {
        return BatchIds.Contains(id);
    }

    private static void ClearBatch()
    {
        _batch.Clear();
        BatchIds.Clear();
        _layout = 0;
        _editingBatch = false;
        _cursorPlacement = false;
        InvalidatePreview();
    }

    private static void BeginBatch(GameWorld world)
    {
        ClearBatch();
        RefreshCandidates(world);
        foreach (var point in Candidates)
        {
            if (point.PlayerEligible)
            {
                _batch.Add(point);
                BatchIds.Add(point.Id);
            }
        }
        _editingBatch = true;
        _pointCount = Math.Max(8, _batch.Count).ToString();

        List<string> labels = [];
        foreach (var point in _batch)
        {
            var cluster = ClusterFor(point.Id);
            labels.Add($"{point.Id.ToString()[..6]} ({(cluster.Length == 0 ? "unassigned" : cluster)})");
        }
        
        _selectionSummary = string.Join(", ", labels);
        _selected = _batch.Count > 0 ? _batch[0] : null;
        if (_selected == null && _namesReady)
        {
            _moving = false;
            _pendingWorld = world;
            _pendingId = Guid.NewGuid();
            _destination = new Point(_pendingId, world.MainPlayer.Position, "Player", false, Color.green, true, null, "", 0, null);
            _draft = new Draft(Utility.CurrentLocation, _pendingId, "Player", "", 0, null, 0f);
        }
        
        BeginClusterInput(world);
        if (!EditingCluster)
        {
            ClearBatch();
            return;
        }
        
        foreach (var point in _batch)
        {
            if (!string.Equals(ClusterFor(point.Id), _cluster, StringComparison.OrdinalIgnoreCase))
            {
                _cluster = "";
                ReadClusterSettings(_cluster);
                break;
            }
        }
    }

    private static void DrawBatchLayout()
    {
        GUILayout.Label($"{_batch.Count} PMC points selected within {SelectionRadius} m. Cluster settings apply to all members.");
        GUILayout.Label(_selectionSummary);
        var layout = GUILayout.SelectionGrid(_layout, Layouts, 3);
        if (layout != _layout)
        {
            if (_layout == 0 && layout != 0 && _facingMode == 0)
            {
                _facingMode = 1;
            }
            _layout = layout;
            InvalidatePreview();
        }
        
        if (_layout == 0)
        {
            GUILayout.Label("Keep the selected points at their current positions.");
            return;
        }

        GUILayout.Label("Total points / spacing (metres)");
        GUILayout.BeginHorizontal();
        var count = GUILayout.TextField(_pointCount, 4);
        var spacing = GUILayout.TextField(_spacing, 6);
        GUILayout.EndHorizontal();
        var cursor = GUILayout.Toggle(_cursorPlacement, "Place at cursor");
        
        if (count != _pointCount || spacing != _spacing || cursor != _cursorPlacement)
        {
            _pointCount = count;
            _spacing = spacing;
            _cursorPlacement = cursor;
            InvalidatePreview();
        }
        
        if (int.TryParse(count, out var total) && total >= _batch.Count)
        {
            GUILayout.Label($"Move {_batch.Count} existing and create {total - _batch.Count}.");
        }
        
        if (_cursorPlacement)
        {
            GUILayout.Label(_cursorPinned ? "Drop positions pinned." : "Point at the ground outside the panel. Click to pin the drop positions.");
            if (_cursorPinned && GUILayout.Button("Pick another position"))
            {
                InvalidatePreview();
            }
        }
        else if (GUILayout.Button("Preview around player"))
        {
            PreviewFormation(null);
        }
    }

    private static void SubmitBatch(SpawnClusterOptions options, string[] links, string[] approvals)
    {
        if (_cluster.Length == 0)
        {
            _status = "Enter a destination cluster ID.";
            return;
        }

        if (_layout == 0 && _batch.Count == 0)
        {
            _status = "Select nearby points or choose a formation to create new ones.";
            return;
        }
        
        if (_layout != 0)
        {
            if (_dropValidation != null)
            {
                _status = "Checking ground and reachability.";
                return;
            }
            
            if (DropPositions.Count == 0 || _cursorPlacement && !_cursorPinned)
            {
                _status = _cursorPlacement ? "Click the ground to pin a valid preview." : "Preview the drop positions before finalizing.";
                return;
            }
            
            foreach (var id in ClusterMembers(_cluster))
            {
                if (!BatchIds.Contains(id))
                {
                    _status = "The destination cluster contains points outside the selection.";
                    return;
                }
            }
        }

        List<Point> staged = [];
        List<object> changes = [];
        var count = _layout == 0 ? _batch.Count : DropPositions.Count;
        var centre = Vector3.zero;
        for (var index = 0; index < count; index++)
        {
            centre += _layout == 0 ? _batch[index].Position : DropPositions[index];
        }
        
        centre /= count;
        for (var index = 0; index < count; index++)
        {
            var create = index >= _batch.Count;
            var point = create ? null : _batch[index];
            Coordinates coordinates = null;
            if (_layout != 0)
            {
                var position = DropPositions[index];
                coordinates = new Coordinates(position.x, position.y, position.z);
                point = create
                    ? new Point(Guid.NewGuid(), position, "Player", false, Color.green, true, Patches.BossSpawnScenarioInitPatch.FindInfiltration(position), "", 0, null)
                    : point with { Position = position };
            }
            
            var otherIndex = (index + 1) % count;
            var other = count == 1 ? _world.MainPlayer.Position : _layout == 0 ? _batch[otherIndex].Position : DropPositions[otherIndex];
            var facing = FacingFor(point.Position, centre, other);
            var yaw = facing ?? (create ? _previewYaw : point.Facing);
            point = point with { Facing = yaw };
            staged.Add(point);
            changes.Add(new { point.Id, Position = coordinates, Create = create, point.Infiltration, Rotation = yaw, Facing = facing });
        }

        _pending = JsonSerializer.Serialize(new
        {
            Map = Utility.CurrentLocation,
            Layout = _layout != 0,
            Points = changes,
            Cluster = _cluster,
            ConflictingClusterIds = links,
            AlwaysApprovedClusterIds = approvals,
            AllowHumanSpawns = _allowHumanSpawns,
            AllowBotSpawns = _allowBotSpawns,
            IsStartingPoint = _allowBotSpawns && _isStartingPoint,
            Options = options
        });
        
        _batch.Clear();
        _batch.AddRange(staged);
        _destination = staged[0];
        _pendingId = _destination.Id;
        EndClusterInput();
        _ = Save();
    }

    private static void RejectLayout(string reason, bool logFailure = true)
    {
        DropPositions.Clear();
        _cursorPinned = false;
        _status = $"Layout canceled. {reason}";
        if (logFailure)
        {
            Plugin.LogSource.LogWarning($"Spawn point formation | Map={Utility.CurrentLocation} | {_status}");
        }
        
        if (!_cursorPlacement || Event.current?.type == EventType.MouseDown)
        {
            NotificationManager.DisplayMessageNotification(_status, iconType: ENotificationIconType.Alert);
        }
    }
}
