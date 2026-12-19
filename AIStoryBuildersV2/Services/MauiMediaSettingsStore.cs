using System.Text.Json;
using AIStoryBuildersV2.Shared.Knowledge.Persistence;
using AIStoryBuildersV2.Shared.Media;

namespace AIStoryBuildersV2.Services;

/// <summary>Media choices in Preferences; one key per provider in SecureStorage (DPAPI), like the chat key (D7).</summary>
public sealed class MauiMediaSettingsStore : IMediaSettingsStore
{
    const string ChoicesKey = "asb.media.choices";

    /// <summary>The keys as last read or written. A key that couldn't be read isn't here, so saving a choice never removes it.</summary>
    Dictionary<string, string> _known = [];

    static string KeyName(MediaProvider provider) => "asb.media.key." + provider;

    public async Task<StoredMediaSettings> LoadAsync()
    {
        var stored = MediaSettingsService.Parse(Preferences.Default.Get<string?>(ChoicesKey, null));
        var keys = new Dictionary<string, string>();
        foreach (var provider in Enum.GetValues<MediaProvider>())
        {
            try
            {
                if (await SecureStorage.Default.GetAsync(KeyName(provider)) is { Length: > 0 } key) keys[provider.ToString()] = key;
            }
            catch (Exception) { /* Secure storage can be unavailable; treat as no key. */ }
        }
        _known = new(keys);
        return stored with { Keys = keys };
    }

    public async Task SaveAsync(StoredMediaSettings settings)
    {
        // The choices are stored without the keys.
        Preferences.Default.Set(ChoicesKey, JsonSerializer.Serialize(settings with { Keys = new Dictionary<string, string>() }, KeyValueJson.Options));
        foreach (var provider in Enum.GetValues<MediaProvider>())
        {
            var name = provider.ToString();
            var (before, after) = (_known.GetValueOrDefault(name), settings.KeyOf(provider));
            if (before == after) continue;
            if (after is not null) await SecureStorage.Default.SetAsync(KeyName(provider), _known[name] = after);
            else { SecureStorage.Default.Remove(KeyName(provider)); _known.Remove(name); }
        }
    }
}
