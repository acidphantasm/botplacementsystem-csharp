using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Linq;
using System.Text;
using Comfort.Common;
using EFT;
using EFT.Game.Spawning;
using UnityEngine;

namespace BotPlacementSystemClient.Utils;

using EFT.CameraControl;

public class SpawnPointGetter : MonoBehaviour
{
    public SpawnPointGetter(System.IntPtr pointer) : base(pointer)
    {
    }

    private List<SpawnPointInfo> _spawnPointInfo = [];

    private StringBuilder _sb = new();
    private GUIStyle guiStyle;
    private float _screenScale = 1.0f;


    private static Player _player => Singleton<GameWorld>.Instance.MainPlayer;

    public void DumpBossZones()
    {
        try
        {
            var map = Utility.CurrentLocation;
            List<ISpawnPoint> spawnPoints = [.. SpawnPointsCollection.CreateFromScene()];
            var assignments = spawnPoints.Where(point => point != null)
                .Select(point => (Name: point.BotZoneName, Point: point)).ToList();
            foreach (var zone in LocationScene.GetAllObjectsAndWhenISayAllIActuallyMeanIt<BotZone>())
            {
                if (zone == null || !zone.gameObject.scene.isLoaded || zone.SpawnPoints == null)
                {
                    continue;
                }

                foreach (var point in zone.SpawnPoints)
                {
                    if (point != null)
                    {
                        var name = string.IsNullOrWhiteSpace(point.BotZoneName) ? zone.NameZone : point.BotZoneName;
                        assignments.Add((name, point));
                    }
                }
            }

            var points = assignments
                .Select(assignment => new { name = assignment.Name, id = assignment.Point.Id, position = assignment.Point.Position, source = assignment.Point })
                .Where(point => float.IsFinite(point.position.x) && float.IsFinite(point.position.y) && float.IsFinite(point.position.z))
                .DistinctBy(point => (point.name, point.id, point.position))
                .OrderBy(point => point.id, StringComparer.Ordinal)
                .ThenBy(point => point.position.x)
                .ThenBy(point => point.position.y)
                .ThenBy(point => point.position.z)
                .ToList();

            if (points.Count == 0)
            {
                Plugin.LogSource.LogWarning($"No spawn points found on {map}.");
                return;
            }

            var assigned = points.Where(point => !string.IsNullOrWhiteSpace(point.name)).ToList();
            var assignedKeys = assigned.Select(point => (point.id, point.position)).ToHashSet();
            var unassignedSpawnPoints = points.Where(point => string.IsNullOrWhiteSpace(point.name) && !assignedKeys.Contains((point.id, point.position)))
                .DistinctBy(point => (point.id, point.position))
                .Select(point => DescribeSpawnPoint(point.source)).ToList();

            var zones = assigned.GroupBy(point => point.name, StringComparer.Ordinal)
                .OrderBy(group => group.Key, StringComparer.Ordinal)
                .Select(group =>
                {
                    var center = new Vector3(group.Average(point => point.position.x), group.Average(point => point.position.y), group.Average(point => point.position.z));
                    var anchor = group.OrderBy(point => (point.position - center).sqrMagnitude).First();
                    return new
                    {
                        name = group.Key,
                        marker = Coordinates(anchor.position),
                        pointBounds = new
                        {
                            min = new { x = group.Min(point => point.position.x), y = group.Min(point => point.position.y), z = group.Min(point => point.position.z) },
                            max = new { x = group.Max(point => point.position.x), y = group.Max(point => point.position.y), z = group.Max(point => point.position.z) }
                        },
                        spawnPoints = group.Select(point => DescribeSpawnPoint(point.source))
                    };
                }).ToList();

            var directory = Path.Combine(Path.GetDirectoryName(typeof(Plugin).Assembly.Location), "BossZones");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, $"{map}.json");
            var json = JsonSerializer.Serialize(new { map, zones, unassignedSpawnPoints }, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(path + ".tmp", json);
            File.Move(path + ".tmp", path, true);
            Plugin.LogSource.LogInfo($"Dumped {assigned.Count} assigned spawn points in {zones.Count} zones and {unassignedSpawnPoints.Count} unassigned spawn points to {path}");
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError($"Unable to dump boss zones: {ex}");
        }
    }

