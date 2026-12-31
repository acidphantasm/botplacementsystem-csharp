using System;
using System.Collections.Generic;
using EFT;
using UnityEngine;

namespace BotPlacementSystemClient.Utils;

public partial class SpawnPointEditor : MonoBehaviour
{
    private readonly Dictionary<Guid, GameObject> _markers = [];
    private readonly Dictionary<Guid, (Vector3 Position, Color Color, float Facing)> _appearance = [];
    private Mesh _arrowMesh;
    private readonly Dictionary<Color, Material> _materials = [];
    private GameWorld _world;
    private float _nextRefresh;
    private bool _open;
    private string _shortcuts;
    private int _page;
    private int _listWidth;
    private int _listHeight;
    private string[] _listedRows;
    private readonly List<string> _pages = [];
    private const int MaximumNearbyRows = 32;
    private int _visibleRows = 8;
    private readonly GUIContent[] _nearbyLabels = new GUIContent[MaximumNearbyRows];
    private readonly float[] _nearbyHeights = new float[MaximumNearbyRows];
    private GUIStyle _text;
    private GUIStyle _heading;

    public SpawnPointEditor(IntPtr pointer) : base(pointer)
    {
    }

    public void Open()
    {
        if (_open)
        {
            return;
        }

        _world = GetComponent<GameWorld>();
        SpawnPointAuthor.LoadPoints(_world);
        _open = true;
        _nextRefresh = 0f;
    }

    private void Update()
    {
        if (_world == null)
        {
            _world = GetComponent<GameWorld>();
        }

        if (_world?.MainPlayer == null)
        {
            return;
        }

        ObserveGround(_world.MainPlayer);
        if (SpawnPointAuthor.EditingCluster)
        {
            SpawnPointAuthor.HandleClusterInput();
        }
        else if (!Cursor.visible)
        {
            if (_returnPosition.HasValue && AbpsConfig.ReturnFromPoint.Value.IsDown())
            {
                ReturnFromTest(_world.MainPlayer);
            }
            else if (AbpsConfig.ToggleEditor.Value.IsDown())
            {
                if (_open)
                {
                    if (_run.Count > 0)
                    {
                        ReturnFromTest(_world.MainPlayer);
                    }
                    Close();
                }
                else
                {
                    Open();
                }
            }
            else if (_open)
            {
                if (AbpsConfig.TestEligiblePoints.Value.IsDown())
                {
                    if (_run.Count > 0)
                    {
                        ReturnFromTest(_world.MainPlayer);
                    }
                    else
                    {
                        StartGroundRun(_world.MainPlayer);
                    }
                }
                else if (_run.Count == 0)
                {
                    if (AbpsConfig.TestPoint.Value.IsDown())
                    {
                        TestGround(_world.MainPlayer);
                    }
                    else if (AbpsConfig.MoreNearbyRows.Value.IsDown())
                    {
                        _visibleRows = Mathf.Min(MaximumNearbyRows, _visibleRows + 1);
                    }
                    else if (AbpsConfig.FewerNearbyRows.Value.IsDown())
                    {
                        _visibleRows = Mathf.Max(1, _visibleRows - 1);
                    }
                    else if (AbpsConfig.PreviousClusterPage.Value.IsDown())
                    {
                        _page = Mathf.Max(0, _page - 1);
                    }
                    else if (AbpsConfig.NextClusterPage.Value.IsDown())
                    {
                        _page = Mathf.Clamp(_page + 1, 0, Mathf.Max(0, _pages.Count - 1));
                    }
                    else
                    {
                        SpawnPointAuthor.HandleKeys(_world);
                    }
                }
            }
        }

        if (!_open || Time.unscaledTime < _nextRefresh)
        {
            return;
        }

        _nextRefresh = Time.unscaledTime + 0.2f;
        SpawnPointAuthor.RefreshCandidates(_world);

        _shortcuts = $"{AbpsConfig.ToggleEditor.Value}   Toggle editor\n" +
            $"{AbpsConfig.PlacePlayer.Value}   Place player point\n" +
            $"{AbpsConfig.PlaceScav.Value}   Place scav point\n" +
            $"{AbpsConfig.SelectPoint.Value}   Select / cycle nearby points\n" +
            $"{AbpsConfig.DecreaseRadius.Value} / {AbpsConfig.IncreaseRadius.Value}   Nearby radius ({SpawnPointAuthor.SelectionRadius} m)\n" +
            $"{AbpsConfig.FewerNearbyRows.Value} / {AbpsConfig.MoreNearbyRows.Value}   Nearby list rows ({_visibleRows})\n" +
            $"{AbpsConfig.EditNearbyCluster.Value}   Edit nearby PMC points together\n" +
            $"{AbpsConfig.MovePoint.Value}   Move selected point here\n" +
            $"{AbpsConfig.SavePoint.Value}   Finalize / edit cluster\n" +
            $"{AbpsConfig.CancelPoint.Value}   Clear selection\n" +
            $"{AbpsConfig.DeletePoint.Value}   Delete selected point (press twice)\n" +
            $"{AbpsConfig.RetryPoint.Value}   Retry failed save\n" +
            $"{AbpsConfig.DiscardPoint.Value}   Discard pending point\n" +
            $"{AbpsConfig.TestEligiblePoints.Value}   Start / stop grounding run ({AbpsConfig.GroundTestRoles.Value})\n" +
            $"{AbpsConfig.TestPoint.Value}   Test point grounding\n" +
            $"{AbpsConfig.ReturnFromPoint.Value}   Return from test";

        var position = _world.MainPlayer.Position;
        var pending = SpawnPointAuthor.PendingPoint;
        foreach (var point in SpawnPointAuthor.Points.Values)
        {
            if (point.Id != pending?.Id)
            {
                UpdateMarker(point, position);
            }
        }

        if (pending != null)
        {
            UpdateMarker(pending, position);
        }

        foreach (var id in _markers.Keys)
        {
            if (id != pending?.Id && !SpawnPointAuthor.Points.ContainsKey(id))
            {
                _markers[id].SetActive(false);
            }
        }
    }

