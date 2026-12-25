using System.Text.Json;
using AIStoryBuildersV2.Shared.Knowledge.Persistence;
using AIStoryBuildersV2.Shared.Llm;
using AIStoryBuildersV2.Shared.Settings;
using AIStoryBuildersV2.Shared.Stories;

namespace AIStoryBuildersV2.Shared.Media;

/// <summary>Media keys and choices (Docs/Contracts.md, SM §6.2). They live apart from the chat settings, whose Save rebuilds its record (SM12).</summary>
public sealed class MediaSettingsService(IMediaSettingsStore store, ISettingsStore chatStore, IHostCapabilities host, MediaHttp http) : IMediaSettingsService
{
    StoredMediaSettings? _cached;

    public event Action? Changed;

    internal async Task<StoredMediaSettings> LoadAsync() => _cached ??= await store.LoadAsync();

    /// <summary>The provider, model and key of a feature, or null when it can't be used. The single gate for every media call (G2).</summary>
    internal async Task<(MediaProvider Provider, string Model, string Key)?> ResolveAsync(MediaFeature feature)
    {
        // A web page may not be allowed to download what lip sync made, and by then it is paid for.
        if (!host.SupportsMedia || (feature == MediaFeature.LipSync && host.IsBrowser)) return null;
        var s = await LoadAsync();
        var choice = s.Choice(feature);
        if (choice.ProviderValue is not { } provider || !MediaCatalog.Available().Contains(provider) || !MediaCatalog.Supports(provider, feature)) return null;
        var key = provider == MediaProvider.Fake ? "fake" : s.KeyOf(provider);
        if (key is null) return null;
        return (provider, string.IsNullOrWhiteSpace(choice.Model) ? MediaCatalog.DefaultModel(provider, feature)! : choice.Model, key);
    }

    public async Task<MediaCapabilities> GetCapabilitiesAsync()
    {
        var images = await ResolveAsync(MediaFeature.Image) is not null;
        var speech = await ResolveAsync(MediaFeature.Speech) is not null;
        var motion = images && await ResolveAsync(MediaFeature.Motion) is not null;
        return new(images, speech, motion, speech && motion && await ResolveAsync(MediaFeature.LipSync) is not null);
    }

    public async Task<MediaSettingsView> GetAsync()
    {
        var s = await LoadAsync();
        var keys = MediaCatalog.Available().Where(p => p == MediaProvider.Fake || s.KeyOf(p) is not null).ToHashSet();
        return new(s.Image, s.Speech, s.Motion, keys, s.LipSync);
    }

    public async Task SaveChoiceAsync(MediaFeature feature, MediaFeatureChoice choice) => await SaveAsync((await LoadAsync()).With(feature, choice));

    public async Task SaveKeyAsync(MediaProvider provider, string key)
    {
        var s = await LoadAsync();
        s = s with { Keys = new Dictionary<string, string>(s.Keys) { [provider.ToString()] = key.Trim() } };
        foreach (var feature in Enum.GetValues<MediaFeature>())
        {
            if (feature != MediaFeature.LipSync && s.Choice(feature).ProviderValue is null && MediaCatalog.DefaultModel(provider, feature) is { } model)
                s = s.With(feature, new(provider.ToString(), model));
        }
        await SaveAsync(s);
    }

    public async Task<bool> CopyChatKeyAsync(MediaProvider provider)
    {
        var chat = await chatStore.LoadAsync();
        var same = (chat.ProviderValue, provider) is (LlmProvider.GoogleAI, MediaProvider.GoogleAI) or (LlmProvider.OpenAI, MediaProvider.OpenAI);
        if (!same || string.IsNullOrWhiteSpace(chat.ApiKey)) return false;
        await SaveKeyAsync(provider, chat.ApiKey);
        return true;
    }

    public async Task ClearKeyAsync(MediaProvider provider)
    {
        var s = await LoadAsync();
        s = s with { Keys = s.Keys.Where(k => k.Key != provider.ToString()).ToDictionary(k => k.Key, k => k.Value) };
        foreach (var feature in Enum.GetValues<MediaFeature>())
            if (s.Choice(feature).ProviderValue == provider) s = s.With(feature, MediaFeatureChoice.Off);
        await SaveAsync(s);
    }

    public async Task<string?> CheckKeyAsync(MediaProvider provider, CancellationToken ct = default)
    {
        if (provider == MediaProvider.Fake) return null;
        if ((await LoadAsync()).KeyOf(provider) is not { } key) return "Add a key first.";
        var path = provider switch
        {
            MediaProvider.GoogleAI => "v1beta/models?pageSize=1",
            MediaProvider.OpenAI => "v1/models",
            _ => "v2/voices?page_size=1",
        };
        var reply = await http.SendAsync(provider, key, () => new HttpRequestMessage(HttpMethod.Get, path), ct, host.IsBrowser);
        return reply.Error;
    }

    public async Task ReloadAsync()
    {
        _cached = await store.LoadAsync();
        Changed?.Invoke();
    }

    async Task SaveAsync(StoredMediaSettings next)
    {
        await store.SaveAsync(next);
        _cached = next;
        Changed?.Invoke();
    }

    /// <summary>Stored settings from JSON. Anything unreadable means "all off".</summary>
    public static StoredMediaSettings Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return StoredMediaSettings.Default;
        try
        {
            var s = JsonSerializer.Deserialize<StoredMediaSettings>(json, KeyValueJson.Options);
            return s is null ? StoredMediaSettings.Default : new(1, s.Image ?? MediaFeatureChoice.Off, s.Speech ?? MediaFeatureChoice.Off,
                s.Motion ?? MediaFeatureChoice.Off, s.Keys ?? new Dictionary<string, string>(), s.LipSync);
        }
        catch (JsonException) { return StoredMediaSettings.Default; }
    }
}

/// <summary>Browser storage: one localStorage key, in plaintext like the chat key (SEC-003).</summary>
public sealed class BrowserMediaSettingsStore(IKeyValueStore kv) : IMediaSettingsStore
{
    public async Task<StoredMediaSettings> LoadAsync() => MediaSettingsService.Parse(await kv.GetAsync(MediaConstants.BrowserSettingsKey));
    public Task SaveAsync(StoredMediaSettings settings) => kv.SetAsync(MediaConstants.BrowserSettingsKey, JsonSerializer.Serialize(settings, KeyValueJson.Options));
}
