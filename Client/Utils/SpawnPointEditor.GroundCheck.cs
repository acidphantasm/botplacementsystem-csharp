using System;
using System.Collections.Generic;
using BotPlacementSystemClient.Patches;
using BotPlacementSystemClient.Spawning;
using EFT;
using EFT.Game.Spawning;
using UnityEngine;
using UnityEngine.AI;

namespace BotPlacementSystemClient.Utils;

internal enum GroundTestFilter
{
    All,
    HumanPmcs,
    AiPmcs,
    Scavs,
    Bosses,
    PathingFixesCandidates
}

[Flags]
internal enum GroundTestRoles
{
    None = 0,
    HumanPmc = 1,
    AiPmc = 2,
    Scav = 4,
    Boss = 8,
    Marksman = 16
}

public partial class SpawnPointEditor
{
    private const float GroundCheckSeconds = 1.5f;

    private readonly List<(SpawnPointAuthor.Point Point, GroundTestRoles Roles)> _run = [];
    private int _runIndex;
    private int _navMeshMisses;
    private bool _testingPathingFixes;
    private int _failedPaths;
    private GroundTestRoles _testedRoles;
    private Vector3? _returnPosition;
    private Vector2 _returnRotation;
    private SpawnPointAuthor.Point _testedPoint;
    private float _testStarted;
    private float _lastAirborne;
    private string _surface;
    private string _groundStatus;

    private void TestGround(Player player)
    {
        var point = SpawnPointAuthor.PendingPoint ?? SpawnPointAuthor.Selected;
        if (point == null)
        {
            _groundStatus = "Select or stage a spawn point to test.";
            return;
        }

        BeginGroundCheck(player, point, EligibleRoles(point, BossZonesWithPoints()));
    }

    private static HashSet<string> BossZonesWithPoints()
    {
        HashSet<string> zones = [];
        foreach (var point in SpawnPointAuthor.Points.Values)
        {
            var categories = point.ScavCategories ?? point.Categories;
            if (point.Zoned && categories.ContainBossCategory())
            {
                zones.Add(point.Zone);
            }
        }

        return zones;
    }

    private static GroundTestRoles EligibleRoles(SpawnPointAuthor.Point point, HashSet<string> bossZones)
    {
        var roles = GroundTestRoles.None;
        var categories = point.ScavCategories ?? point.Categories;
        var playerPoint = categories.ContainPlayerCategory();
        if (playerPoint && (point.Sides & EPlayerSideMask.Pmc) != 0 && SpawnPointAuthor.AllowsHumanSpawns(point.Id))
        {
            roles |= GroundTestRoles.HumanPmc;
        }

        var botPoint = categories.ContainBotCategory();
        var bossPoint = categories.ContainBossCategory();
        var backup = botPoint && !bossPoint && !point.SnipeZone;
        if (SpawnPointAuthor.AllowsBotSpawns(point.Id))
        {
            var waves = SpawnPointAuthor.OptionsFor(SpawnPointAuthor.ClusterFor(point.Id), point.Id).AllowWaves;
            if (point.PlayerEligible || waves && (playerPoint && point.Infiltration != null || backup))
            {
                roles |= GroundTestRoles.AiPmc;
            }
        }

        if (point.Zoned && botPoint)
        {
            roles |= point.SnipeZone ? GroundTestRoles.Marksman : GroundTestRoles.Scav;
        }

        if (point.Zoned && (bossPoint || !bossZones.Contains(point.Zone)))
        {
            roles |= GroundTestRoles.Boss;
        }

        return roles;
    }

    private void StartGroundRun(Player player)
    {
        var filter = AbpsConfig.GroundTestRoles.Value;
        _testingPathingFixes = filter == GroundTestFilter.PathingFixesCandidates;
        _failedPaths = 0;
        var required = filter switch
        {
            GroundTestFilter.HumanPmcs => GroundTestRoles.HumanPmc,
            GroundTestFilter.AiPmcs => GroundTestRoles.AiPmc,
            GroundTestFilter.Scavs => GroundTestRoles.Scav | GroundTestRoles.Marksman,
            GroundTestFilter.Bosses => GroundTestRoles.Boss,
            _ => GroundTestRoles.None
        };

        var bossZones = BossZonesWithPoints();
        foreach (var point in SpawnPointAuthor.Points.Values)
        {
            if (_testingPathingFixes && BossSpawnScenarioInitPatch.PathingFixesCandidates?.Contains(point.Id.ToString()) != true)
            {
                continue;
            }

            var roles = EligibleRoles(point, bossZones);
            if (roles != GroundTestRoles.None && (required == GroundTestRoles.None || (roles & required) != 0))
            {
                _run.Add((point, roles));
            }
        }

        if (_run.Count == 0)
        {
            _groundStatus = $"No eligible points for {filter}.";
            return;
        }

        if (_testedPoint != null)
        {
            FinishGroundCheck("Interrupted by grounding run.");
        }
        
        _returnPosition = player.Position;
        _returnRotation = player.Rotation;
        _runIndex = 0;
        _navMeshMisses = 0;
        Plugin.DebugLog?.LogInfo($"Grounding run | Map={Utility.CurrentLocation} | Filter={filter} | Points={_run.Count}");
        NextGroundPoint(player);
    }