    private void UpdateMarker(SpawnPointAuthor.Point point, Vector3 position)
    {
        var selected = point.Id == SpawnPointAuthor.SelectedId || SpawnPointAuthor.IsBatchSelected(point.Id);
        var visible = selected || (position - point.Position).sqrMagnitude <= 3600f;
        if (!_markers.TryGetValue(point.Id, out var marker))
        {
            if (!visible)
            {
                return;
            }
            marker = new GameObject("ABPS editor point");
            marker.transform.SetParent(_world.transform, false);

            AddShape(marker, PrimitiveType.Sphere, 0.2f, Vector3.one * 0.4f);
            AddShape(marker, PrimitiveType.Cube, 0.45f, new Vector3(0.055f, 0.5f, 0.055f));

            var arrow = new GameObject("Spawn facing");
            arrow.transform.SetParent(marker.transform, false);
            arrow.AddComponent<MeshFilter>().sharedMesh = FacingArrow();
            arrow.AddComponent<MeshRenderer>();
            _markers.Add(point.Id, marker);
        }

        if (marker.activeSelf != visible)
        {
            marker.SetActive(visible);
        }

        if (!visible)
        {
            return;
        }

        var color = selected ? Color.yellow : point.Color;
        if (_appearance.TryGetValue(point.Id, out var previous) && previous.Position == point.Position && previous.Color == color && Mathf.Abs(Mathf.DeltaAngle(previous.Facing, point.Facing)) < 0.001f)
        {
            return;
        }

        _appearance[point.Id] = (point.Position, color, point.Facing);
        marker.transform.SetPositionAndRotation(point.Position, Quaternion.Euler(0f, point.Facing, 0f));

        var bar = marker.transform.GetChild(1);
        var barHeight = selected ? 0.65f : 0.5f;
        bar.localScale = new Vector3(0.055f, barHeight, 0.055f);
        bar.localPosition = Vector3.up * (0.2f + barHeight / 2f);

        var arrowTop = marker.transform.GetChild(2);
        arrowTop.localPosition = Vector3.up * (0.2f + barHeight);

        var sphere = marker.transform.GetChild(0).GetComponent<Renderer>();
        if (!_materials.TryGetValue(color, out var material))
        {
            material = new Material(sphere.sharedMaterial) { color = color };
            _materials.Add(color, material);
        }

        if (sphere.sharedMaterial == material)
        {
            return;
        }

        arrowTop.GetComponent<Renderer>().sharedMaterial = material;
        sphere.sharedMaterial = material;
        bar.GetComponent<Renderer>().sharedMaterial = material;
    }