    private static object DescribeSpawnPoint(ISpawnPoint point)
    {
        var categories = point.Categories;
        var sides = point.Sides;
        return new
        {
            id = point.Id,
            position = Coordinates(point.Position),
            categories = categories.ToString(),
            categoryMask = (int)categories,
            sides = sides.ToString(),
            sideMask = (int)sides,
            infiltration = point.Infiltration,
            isSnipeZone = point.IsSnipeZone
        };
    }

    private static object Coordinates(Vector3 position)
    {
        return new { position.x, position.y, position.z };
    }

    private void OnEnable()
    {
        if (!AbpsConfig.ShowSpawnPoints.Value)
        {
            return;
        }

        // If DLSS or FSR are enabled, set a screen scale value
        if (Camera.main != null && Camera.main.pixelWidth > 0)
        {
            _screenScale = (float)Screen.width / Camera.main.pixelWidth;
        }

        foreach (var marker in LocationScene.GetAllObjectsAndWhenISayAllIActuallyMeanIt<SpawnPointMarker>())
        {
            if (marker != null && marker.gameObject.scene.isLoaded && marker.SpawnPoint != null)
            {
                IterateSpawnPoints(marker);
            }
        }
    }

    private void OnGUI()
    {
        if (Camera.main == null || _player == null || _player.CameraPosition == null)
        {
            return;
        }

        if (guiStyle is null)
        {
            CreateGuiStyle();
        }

        foreach (var spawnPoint in _spawnPointInfo)
        {
            var pos = spawnPoint.Position;
            var dist = Mathf.RoundToInt(
                (spawnPoint.Position - _player.CameraPosition.position).magnitude
            );

            if (spawnPoint.GUIContent.text.Length <= 0 || !(dist < 300f))
                continue;

            var screenPos = Camera.main!.WorldToScreenPoint(pos + (Vector3.up * 1.5f));

            // Skip points behind the camera.
            if (screenPos.z <= 0)
                continue;

            var guiSize = guiStyle.CalcSize(spawnPoint.GUIContent);
            spawnPoint.GUIRect.x = (screenPos.x * _screenScale) - (guiSize.x / 2);
            spawnPoint.GUIRect.y = Screen.height - ((screenPos.y * _screenScale) + guiSize.y);
            spawnPoint.GUIRect.size = guiSize;

            GUI.Box(spawnPoint.GUIRect, spawnPoint.GUIContent, guiStyle);
        }
    }

    private void OnDisable()
    {
        foreach (var point in _spawnPointInfo)
        {
            Destroy(point.Sphere.GetComponent<Renderer>().sharedMaterial);
            Destroy(point.Sphere);
        }

        _spawnPointInfo.Clear();
    }

    private void IterateSpawnPoints(SpawnPointMarker spawnPoint)
    {
        var spawnPointColor = spawnPoint.SpawnPoint.Sides.Contain(EPlayerSide.Savage) ? Color.red : Color.green;

        CreateSpawnPointInfo(spawnPoint.SpawnPoint, spawnPointColor);
    }

    private void CreateSpawnPointInfo(ISpawnPoint spawnPoint, Color color)
    {
        var sphere = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        sphere.GetComponent<Collider>().enabled = false;
        sphere.transform.position = spawnPoint.Position;
        sphere.transform.localScale = new Vector3(0.5f, 0.5f, 0.5f);

        var sphereRenderer = sphere.GetComponent<Renderer>();
        sphereRenderer.material.color = color;

        var infoText = GetPointInfoText(spawnPoint);

        var pointInfo = new SpawnPointInfo()
        {
            Position = spawnPoint.Position,
            Sphere = sphere,
            GUIContent = new GUIContent() { text = infoText },
            GUIRect = new Rect(),
        };

        _spawnPointInfo.Add(pointInfo);
    }

