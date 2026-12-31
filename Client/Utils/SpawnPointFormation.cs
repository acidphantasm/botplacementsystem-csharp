using System;
using System.Collections;
using UnityEngine;
using UnityEngine.AI;

namespace BotPlacementSystemClient.Utils;

internal static partial class SpawnPointAuthor
{
    private static Vector3 SlotOffset(int index, int count, float spacing)
    {
        var midpoint = (count - 1) * 0.5f;
        switch (_layout)
        {
            case 1:
                if (count == 1 || index == 0)
                {
                    return Vector3.zero;
                }
                var ring = count - 1;
                var radius = ring < 3 ? spacing : Mathf.Max(spacing, spacing / (2f * Mathf.Sin(Mathf.PI / ring)));
                var angle = 2f * Mathf.PI * (index - 1) / ring;
                return new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * radius;
            case 2:
                var rows = Mathf.Max(1, Mathf.RoundToInt(Mathf.Sqrt(count)));
                var extra = count % rows;
                var firstWideRow = (rows - extra) / 2;
                for (var row = 0; row < rows; row++)
                {
                    var width = count / rows;
                    if (row >= firstWideRow && row < firstWideRow + extra)
                    {
                        width++;
                    }
                    
                    if (index < width)
                    {
                        return new Vector3(index - (width - 1) * 0.5f, 0f, (rows - 1) * 0.5f - row) * spacing;
                    }
                    index -= width;
                }
                throw new ArgumentOutOfRangeException(nameof(index));
            case 3:
                return Vector3.right * ((index - midpoint) * spacing);
            case 4:
                return Vector3.forward * ((index - midpoint) * spacing);
            case 5:
            case 6:
                var firstLine = (count + 1) / 2;
                var second = index >= firstLine;
                var length = second ? count - firstLine : firstLine;
                var along = (second ? index - firstLine : index) - (length - 1) * 0.5f;
                var across = count == 1 ? 0f : second ? -0.5f : 0.5f;
                return (_layout == 5 
                    ? new Vector3(along, 0f, across) 
                    : new Vector3(across, 0f, along)) * spacing;
            default:
                throw new InvalidOperationException("Choose a formation first.");
        }
    }

    private static IEnumerator _dropValidation;

    private static void PreviewFormation(Ray? cursorRay, bool validatePaths = true)
    {
        _dropValidation = null;
        var preview = BuildDropPreview(cursorRay, validatePaths);
        if (preview.MoveNext())
        {
            _dropValidation = preview;
        }
    }

    private static IEnumerator BuildDropPreview(Ray? cursorRay, bool validatePaths)
    {
        DropPositions.Clear();
        if (!int.TryParse(_pointCount, out var count) || count < Math.Max(1, _batch.Count) || count > 64
            || !float.TryParse(_spacing, out var spacing) || !float.IsFinite(spacing) || spacing < 1f)
        {
            _status = "Use 1–64 points, include every selected point, and set spacing to at least 1 metre.";
            yield break;
        }

        var player = _world.MainPlayer;
        var ray = cursorRay ?? new Ray(player.Position + Vector3.up, Vector3.down);
        var mask = player.MovementContext.GroundMask;
        if (!Physics.Raycast(ray, out var ground, cursorRay.HasValue ? 150f : 3f, mask, QueryTriggerInteraction.Ignore)
            || ground.normal.y < 0.4f)
        {
            RejectLayout("Choose walkable ground for the centre.");
            yield break;
        }

        var centre = ground.point;
        var needsMesh = validatePaths && RequiresNavMesh();
        if (needsMesh)
        {
            if (!NavMesh.SamplePosition(ground.point, out var anchor, 0.4f, NavMesh.AllAreas))
            {
                RejectLayout("Choose a reachable centre on the NavMesh.");
                yield break;
            }
            centre = anchor.position;
        }

        _previewYaw = player.Transform.rotation.eulerAngles.y;
        var rotation = Quaternion.Euler(0f, _previewYaw, 0f);
        var path = needsMesh ? new NavMeshPath() : null;
        var minimumSpacing = spacing * 0.85f;
        for (var index = 0; index < count; index++)
        {
            var offset = rotation * SlotOffset(index, count, spacing);
            var target = ground.point + offset;
            target.y -= Vector3.Dot(offset, ground.normal) / ground.normal.y;
            if (!validatePaths)
            {
                DropPositions.Add(target);
                continue;
            }
            if (!TryGroundPosition(target, mask, out var position, needsMesh ? NavMeshProbeClearance : HumanGroundClearance))
            {
                RejectLayout($"Slot {index + 1} has no supporting ground collider.");
                yield break;
            }
            if (needsMesh)
            {
                if (!NavMesh.SamplePosition(position, out var slot, 0.4f, NavMesh.AllAreas)
                    || !NavMesh.CalculatePath(centre, slot.position, NavMesh.AllAreas, path)
                    || path.status != NavMeshPathStatus.PathComplete)
                {
                    RejectLayout($"Slot {index + 1} has no reachable ground on the NavMesh.");
                    yield break;
                }
                position = slot.position;
                if (index < _batch.Count && _batch[index].Zoned && WasAiEligible(_batch[index])
                    && (!NavMesh.CalculatePath(_batch[index].Position, position, NavMesh.AllAreas, path)
                        || path.status != NavMeshPathStatus.PathComplete))
                {
                    RejectLayout($"Slot {index + 1} is unreachable from its original zone.");
                    yield break;
                }
            }
            foreach (var previous in DropPositions)
            {
                if ((previous - position).sqrMagnitude < minimumSpacing * minimumSpacing)
                {
                    RejectLayout($"Slot {index + 1} lands too close to another point.");
                    yield break;
                }
            }
            DropPositions.Add(position);
            if (index + 1 < count)
            {
                _status = $"Checking drop positions: {index + 1}/{count}";
                yield return null;
            }
        }
        _status = validatePaths ? $"{count} drop positions ready. Finalize to save." : $"Click to snap and validate {count} estimated positions.";
    }