    private Mesh FacingArrow()
    {
        if (_arrowMesh != null)
        {
            return _arrowMesh;
        }

        _arrowMesh = new Mesh();
        _arrowMesh.vertices = new Vector3[]
        {
            new(-0.035f, 0f, 0f), new(0.035f, 0f, 0f),
            new(-0.035f, 0f, 0.42f), new(0.035f, 0f, 0.42f),
            new(-0.16f, 0f, 0.42f), new(0.16f, 0f, 0.42f), new(0f, 0f, 0.7f)
        };
        _arrowMesh.triangles = new int[] { 0, 2, 1, 1, 2, 3, 4, 6, 5, 0, 1, 2, 1, 3, 2, 4, 5, 6 };
        _arrowMesh.RecalculateNormals();
        return _arrowMesh;
    }

    private static void AddShape(GameObject marker, PrimitiveType type, float height, Vector3 scale)
    {
        var shape = GameObject.CreatePrimitive(type);
        shape.GetComponent<Collider>().enabled = false;
        shape.transform.SetParent(marker.transform, false);
        shape.transform.localPosition = Vector3.up * height;
        shape.transform.localScale = scale;
    }

    private void OnGUI()
    {
        if (!_open)
        {
            return;
        }

        if (!SpawnPointAuthor.EditingCluster && _shortcuts != null && Event.current.type == EventType.Repaint)
        {
            DrawHud();
        }

        if (SpawnPointAuthor.EditingCluster)
        {
            SpawnPointAuthor.DrawClusterInput();
        }
    }

