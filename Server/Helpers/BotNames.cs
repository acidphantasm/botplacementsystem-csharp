using BotPlacementSystemServer.Globals;

namespace BotPlacementSystemServer.Helpers;

public record BotRoleDefinition([property: System.Text.Json.Serialization.JsonPropertyName("name")] string Name, [property: System.Text.Json.Serialization.JsonPropertyName("policy")] string Policy);

public static class BotNames
{
    public static bool CanManage(string? role)
    {
        return role != null && ModConfig.BotRoleNames.GetValueOrDefault(role)?.Policy == "manage";
    }

    public static bool IsBlocked(string? role)
    {
        return role != null && ModConfig.BotRoleNames.GetValueOrDefault(role)?.Policy == "block";
    }

    public static bool IsIgnored(string? role)
    {
        return role != null && !CanManage(role) && !IsBlocked(role);
    }

    public static string DisplayName(string? role)
    {
        return role == null ? "" : ModConfig.BotRoleNames.GetValueOrDefault(role)?.Name ?? role;
    }
}
