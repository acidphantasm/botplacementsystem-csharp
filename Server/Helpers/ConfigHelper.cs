using System.Text.Json;
using System.Text.Json.Nodes;

namespace BotPlacementSystemServer.Helpers;

public static class ConfigHelper
{
    public static JsonObject ParseConfig(string json)
    {
        var options = new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true
        };
        return JsonNode.Parse(json, documentOptions: options) as JsonObject ?? throw new JsonException("Expected a configuration object.");
    }

    public static void ApplyMissingDefaults(JsonObject saved, JsonObject defaults)
    {
        foreach (var (name, defaultValue) in defaults)
        {
            if (defaultValue == null)
            {
                continue;
            }

            if (saved[name] is not { } value || !HasCompatibleType(value, defaultValue))
            {
                saved[name] = defaultValue.DeepClone();
                continue;
            }

            if (value is JsonObject savedSection && defaultValue is JsonObject defaultSection)
            {
                ApplyMissingDefaults(savedSection, defaultSection);
            }
        }
    }

    private static bool HasCompatibleType(JsonNode value, JsonNode defaultValue)
    {
        var kind = value.GetValueKind();
        return defaultValue.GetValueKind() switch
        {
            JsonValueKind.True or JsonValueKind.False => kind is JsonValueKind.True or JsonValueKind.False,
            _ => kind == defaultValue.GetValueKind()
        };
    }
}
