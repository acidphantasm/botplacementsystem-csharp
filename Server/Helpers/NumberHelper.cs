namespace BotPlacementSystemServer.Helpers;

internal static class NumberHelper
{
    public static bool Approximately(double left, double right)
    {
        return Math.Abs(left - right) <= 0.001d;
    }
}