    private string GetPointInfoText(ISpawnPoint spawnPoint)
    {
        // Make sure we clear the string builder before trying to build a new point.
        _sb.Clear();

        var id = spawnPoint.Id;
        var botZoneName = spawnPoint.BotZoneName;
        var position = spawnPoint.Position;
        var rotation = spawnPoint.Rotation;
        var side = spawnPoint.Sides;
        var categories = spawnPoint.Categories;
        var infiltration = spawnPoint.Infiltration;
        var delayToCanSpawnSec = spawnPoint.DelayToCanSpawnSec;
        var corePointId = spawnPoint.CorePointId;
        var isSniper = spawnPoint.IsSnipeZone;

        if (id != null) AppendLabeledValue("Id", spawnPoint.Id, Color.gray, Color.green);
        if (botZoneName != null) AppendLabeledValue("BotZoneName", spawnPoint.BotZoneName, Color.gray, Color.green);
        if (position != null) AppendLabeledValue("Position", spawnPoint.Position.ToString(), Color.gray, Color.green);
        if (rotation != null) AppendLabeledValue("Rotation", spawnPoint.Rotation.ToString(), Color.gray, Color.green);
        AppendLabeledValue("Side", spawnPoint.Sides.ToString(), Color.gray, Color.green);
        AppendLabeledValue("Categories", spawnPoint.Categories.ToString(), Color.gray, Color.green);
        if (infiltration != null) AppendLabeledValue("Infiltration", spawnPoint.Infiltration.ToString(), Color.gray, Color.green);
        AppendLabeledValue("DelayToCanSpawnSec", spawnPoint.DelayToCanSpawnSec.ToString(), Color.gray, Color.green);
        AppendLabeledValue("CorePointId", spawnPoint.CorePointId.ToString(), Color.gray, Color.green);
        AppendLabeledValue("IsSniper", spawnPoint.IsSnipeZone.ToString(), Color.gray, Color.green);

        return _sb.ToString();
    }

    private void CreateGuiStyle()
    {
        guiStyle = new GUIStyle(GUI.skin.box)
        {
            alignment = TextAnchor.MiddleLeft,
            fontSize = 12,
            margin = new RectOffset(2, 2, 2, 2),
            richText = true,
        };
    }

    private void AppendLabeledValue(
        string label,
        string data,
        Color labelColor,
        Color dataColor,
        bool labelEnabled = true
    )
    {
        var labelColorString = GetColorString(labelColor);
        var dataColorString = GetColorString(dataColor);

        AppendLabeledValue(label, data, labelColorString, dataColorString, labelEnabled);
    }

    private void AppendLabeledValue(
        string label,
        string data,
        string labelColor,
        string dataColor,
        bool labelEnabled = true
    )
    {
        if (labelEnabled)
        {
            _sb.AppendFormat("<color={0}>{1}:</color>", labelColor, label);
        }

        _sb.AppendFormat(" <color={0}>{1}</color>\n", dataColor, data);
    }

    private static string GetColorString(Color color)
    {
        if (color == Color.black)
            return "black";
        if (color == Color.white)
            return "white";
        if (color == Color.yellow)
            return "yellow";
        if (color == Color.red)
            return "red";
        if (color == Color.green)
            return "green";
        if (color == Color.blue)
            return "blue";
        if (color == Color.cyan)
            return "cyan";
        if (color == Color.magenta)
            return "magenta";
        if (color == Color.gray)
            return "gray";
        if (color == Color.clear)
            return "clear";
        return "#" + ColorUtility.ToHtmlStringRGB(color);
    }

    private class SpawnPointInfo
    {
        public Vector3 Position;
        public GameObject Sphere;
        public GUIContent GUIContent;
        public Rect GUIRect;
    }
}