    private void NextGroundPoint(Player player)
    {
        if (_runIndex == _run.Count)
        {
            _groundStatus = $"Grounding run complete: {_runIndex} points tested. AI NavMesh misses: {_navMeshMisses}.";
            if (_testingPathingFixes)
            {
                _groundStatus += $" Pathing Fixes path failures: {_failedPaths}.";
            }

            Plugin.DebugLog?.LogInfo(_groundStatus);
            _run.Clear();
            ReturnFromTest(player);
            return;
        }

        var entry = _run[_runIndex++];
        if (_testingPathingFixes && !PathingFixesPlacement.TestPoint(entry.Point.Id.ToString(), entry.Point.Position, "grounding run"))
        {
            _failedPaths++;
        }

        BeginGroundCheck(player, entry.Point, entry.Roles);
        _groundStatus = $"{_runIndex}/{_run.Count} · {entry.Roles} · {_groundStatus}";
    }

    private void BeginGroundCheck(Player player, SpawnPointAuthor.Point point, GroundTestRoles roles)
    {
        _testedRoles = roles;
        if (!_returnPosition.HasValue)
        {
            _returnPosition = player.Position;
            _returnRotation = player.Rotation;
        }

        _surface = "No ground collider detected within 3 m below the point.";
        if (Physics.Raycast(point.Position + Vector3.up * 0.5f, Vector3.down, out var hit, 3.5f, player.MovementContext.GroundMask, QueryTriggerInteraction.Ignore))
        {
            var offset = point.Position.y - hit.point.y;
            _surface = $"Point {Mathf.Abs(offset):0.00} m {(offset >= 0f ? "above" : "below")} collider · slope {Vector3.Angle(hit.normal, Vector3.up):0}°.";
        }

        PlaceForGroundTest(player, point.Position, new Vector2(point.Facing, 0f));
        _testedPoint = point;
        _testStarted = Time.time;
        _lastAirborne = _testStarted;
        _groundStatus = $"Ground check: stand still for {GroundCheckSeconds} s. {_surface}";
    }

    private static void PlaceForGroundTest(Player player, Vector3 position, Vector2 rotation)
    {
        var controller = player.CharacterController;
        var wasEnabled = controller.isEnabled;
        try
        {
            // Raid entry places the player before enabling the movement controller.
            controller.isEnabled = false;
            player.Teleport(position);
            player.Rotation = rotation;
            player.MovementContext.CachedRotation = rotation;
            player.MovementContext.IsGrounded = false;
            player.MovementContext.FreefallTime = 0f;
        }
        finally
        {
            controller.isEnabled = wasEnabled;
        }
    }

    private void ObserveGround(Player player)
    {
        if (_testedPoint == null)
        {
            return;
        }

        var elapsed = Time.time - _testStarted;
        var delta = player.Position - _testedPoint.Position;
        if (delta.y < -3f)
        {
            CheckLandingNavMesh(player);
            FinishGroundCheck($"Dropped {Mathf.Abs(delta.y):0.0} m.");
            
            if (_run.Count > 0)
            {
                NextGroundPoint(player);
            }
            else
            {
                ReturnFromTest(player);
            }
            
            return;
        }

        if (elapsed < 0.2f)
        {
            return;
        }
        
        if (!player.MovementContext.IsGrounded && !player.CharacterController.isGrounded)
        {
            _lastAirborne = Time.time;
        }
        
        if (elapsed < GroundCheckSeconds)
        {
            return;
        }

        var horizontal = new Vector2(delta.x, delta.z).magnitude;
        var result = Time.time - _lastAirborne >= 0.75f ? "Player grounded" : "Stable player grounding unconfirmed";
        if (Time.time - _lastAirborne >= 0.75f && delta.y < -0.5f)
        {
            result = "Player landed below the spawn point";
        }

        CheckLandingNavMesh(player);
        FinishGroundCheck($"{result} after {GroundCheckSeconds} s · vertical change {delta.y:+0.00;-0.00;0.00} m · horizontal drift {horizontal:0.00} m.");
        
        if (_run.Count > 0)
        {
            NextGroundPoint(player);
        }
    }

    private void CheckLandingNavMesh(Player player)
    {
        if (!(_testingPathingFixes && _run.Count > 0) && (_testedRoles & ~GroundTestRoles.HumanPmc) == GroundTestRoles.None)
        {
            return;
        }

        var landing = player.Position;
        if (PathingFixesPlacement.SampleEditorPosition(landing, 0.4f, out var hit))
        {
            var horizontalOffset = new Vector2(hit.position.x - landing.x, hit.position.z - landing.z);
            if (horizontalOffset.sqrMagnitude <= 0.1f * 0.1f)
            {
                _surface += " AI NavMesh found at landing.";
                return;
            }
        }

        _surface += " No AI NavMesh at landing.";
        if (_run.Count > 0)
        {
            _navMeshMisses++;
        }
        
        Plugin.DebugLog?.LogWarning($"Ground check NavMesh miss | Map={Utility.CurrentLocation} | Point={_testedPoint.Id} | Eligible={_testedRoles} | Spawn={_testedPoint.Position} | Landing={landing}");
    }

    private void FinishGroundCheck(string result)
    {
        _groundStatus = $"{_testedPoint.Id.ToString()[..8]}: {result} {_surface}";
        Plugin.DebugLog?.LogInfo($"Ground check {_testedPoint.Id} | Map={Utility.CurrentLocation} | Eligible={_testedRoles} | Position={_testedPoint.Position}: {result} {_surface}");
        _testedPoint = null;
    }

    private void ReturnFromTest(Player player)
    {
        if (!_returnPosition.HasValue)
        {
            return;
        }
        
        if (_testedPoint != null)
        {
            FinishGroundCheck("Returned before the check finished.");
        }

        if (_run.Count > 0)
        {
            _groundStatus = $"Grounding run canceled at point {_runIndex} of {_run.Count}.";
            Plugin.DebugLog?.LogInfo(_groundStatus);
            _run.Clear();
        }

        PlaceForGroundTest(player, _returnPosition.Value, _returnRotation);
        _returnPosition = null;
    }
}
