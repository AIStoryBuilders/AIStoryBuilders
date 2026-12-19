using AIStoryBuildersV2.Shared.Media;
using AIStoryBuildersV2.Shared.Models;
using AIStoryBuildersV2.Shared.Stories;

namespace AIStoryBuildersV2.Shared.Components.StoryMedia;

public static class EntityThumbs
{
    /// <summary>The index for the character, location and timeline lists, or null when they should look as they do without media.</summary>
    public static async Task<MediaIndex?> LoadAsync(MediaIndexService service, IMediaSettingsService settings, LogService log, Story story)
    {
        try
        {
            var can = await settings.GetCapabilitiesAsync();
            if (!can.Images) return null;
            return await service.ReconcileAsync(story);
        }
        catch (Exception ex)
        {
            log.WriteToLog($"Media: {ex.GetType().Name}: {ex.Message}");
            return null;
        }
    }
}
