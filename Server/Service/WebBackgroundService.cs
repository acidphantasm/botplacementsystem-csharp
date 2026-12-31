using BotPlacementSystemServer.Globals;
using SPTarkov.Common.Models.Logging;
using SPTarkov.DI.Annotations;
using SPTarkov.Server.Core.DI;

namespace BotPlacementSystemServer.Service;

[Injectable(InjectionType.Singleton, TypePriority = OnLoadOrder.Preload + 2)]
public class WebBackgroundService(ISptLogger<WebBackgroundService> logger) : IOnLoad
{
    private static readonly string[] ImageExtensions = [".jpg", ".jpeg", ".png", ".webp", ".avif"];
    private bool _initialized;

    public string? ImageUrl
    {
        get; private set;
    }

    public Task OnLoadAsync(CancellationToken cancellationToken)
    {
        if (_initialized)
        {
            return Task.CompletedTask;
        }
        _initialized = true;

        var directory = Path.Combine(ModConfig.ModPath, "wwwroot", "images");
        try
        {
            if (!Directory.Exists(directory))
            {
                return Task.CompletedTask;
            }

            var images = Directory.EnumerateFiles(directory)
                .Where(path => ImageExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase))
                .ToArray();
            
            if (images.Length > 0)
            {
                var name = Path.GetFileName(images[Random.Shared.Next(images.Length)]);
                ImageUrl = $"/acidphantasm-botplacementsystem/images/{Uri.EscapeDataString(name)}";
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.Warning($"Unable to select a web background image: {ex.Message}");
        }

        return Task.CompletedTask;
    }
}
