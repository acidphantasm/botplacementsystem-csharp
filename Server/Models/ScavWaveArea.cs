using System;

namespace BotPlacementSystemServer.Models;

public sealed record ScavWaveArea(bool Enabled, int OuterZoneCap, double CenterX, double CenterZ, double LengthRadius, double WidthRadius, double Rotation)
{
    public static bool IsSingleZoneMap(string map)
    {
        return map is "factory4_day" or "factory4_night" or "factory_event" or "sandbox" or "sandbox_high";
    }

    public bool Contains(double x, double z)
    {
        var radians = Rotation * Math.PI / 180;
        var offsetX = x - CenterX;
        var offsetZ = z - CenterZ;
        var length = (offsetX * Math.Cos(radians) + offsetZ * Math.Sin(radians)) / LengthRadius;
        var width = (offsetZ * Math.Cos(radians) - offsetX * Math.Sin(radians)) / WidthRadius;
        return length * length + width * width <= 1;
    }
}
