namespace AIStoryBuildersV2.Shared.Media;

/// <summary>Companies a user can give a media key for. Stored by name, so only append.</summary>
public enum MediaProvider { GoogleAI, OpenAI, ElevenLabs, Fake }

public enum MediaFeature { Image, Speech, Motion, LipSync }

/// <param name="Provider">A <see cref="MediaProvider"/> name; null means the feature is off.</param>
public sealed record MediaFeatureChoice(string? Provider, string? Model)
{
    public static readonly MediaFeatureChoice Off = new(null, null);

    [System.Text.Json.Serialization.JsonIgnore]
    public MediaProvider? ProviderValue => Enum.TryParse<MediaProvider>(Provider, ignoreCase: true, out var p) && Enum.IsDefined(p) ? p : null;
}

/// <summary>What the host stores. Keys are kept per provider, so one Google key serves three features (SM11).</summary>
public sealed record StoredMediaSettings(int Version, MediaFeatureChoice Image, MediaFeatureChoice Speech, MediaFeatureChoice Motion,
                                         IReadOnlyDictionary<string, string> Keys, MediaFeatureChoice? LipSync = null)
{
    public static StoredMediaSettings Default => new(1, MediaFeatureChoice.Off, MediaFeatureChoice.Off, MediaFeatureChoice.Off, new Dictionary<string, string>());

    public MediaFeatureChoice Choice(MediaFeature feature) => feature switch
    {
        MediaFeature.Image => Image,
        MediaFeature.Speech => Speech,
        MediaFeature.LipSync => LipSync ?? MediaFeatureChoice.Off,
        _ => Motion,
    };

    public StoredMediaSettings With(MediaFeature feature, MediaFeatureChoice choice) => feature switch
    {
        MediaFeature.Image => this with { Image = choice },
        MediaFeature.Speech => this with { Speech = choice },
        MediaFeature.LipSync => this with { LipSync = choice },
        _ => this with { Motion = choice },
    };

    public string? KeyOf(MediaProvider provider) => Keys.TryGetValue(provider.ToString(), out var k) && !string.IsNullOrWhiteSpace(k) ? k : null;

    /// <summary>Never prints keys.</summary>
    public override string ToString() => nameof(StoredMediaSettings);
}

/// <summary>Host storage: Preferences and SecureStorage on MAUI, <c>asb2:media-settings</c> in the browser (SM12).</summary>
public interface IMediaSettingsStore
{
    Task<StoredMediaSettings> LoadAsync();
    Task SaveAsync(StoredMediaSettings settings);
}

/// <summary>What the user can do right now. Carries no keys.</summary>
/// <param name="LipSync">Mouths in motion clips can be matched to the recording.</param>
public sealed record MediaCapabilities(bool Images, bool Speech, bool Motion, bool LipSync = false)
{
    public static readonly MediaCapabilities None = new(false, false, false);
    public bool Any => Images || Speech;
    public bool Video => Images;
}

/// <param name="ConfiguredKeys">Which keys exist. Their values never reach the UI.</param>
public sealed record MediaSettingsView(MediaFeatureChoice Image, MediaFeatureChoice Speech, MediaFeatureChoice Motion,
                                       IReadOnlySet<MediaProvider> ConfiguredKeys, MediaFeatureChoice? LipSync = null)
{
    public MediaFeatureChoice Choice(MediaFeature feature) => feature switch
    {
        MediaFeature.Image => Image,
        MediaFeature.Speech => Speech,
        MediaFeature.LipSync => LipSync ?? MediaFeatureChoice.Off,
        _ => Motion,
    };
}

public interface IMediaSettingsService
{
    Task<MediaCapabilities> GetCapabilitiesAsync();
    Task<MediaSettingsView> GetAsync();
    Task SaveChoiceAsync(MediaFeature feature, MediaFeatureChoice choice);

    /// <summary>Saves the key and turns on every feature that is off and that this provider can do, except lip sync: it costs extra for clips that also work without.</summary>
    Task SaveKeyAsync(MediaProvider provider, string key);

    /// <returns>false when AI Settings holds no key for the same company.</returns>
    Task<bool> CopyChatKeyAsync(MediaProvider provider);

    /// <summary>Removes the key and turns off the features that use it.</summary>
    Task ClearKeyAsync(MediaProvider provider);

    /// <returns>null when the key works, otherwise an error message. Makes one free list call.</returns>
    Task<string?> CheckKeyAsync(MediaProvider provider, CancellationToken ct = default);
    Task ReloadAsync();
    event Action? Changed;
}
