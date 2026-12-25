namespace AIStoryBuildersV2.Shared.Media;

/// <summary>What each provider can make, and its default models (Docs/Architecture.md, SM §4.5, read 2026-12-19).</summary>
public static class MediaCatalog
{
    public static string? DefaultModel(MediaProvider provider, MediaFeature feature) => (provider, feature) switch
    {
        (MediaProvider.GoogleAI, MediaFeature.Image) => "gemini-nano-banana-3",
        (MediaProvider.GoogleAI, MediaFeature.Speech) => "gemini-3.8-flash-tts",
        (MediaProvider.GoogleAI, MediaFeature.Motion) => "gemini-omni-1.2-flash",
        (MediaProvider.OpenAI, MediaFeature.Image) => "gpt-image-2.6-flare",
        (MediaProvider.ElevenLabs, MediaFeature.Speech) => "eleven_multilingual_v2",
        (MediaProvider.ElevenLabs, MediaFeature.LipSync) => "eleven_lipsync_v1",
        (MediaProvider.Fake, _) => "fake",
        _ => null,
    };

    public static bool Supports(MediaProvider provider, MediaFeature feature) => DefaultModel(provider, feature) is not null;

    /// <summary>The providers a user can pick. The fake one exists only in DEBUG builds.</summary>
    public static IEnumerable<MediaProvider> Available()
    {
        yield return MediaProvider.GoogleAI;
        yield return MediaProvider.OpenAI;
        yield return MediaProvider.ElevenLabs;
#if DEBUG
        yield return MediaProvider.Fake;
#endif
    }

    public static string DisplayName(MediaProvider provider) => provider switch
    {
        MediaProvider.GoogleAI => "Google AI",
        MediaProvider.Fake => "Fake (testing)",
        _ => provider.ToString(),
    };

    public static string Makes(MediaProvider provider) => provider switch
    {
        MediaProvider.GoogleAI => "Images, voices, motion clips",
        MediaProvider.OpenAI => "Images",
        MediaProvider.ElevenLabs => "Voices, lip sync",
        _ => "Test images and tones",
    };

    /// <summary>The only host a provider's key is ever sent to.</summary>
    public static Uri BaseAddress(MediaProvider provider) => provider switch
    {
        MediaProvider.GoogleAI => new Uri("https://generativelanguage.googleapis.com/"),
        MediaProvider.OpenAI => new Uri("https://api.openai.com/"),
        MediaProvider.ElevenLabs => new Uri("https://api.elevenlabs.io/"),
        _ => new Uri("https://localhost/"),
    };
}