    private void DrawHud()
    {
        _text ??= new GUIStyle(GUI.skin.label) { fontSize = 13, wordWrap = true, richText = false };
        _heading ??= new GUIStyle(_text) { fontStyle = FontStyle.Bold };

        const float margin = 12f, padding = 8f, gap = 4f;
        var width = Mathf.Min(500f, Screen.width * 0.43f);
        var inner = width - padding * 2f;
        var x = Screen.width - margin - width;
        var rowHeight = Mathf.Ceil(_text.lineHeight) + 6f;
        var shortcutsHeight = _text.CalcHeight(new GUIContent(_shortcuts), inner);
        var status = SpawnPointAuthor.Status;
        if (!string.IsNullOrEmpty(_groundStatus))
        {
            status = string.IsNullOrEmpty(status) ? _groundStatus : $"{status}\n{_groundStatus}";
        }

        var statusHeight = string.IsNullOrEmpty(status) ? 0f : _text.CalcHeight(new GUIContent(status), inner) + gap;
        var legendHeight = padding * 2f + rowHeight + shortcutsHeight + statusHeight;
        var candidates = SpawnPointAuthor.Candidates;
        var maxRows = Mathf.Max(1, Mathf.FloorToInt((Screen.height - margin * 2f - legendHeight - gap - padding * 2f) / rowHeight) - 1);
        var rows = Mathf.Clamp(candidates.Length, 1, Mathf.Min(_visibleRows, maxRows));
        var selected = Array.FindIndex(candidates, point => point.Id == SpawnPointAuthor.SelectedId);
        var first = Mathf.Clamp(selected - rows / 2, 0, Mathf.Max(0, candidates.Length - rows));
        var listHeight = padding * 2f + rowHeight;
        if (candidates.Length == 0)
        {
            listHeight += rowHeight;
        }

        for (var i = first; i < first + rows && i < candidates.Length; i++)
        {
            var point = candidates[i];
            var distance = Vector3.Distance(_world.MainPlayer.Position, point.Position);
            var automatic = point.PlayerEligible && SpawnPointAuthor.IsStartingPoint(point.Id.ToString()) ? "Auto · " : "";
            var label = _nearbyLabels[i - first] ??= new GUIContent();

            label.text = $"{(i == selected ? "›" : " ")}  {distance:0.0} m   {point.Id.ToString()[..8]}   {automatic}{point.Label}";
            _nearbyHeights[i - first] = Mathf.Max(rowHeight, _text.CalcHeight(label, inner));
            listHeight += _nearbyHeights[i - first];
        }

        var y = Mathf.Max(margin, Mathf.Min((Screen.height - legendHeight) / 2f, Screen.height - margin - legendHeight - gap - listHeight));

        DrawPanel(new Rect(x, y, width, legendHeight));
        GUI.Label(new Rect(x + padding, y + padding, inner, rowHeight), "Spawn point editor", _heading);
        GUI.Label(new Rect(x + padding, y + padding + rowHeight, inner, shortcutsHeight), _shortcuts, _text);
        if (statusHeight > 0f)
        {
            GUI.Label(new Rect(x + padding, y + padding + rowHeight + shortcutsHeight + gap, inner, statusHeight), status, _text);
        }

        if (_world?.MainPlayer == null)
        {
            return;
        }

        y += legendHeight + gap;
        DrawClusterList(rowHeight);

        if (SpawnPointAuthor.Selected is { } pointInfo)
        {
            var detailWidth = Mathf.Min(305f, Screen.width * 0.29f);
            var cluster = SpawnPointAuthor.ClusterFor(pointInfo.Id);
            var conflicts = SpawnPointAuthor.Links(cluster);
            var approvals = SpawnPointAuthor.Links(cluster, true);
            var humanSpawns = SpawnPointAuthor.AllowsHumanSpawns(pointInfo.Id) ? "On" : "Off";
            var aiSpawns = pointInfo.PlayerEligible ? $"\nAllow AI PMC spawns: {(SpawnPointAuthor.AllowsBotSpawns(pointInfo.Id) ? "On" : "Off")}" : "";
            var automaticStarts = pointInfo.PlayerEligible ? (SpawnPointAuthor.IsStartingPoint(pointInfo.Id.ToString()) ? "On" : "Off") : "Ineligible";
            var detail = $"{pointInfo.Id}\nInfiltration: {(string.IsNullOrWhiteSpace(pointInfo.Infiltration) ? "None" : pointInfo.Infiltration)}\nSpawn facing: {pointInfo.Facing:0.#}°\nCore ID: {pointInfo.CorePointId}\nCluster ID: {(cluster.Length == 0 ? "None" : cluster)}\nConflicting IDs: {(conflicts.Length == 0 ? "None" : string.Join(", ", conflicts))}\nApproved start IDs: {(approvals.Length == 0 ? "None" : string.Join(", ", approvals))}\nAllow human spawns: {humanSpawns}{aiSpawns}\nAutomatic starting PMCs: {automaticStarts}";
            
            if (pointInfo.PlayerEligible)
            {
                var options = SpawnPointAuthor.OptionsFor(cluster, pointInfo.Id);
                detail += $"\nCluster name: {options.Name}\nPMC waves: {(options.AllowWaves ? "On" : "Off")} · Distance from PMCs: {(options.MinimumPlayerDistance > 0 ? $"{options.MinimumPlayerDistance} m" : "Map settings")}";
            }
            
            var detailHeight = _text.CalcHeight(new GUIContent(detail), detailWidth - padding * 2f);
            var left = x - gap - detailWidth;

            DrawPanel(new Rect(left, y, detailWidth, rowHeight + detailHeight + padding * 2f));
            GUI.Label(new Rect(left + padding, y + padding, detailWidth - padding * 2f, rowHeight), "Selected point", _heading);
            GUI.Label(new Rect(left + padding, y + padding + rowHeight, detailWidth - padding * 2f, detailHeight), detail, _text);
        }

        DrawPanel(new Rect(x, y, width, listHeight));
        var range = candidates.Length > rows ? $" · {first + 1}–{first + rows} of {candidates.Length}" : $" · {candidates.Length}";
        GUI.Label(new Rect(x + padding, y + padding, inner, rowHeight), $"Points within {SpawnPointAuthor.SelectionRadius} m{range}", _heading);
        y += padding + rowHeight;
        
        if (candidates.Length == 0)
        {
            GUI.Label(new Rect(x + padding, y, inner, rowHeight), "No points in range", _text);
        }

        for (var i = first; i < first + rows && i < candidates.Length; i++)
        {
            var height = _nearbyHeights[i - first];
            var previous = GUI.contentColor;
            if (i == selected)
            {
                GUI.contentColor = Color.yellow;
            }

            GUI.Label(new Rect(x + padding, y, inner, height), _nearbyLabels[i - first], _text);
            GUI.contentColor = previous;

            y += height;
        }
    }

