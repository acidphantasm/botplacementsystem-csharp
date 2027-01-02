using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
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

    private readonly List<SpawnPointInfo> _spawnPointInfo = [];
    private readonly RaidTriggerCatalog _triggers = new();

    private readonly StringBuilder _sb = new();
    private GUIStyle _guiStyle;
    private float _screenScale = 1.0f;


    private static Player Player
    {
        get => Singleton<GameWorld>.Instance.MainPlayer;
    }

    public void DumpBossZones()
    {
        try
        {
            var map = Utility.CurrentLocation;
            List<ISpawnPoint> spawnPoints = [.. SpawnPointsCollection.CreateFromScene()];
            List<(string Name, ISpawnPoint Point)> assignments = [];
            foreach (var point in spawnPoints)
            {
                if (point != null)
                {
                    assignments.Add((point.BotZoneName, point));
                }
            }
            var sceneZones = new Dictionary<string, bool>(StringComparer.Ordinal);
            foreach (var zone in LocationScene.GetAllObjectsAndWhenISayAllIActuallyMeanIt<BotZone>())
            {
                if (zone == null || !zone.gameObject.scene.isLoaded)
                {
                    continue;
                }

                if (!string.IsNullOrWhiteSpace(zone.NameZone))
                {
                    sceneZones[zone.NameZone] = zone.SnipeZone || sceneZones.GetValueOrDefault(zone.NameZone);
                }

                if (zone.SpawnPoints == null)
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

            var seen = new HashSet<(string Zone, string Id, Vector3 Position)>();
            var assigned = new HashSet<(string Id, Vector3 Position)>();
            List<(string Zone, ISpawnPoint Point)> points = [];
            foreach (var (zone, point) in assignments)
            {
                var position = point.Position;
                if (!float.IsFinite(position.x) || !float.IsFinite(position.y) || !float.IsFinite(position.z))
                {
                    continue;
                }

                if (!seen.Add((zone, point.Id, position)))
                {
                    continue;
                }

                points.Add((zone, point));
                if (!string.IsNullOrWhiteSpace(zone))
                {
                    assigned.Add((point.Id, position));
                }
            }
            points.Sort((first, second) =>
            {
                var byId = string.CompareOrdinal(first.Point.Id, second.Point.Id);
                var a = first.Point.Position;
                var b = second.Point.Position;
                return byId != 0 ? byId : (a.x, a.y, a.z).CompareTo((b.x, b.y, b.z));
            });
            
            if (points.Count == 0)
            {
                Plugin.DebugLog?.LogWarning($"No spawn points found on {map}.");
            }

            List<object> allSpawnPoints = [];
            var zonePoints = new SortedDictionary<string, List<Vector3>>(StringComparer.Ordinal);
            foreach (var name in sceneZones.Keys)
            {
                zonePoints.Add(name, []);
            }

            foreach (var (zone, point) in points)
            {
                if (string.IsNullOrWhiteSpace(zone))
                {
                    if (assigned.Contains((point.Id, point.Position)))
                    {
                        continue;
                    }
                }
                else
                {
                    if (!zonePoints.TryGetValue(zone, out var positions))
                    {
                        zonePoints[zone] = positions = [];
                    }

                    positions.Add(point.Position);
                }
                allSpawnPoints.Add(DescribeSpawnPoint(point, zone));
            }

            List<object> zones = [];
            foreach (var (name, positions) in zonePoints)
            {
                zones.Add(DescribeZone(name, sceneZones.TryGetValue(name, out var sniper) ? sniper : null, positions));
            }

            var directory = Path.Combine(Path.GetDirectoryName(typeof(Plugin).Assembly.Location), "BossZones");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, $"{map}.json");
            var triggers = _triggers.Collect(Singleton<GameWorld>.Instance);
            var json = JsonSerializer.Serialize(new
            {
                map,
                zones,
                spawnPoints = allSpawnPoints,
                triggers
            }, new JsonSerializerOptions { WriteIndented = true });
            
            File.WriteAllText(path + ".tmp", json);
            File.Move(path + ".tmp", path, true);
            Plugin.DebugLog?.LogInfo($"Dumped {zones.Count} zones, {allSpawnPoints.Count} spawn points and {triggers.Count} triggers to {path}");
        }
        catch (Exception ex)
        {
            Plugin.LogSource.LogError($"Unable to dump boss zones: {ex}");
        }
    }

    private static object DescribeZone(string name, bool? isSnipeZone, List<Vector3> positions)
    {
        object marker = null;
        object pointBounds = null;
        if (positions.Count > 0)
        {
            double sumX = 0, sumY = 0, sumZ = 0;
            var minimum = positions[0];
            var maximum = positions[0];
            foreach (var position in positions)
            {
                sumX += position.x;
                sumY += position.y;
                sumZ += position.z;
                minimum = Vector3.Min(minimum, position);
                maximum = Vector3.Max(maximum, position);
            }
            
            var center = new Vector3((float)(sumX / positions.Count), (float)(sumY / positions.Count), (float)(sumZ / positions.Count));
            var nearest = float.PositiveInfinity;
            foreach (var position in positions)
            {
                var distance = (position - center).sqrMagnitude;
                if (distance < nearest)
                {
                    nearest = distance;
                    marker = Coordinates(position);
                }
            }
            
            pointBounds = new
            {
                min = Coordinates(minimum),
                max = Coordinates(maximum)
            };
        }
        return new
        {
            name,
            isSnipeZone,
            marker,
            pointBounds
        };
    }

    public void ListenForTriggers()
    {
        _triggers.Listen();
    }

    private void OnDestroy()
    {
        _triggers.Stop();
    }

    private static object DescribeSpawnPoint(ISpawnPoint point, string zone)
    {
        var categories = point.Categories;
        var sides = point.Sides;
        return new
        {
            id = point.Id,
            cluster = Patches.BossSpawnScenarioInitPatch.GetSpawnPointCluster(point.Id),
            isStartingPoint = SpawnPointAuthor.IsStartingPoint(point.Id),
            corePointId = point.CorePointId,
            botZoneName = string.IsNullOrWhiteSpace(zone) ? null : zone,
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
        return new
        {
            position.x,
            position.y,
            position.z
        };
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
        if (Camera.main == null || Player == null || Player.CameraPosition == null)
        {
            return;
        }

        if (_guiStyle is null)
        {
            CreateGuiStyle();
        }

        foreach (var spawnPoint in _spawnPointInfo)
        {
            var pos = spawnPoint.Position;
            var dist = Mathf.RoundToInt(
                (spawnPoint.Position - Player.CameraPosition.position).magnitude
            );

            if (spawnPoint.GUIContent.text.Length <= 0 || !(dist < 300f))
            {
                continue;
            }

            var screenPos = Camera.main!.WorldToScreenPoint(pos + (Vector3.up * 1.5f));

            // Skip points behind the camera.
            if (screenPos.z <= 0)
            {
                continue;
            }

            var guiSize = _guiStyle.CalcSize(spawnPoint.GUIContent);
            spawnPoint.GUIRect.x = (screenPos.x * _screenScale) - (guiSize.x / 2);
            spawnPoint.GUIRect.y = Screen.height - ((screenPos.y * _screenScale) + guiSize.y);
            spawnPoint.GUIRect.size = guiSize;

            GUI.Box(spawnPoint.GUIRect, spawnPoint.GUIContent, _guiStyle);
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

        if (id != null)
        {
            AppendLabeledValue("Id", spawnPoint.Id, Color.gray, Color.green);
        }

        var cluster = Patches.BossSpawnScenarioInitPatch.GetSpawnPointCluster(id);
        if (cluster != null)
        {
            AppendLabeledValue("Cluster", cluster, Color.gray, Color.green);
        }

        if (botZoneName != null)
        {
            AppendLabeledValue("BotZoneName", spawnPoint.BotZoneName, Color.gray, Color.green);
        }

        AppendLabeledValue("Position", spawnPoint.Position.ToString(), Color.gray, Color.green);
        AppendLabeledValue("Rotation", spawnPoint.Rotation.ToString(), Color.gray, Color.green);
        AppendLabeledValue("Side", spawnPoint.Sides.ToString(), Color.gray, Color.green);
        AppendLabeledValue("Categories", spawnPoint.Categories.ToString(), Color.gray, Color.green);
        if (infiltration != null)
        {
            AppendLabeledValue("Infiltration", spawnPoint.Infiltration.ToString(), Color.gray, Color.green);
        }

        AppendLabeledValue("DelayToCanSpawnSec", spawnPoint.DelayToCanSpawnSec.ToString(), Color.gray, Color.green);
        AppendLabeledValue("CorePointId", spawnPoint.CorePointId.ToString(), Color.gray, Color.green);
        AppendLabeledValue("IsSniper", spawnPoint.IsSnipeZone.ToString(), Color.gray, Color.green);

        return _sb.ToString();
    }

    private void CreateGuiStyle()
    {
        _guiStyle = new GUIStyle(GUI.skin.box)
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
        {
            return "black";
        }

        if (color == Color.white)
        {
            return "white";
        }

        if (color == Color.yellow)
        {
            return "yellow";
        }

        if (color == Color.red)
        {
            return "red";
        }

        if (color == Color.green)
        {
            return "green";
        }

        if (color == Color.blue)
        {
            return "blue";
        }

        if (color == Color.cyan)
        {
            return "cyan";
        }

        if (color == Color.magenta)
        {
            return "magenta";
        }

        if (color == Color.gray)
        {
            return "gray";
        }

        if (color == Color.clear)
        {
            return "clear";
        }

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
