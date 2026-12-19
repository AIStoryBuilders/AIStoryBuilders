using System.Text.Json;
using AIStoryBuildersV2.Shared.Knowledge.Persistence;
using AIStoryBuildersV2.Shared.Media;

namespace AIStoryBuildersV2.Services;

/// <summary>Media choices in Preferences; one key per provider in SecureStorage (DPAPI), like the chat key (D7).</summary>
public sealed class MauiMediaSettingsStore : IMediaSettingsStore
{
    const string ChoicesKey = "asb.media.choices";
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
        return stored with { Keys = keys };
    }

    public async Task SaveAsync(StoredMediaSettings settings)
    {
        // The choices are stored without the keys.
        Preferences.Default.Set(ChoicesKey, JsonSerializer.Serialize(settings with { Keys = new Dictionary<string, string>() }, KeyValueJson.Options));
        foreach (var provider in Enum.GetValues<MediaProvider>())
        {
            if (settings.KeyOf(provider) is { } key) await SecureStorage.Default.SetAsync(KeyName(provider), key);
            else SecureStorage.Default.Remove(KeyName(provider));
        }
    }
}
