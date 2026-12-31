#nullable enable annotations

using System;
using System.Collections.Generic;
using System.Numerics;

namespace BotPlacementSystemServer.Helpers;

public record InfiltrationPoint(double X, double Y, double Z, string Infiltration);

internal static class PmcPositionPlanner
{
    public static string FindInfiltration(IEnumerable<InfiltrationPoint> points, float x, float y, float z)
    {
        var nearestDistance = double.PositiveInfinity;
        var infiltration = "start";
        foreach (var point in points)
        {
            var distance = Math.Pow(point.X - x, 2) + Math.Pow(point.Y - y, 2) + Math.Pow(point.Z - z, 2);
            if (distance < nearestDistance)
            {
                nearestDistance = distance;
                infiltration = point.Infiltration ?? "start";
            }
        }
        
        return infiltration;
    }

    public const float GroupDistance = 20f;

    public static bool IsStartingPoint(int categories, int sides, string? infiltration)
    {
        const int player = 1, pmc = 3;
        
        return categories == player && (sides & pmc) == pmc && !string.IsNullOrWhiteSpace(infiltration);
    }

    public static List<int> Plan(Vector3[] points, int requested, float distance, out bool capacityProven, Func<int, int, bool>? conflict = null, Func<int, int, bool>? approved = null)
    {
        capacityProven = true;
        if (requested <= 0 || points.Length == 0)
        {
            return [];
        }

        var target = Math.Min(requested, points.Length);
        if (target == 1)
        {
            return [0];
        }

        var spacing = distance * distance;
        bool Compatible(int first, int second, float squaredDistance)
        {
            return conflict?.Invoke(first, second) != true && (squaredDistance >= spacing || approved?.Invoke(first, second) == true);
        }

        List<int> best = [];
        var bestSpread = 0f;
        var upper = 0f;
        for (var start = 0; start < Math.Min(24, points.Length); start++)
        {
            List<int> plan = [start];
            var nearest = new float[points.Length];
            for (var index = 0; index < points.Length; index++)
            {
                nearest[index] = Vector3.DistanceSquared(points[index], points[start]);
                upper = Math.Max(upper, nearest[index]);
            }
            for (var index = 0; index < points.Length; index++)
            {
                if (!Compatible(start, index, nearest[index]))
                {
                    nearest[index] = -1;
                }
            }
            nearest[start] = -1;

            var spread = float.MaxValue;
            while (plan.Count < target)
            {
                var next = 0;
                for (var index = 1; index < nearest.Length; index++)
                {
                    if (nearest[index] > nearest[next])
                    {
                        next = index;
                    }
                }
                if (nearest[next] < 0)
                {
                    break;
                }
                spread = Math.Min(spread, nearest[next]);
                plan.Add(next);
                for (var i = 0; i < nearest.Length; i++)
                {
                    var squaredDistance = Vector3.DistanceSquared(points[i], points[next]);
                    nearest[i] = Compatible(next, i, squaredDistance) ? Math.Min(nearest[i], squaredDistance) : -1;
                }
                nearest[next] = -1;
            }

            if (plan.Count <= best.Count && (plan.Count != best.Count || !(spread > bestSpread)))
            {
                continue;
            }

            best = plan;
            bestSpread = spread;
        }

        var budget = 150000;
        List<int> chosen = [];
        void Search(List<int> remaining, float minimum, int goal, ref List<int> result)
        {
            for (var i = 0; i < remaining.Count && result.Count < goal && budget > 0; i++)
            {
                if (chosen.Count + remaining.Count - i <= result.Count)
                {
                    break;
                }

                var index = remaining[i];
                chosen.Add(index);
                if (chosen.Count > result.Count)
                {
                    result = new List<int>(chosen);
                }

                if (result.Count < goal)
                {
                    List<int> compatible = [];

                    for (var j = i + 1; j < remaining.Count && --budget > 0; j++)
                    {
                        var squaredDistance = Vector3.DistanceSquared(points[index], points[remaining[j]]);
                        if (squaredDistance >= minimum && Compatible(index, remaining[j], squaredDistance))
                        {
                            compatible.Add(remaining[j]);
                        }
                    }

                    Search(compatible, minimum, goal, ref result);
                }
                chosen.RemoveAt(chosen.Count - 1);
            }
        }

        List<int> indices = [];
        for (var index = 0; index < points.Length; index++)
        {
            indices.Add(index);
        }

        if (best.Count < target)
        {
            Search(indices, 0, target, ref best);
            capacityProven = best.Count == target || budget > 0;
        }

        if (best.Count < 2)
        {
            return best;
        }

        bestSpread = float.MaxValue;
        for (var first = 0; first < best.Count; first++)
        {
            for (var second = first + 1; second < best.Count; second++)
            {
                bestSpread = Math.Min(bestSpread, Vector3.DistanceSquared(points[best[first]], points[best[second]]));
            }
        }
        upper *= 4;
        for (var i = 0; i < 12 && budget > 0 && upper > bestSpread; i++)
        {
            var midpoint = (upper + bestSpread) / 2;
            List<int> wider = [];
            Search(indices, midpoint, best.Count, ref wider);
            if (wider.Count == best.Count)
            {
                best = wider;
                bestSpread = midpoint;
            }
            else
            {
                upper = midpoint;
            }
        }
        return best;
    }
}