    private void DrawClusterList(float rowHeight)
    {
        const float margin = 12f, padding = 8f;
        var width = Mathf.Min(340f, Mathf.Floor(Screen.width * 0.30f));
        var inner = width - padding * 2f;
        var rows = SpawnPointAuthor.ClusterRows;
        if (_listedRows != rows || _listWidth != (int)width || _listHeight != Screen.height)
        {
            _listedRows = rows;
            _listWidth = (int)width;
            _listHeight = Screen.height;
            _pages.Clear();

            var maxHeight = Screen.height - margin * 2f - padding * 2f - rowHeight * 2f;
            var page = "";
            foreach (var row in rows)
            {
                var next = page.Length == 0 ? row : $"{page}\n{row}";
                if (page.Length > 0 && _text.CalcHeight(new GUIContent(next), inner) > maxHeight)
                {
                    _pages.Add(page);
                    page = row;
                }
                else
                {
                    page = next;
                }
            }

            _pages.Add(page.Length > 0 ? page : "No clustered points");
            _page = Mathf.Clamp(_page, 0, _pages.Count - 1);
        }

        var multiple = _pages.Count > 1;
        var text = _pages[_page];
        var textHeight = _text.CalcHeight(new GUIContent(text), inner);
        var height = padding * 2f + rowHeight + textHeight + (multiple ? rowHeight : 0f);
        var y = Mathf.Max(margin, (Screen.height - height) / 2f);

        DrawPanel(new Rect(margin, y, width, height));
        GUI.Label(new Rect(margin + padding, y + padding, inner, rowHeight), $"Clustered points: {rows.Length} · Clusters: {SpawnPointAuthor.ClusterCount}", _heading);
        GUI.Label(new Rect(margin + padding, y + padding + rowHeight, inner, textHeight), text, _text);

        if (multiple)
        {
            GUI.Label(new Rect(margin + padding, y + padding + rowHeight + textHeight, inner, rowHeight), $"{_page + 1}/{_pages.Count}   {AbpsConfig.PreviousClusterPage.Value} / {AbpsConfig.NextClusterPage.Value}", _text);
        }
    }

    private static void DrawPanel(Rect rect)
    {
        var previous = GUI.color;
        GUI.color = new Color(0f, 0f, 0f, 0.75f);
        GUI.DrawTexture(rect, Texture2D.whiteTexture);
        GUI.color = previous;
    }

    private void Close()
    {
        SpawnPointAuthor.EndClusterInput();
        _open = false;
        foreach (var marker in _markers.Values)
        {
            Destroy(marker);
        }
        _markers.Clear();
        _appearance.Clear();
        foreach (var material in _materials.Values)
        {
            Destroy(material);
        }
        _materials.Clear();
        if (_arrowMesh != null)
        {
            Destroy(_arrowMesh);
            _arrowMesh = null;
        }
    }

    private void OnDestroy()
    {
        Close();
    }
}