    private static void DrawDropPreview(Rect panel)
    {
        var camera = Camera.main;
        if (camera == null)
        {
            return;
        }
        
        var current = Event.current;
        var clicked = current.type == EventType.MouseDown && current.button == 0;
        var moved = _nextCursorPreview == 0f || (current.mousePosition - _lastCursor).sqrMagnitude >= 1f;
        var hover = !_cursorPinned && current.type == EventType.Repaint && moved && Time.unscaledTime >= _nextCursorPreview;
        if (_cursorPlacement && (clicked || hover) && !panel.Contains(current.mousePosition))
        {
            var mouse = current.mousePosition;
            var ray = camera.ViewportPointToRay(new Vector3(mouse.x / Screen.width, 1f - mouse.y / Screen.height, 0f));
            _lastCursor = mouse;
            _nextCursorPreview = Time.unscaledTime + 0.016f;
            PreviewFormation(ray, clicked);
            _cursorPinned = clicked && DropPositions.Count > 0;
            
            if (clicked)
            {
                current.Use();
            }
        }
        
        if (current.type != EventType.Repaint)
        {
            return;
        }
        
        var centre = Vector3.zero;
        foreach (var position in DropPositions)
        {
            centre += position;
        }
        
        if (DropPositions.Count > 0)
        {
            centre /= DropPositions.Count;
        }

        for (var index = 0; index < DropPositions.Count; index++)
        {
            var screen = camera.WorldToViewportPoint(DropPositions[index]);
            if (screen.z <= 0f)
            {
                continue;
            }
            
            var x = screen.x * Screen.width;
            var y = (1f - screen.y) * Screen.height;
            var color = GUI.color;
            GUI.color = Color.cyan;
            GUI.DrawTexture(new Rect(x - 5f, y - 1f, 10f, 2f), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(x - 1f, y - 5f, 2f, 10f), Texture2D.whiteTexture);
            
            var position = DropPositions[index];
            var other = DropPositions.Count > 1 ? DropPositions[(index + 1) % DropPositions.Count] : _world.MainPlayer.Position;
            var yaw = FacingFor(position, centre, other) ?? (index < _batch.Count ? _batch[index].Facing : _previewYaw);
            var radians = yaw * Mathf.Deg2Rad;
            var tip = camera.WorldToViewportPoint(position + new Vector3(Mathf.Sin(radians), 0f, Mathf.Cos(radians)) * 0.7f);
            var direction = new Vector2((tip.x - screen.x) * Screen.width, (screen.y - tip.y) * Screen.height);
            if (tip.z > 0f && direction.sqrMagnitude > 0.01f)
            {
                var matrix = GUI.matrix;
                GUIUtility.RotateAroundPivot(Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg, new Vector2(x, y));
                GUI.DrawTexture(new Rect(x, y - 1f, 16f, 2f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(x + 16f, y - 5f, 2f, 10f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(x + 18f, y - 4f, 2f, 8f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(x + 20f, y - 2.5f, 2f, 5f), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(x + 22f, y - 1f, 2f, 2f), Texture2D.whiteTexture);
                GUI.matrix = matrix;
            }
            
            GUI.color = color;
            GUI.Label(new Rect(x + 5f, y - 18f, 38f, 22f), (index + 1).ToString());
        }
    }
}
