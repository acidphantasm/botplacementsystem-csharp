using System.Text.Json;

namespace BotPlacementSystemServer.Helpers;

public static class ConfigHelper
{
    public static bool IsJsonOutdated(string rawJson, string rawDefaultJson)
    {
        var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip };
        using var defaults = JsonDocument.Parse(rawDefaultJson, options);
        try
        {
            using var config = JsonDocument.Parse(rawJson, options);
            return !MatchesDefaults(config.RootElement, defaults.RootElement);
        }
        catch (JsonException)
        {
            return true;
        }
    }

    private static bool MatchesDefaults(JsonElement value, JsonElement expected)
    {
        if (expected.ValueKind is JsonValueKind.True or JsonValueKind.False)
        {
            return value.ValueKind is JsonValueKind.True or JsonValueKind.False;
        }
        if (value.ValueKind != expected.ValueKind)
        {
            return false;
        }

        if (expected.ValueKind != JsonValueKind.Object)
        {
            return true;
        }

        if (!expected.EnumerateObject().Any())
        {
            return true;
        }

        return expected.EnumerateObject().All(property => (value.TryGetProperty(property.Name, out var child) ? MatchesDefaults(child, property.Value) : property.Name is "HotzoneSelections" or "ScavWaveAreas" or "ScavSpacingByMap" or "ScavWavesByMap"))
                    && value.EnumerateObject().All(property => expected.TryGetProperty(property.Name, out _));
    }
}