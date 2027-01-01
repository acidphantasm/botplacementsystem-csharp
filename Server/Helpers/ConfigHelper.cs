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

    private static bool MatchesDefaults(JsonElement value, JsonElement expected, string section = "")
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

        foreach (var property in expected.EnumerateObject())
        {
            if (value.TryGetProperty(property.Name, out var child))
            {
                if (!MatchesDefaults(child, property.Value, property.Name))
                {
                    return false;
                }
            }
            else if (property.Name is not ("EndOfLine" or "EndOfLineMapLimit" or "EndOfLinePmcSpawnDistanceCheck" or "EndOfLineScavSpawnDistanceCheck" or "HotzoneSelections" or "ScavWaveAreas" or "ScavSpacingByMap" or "ScavWavesByMap"))
            {
                return false;
            }
        }

        foreach (var property in value.EnumerateObject())
        {
            if (section == "Waves" && property.NameEquals("Enable") && property.Value.ValueKind is JsonValueKind.True or JsonValueKind.False)
            {
                continue;
            }

            if (!expected.TryGetProperty(property.Name, out _))
            {
                return false;
            }
        }

        return true;
    }
}
