using BotPlacementSystemServer.Globals;
using BotPlacementSystemServer.Models;

namespace BotPlacementSystemServer.Helpers;

public static class ScavWaveAreaDefaults
{
    public static ScavWaveArea ForMap(string map)
    {
        if (ModConfig.DefaultScavWaveAreas.TryGetValue(map, out var configuredArea))
        {
            return configuredArea;
        }

        var points = ModConfig.PmcSpawnPoints[map].Concat(ModConfig.BossZones[map].SpawnPoints.Where(point => point.HumanOnly)).ToList();
        if (points.Count == 0)
        {
            points.AddRange(ModConfig.BossZones[map].SpawnPoints);
        }
        if (points.Count == 0)
        {
            return new ScavWaveArea(false, 1, 0, 0, 50, 25, 0);
        }

        var centerX = (points.Min(point => point.Position.X) + points.Max(point => point.Position.X)) / 2;
        var centerZ = (points.Min(point => point.Position.Z) + points.Max(point => point.Position.Z)) / 2;
        var meanX = points.Average(point => point.Position.X);
        var meanZ = points.Average(point => point.Position.Z);
        double varianceDifference = 0;
        double covariance = 0;
        foreach (var point in points)
        {
            var x = point.Position.X - meanX;
            var z = point.Position.Z - meanZ;
            varianceDifference += x * x - z * z;
            covariance += x * z;
        }

        var angle = Math.Atan2(2 * covariance, varianceDifference) / 2;
        double lengthExtent = 0;
        double widthExtent = 0;
        foreach (var point in points)
        {
            var x = point.Position.X - centerX;
            var z = point.Position.Z - centerZ;
            lengthExtent = Math.Max(lengthExtent, Math.Abs(x * Math.Cos(angle) + z * Math.Sin(angle)));
            widthExtent = Math.Max(widthExtent, Math.Abs(z * Math.Cos(angle) - x * Math.Sin(angle)));
        }

        return new ScavWaveArea(false, 1, Math.Round(centerX, 2), Math.Round(centerZ, 2), Math.Max(1, Math.Round(lengthExtent * 0.55)), Math.Max(1, Math.Round(widthExtent * 0.55)), Math.Round(angle * 180 / Math.PI));
    }
}
