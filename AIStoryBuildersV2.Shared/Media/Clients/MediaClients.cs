namespace AIStoryBuildersV2.Shared.Media;

public enum MediaOutcomeKind { Ok, Refused, Failed }

/// <param name="Stops">Nothing else in the job can succeed either (a rejected key, or a rate limit that doesn't clear).</param>
public sealed record MediaOutcome<T>(MediaOutcomeKind Kind, T? Value, string? Message, bool Stops = false)
{
    public static MediaOutcome<T> Ok(T value) => new(MediaOutcomeKind.Ok, value, null);
    public static MediaOutcome<T> Refused(string? message = null) => new(MediaOutcomeKind.Refused, default, message ?? "The provider declined this request.");
    public static MediaOutcome<T> Failed(string message, bool stops = false) => new(MediaOutcomeKind.Failed, default, message, stops);
    public static MediaOutcome<T> From(MediaReply reply) => reply.Refused ? Refused(reply.Error) : Failed(reply.Error ?? "The provider returned nothing.", reply.Stops);
}

public sealed record ReferenceImage(string Label, MediaBytes Image);

/// <summary>Always 16:9 or the closest landscape size the provider has.</summary>
public sealed record ImageRequest(string Prompt, IReadOnlyList<ReferenceImage> References);
public sealed record SpeechRequest(string VoiceId, string Text, string? PreviousText, string? NextText);
/// <param name="Audio">A 24 kHz, mono, 16-bit WAV.</param>
/// <param name="CharStarts">When each character of the request's text starts, in seconds; null when the provider doesn't say.</param>
public sealed record SpokenAudio(MediaBytes Audio, IReadOnlyList<double>? CharStarts = null, IReadOnlyList<double>? CharEnds = null);
public sealed record MotionRequest(MediaBytes FirstFrame, string Prompt, int Seconds);
/// <param name="Voice">A WAV no longer than the video, silent wherever nobody on screen speaks.</param>
public sealed record LipSyncRequest(MediaBytes Video, MediaBytes Voice);
public sealed record VoiceInfo(string VoiceId, string Name, string? Gender, string? Age, string? Accent, string? Description)
{
    public string Label => string.Join(", ", new[] { Name, Gender, Age, Accent, Description }.Where(s => !string.IsNullOrWhiteSpace(s)).Take(4)).Replace('_', ' ');
}

public interface IImageClient
{
    string Signature { get; }
    int MaxReferences { get; }
    int MaxCharacterReferences { get; }
    Task<MediaOutcome<MediaBytes>> CreateAsync(ImageRequest request, CancellationToken ct);
}

public interface ISpeechClient
{
    string Signature { get; }
    string Provider { get; }
    int MaxChars { get; }

    Task<MediaOutcome<SpokenAudio>> SpeakAsync(SpeechRequest request, CancellationToken ct);
    Task<IReadOnlyList<VoiceInfo>> ListVoicesAsync(CancellationToken ct);
}

public interface IMotionClient
{
    string Signature { get; }
    Task<MediaOutcome<MediaBytes>> AnimateAsync(MotionRequest request, CancellationToken ct);
}

/// <summary>Makes the mouths in a clip say what is in the recording (SM30).</summary>
public interface ILipSyncClient
{
    Task<MediaOutcome<MediaBytes>> SyncAsync(LipSyncRequest request, CancellationToken ct);
}

/// <summary>The only way to get a media client (SM14). null means the feature is off, so nothing can be sent.</summary>
public interface IMediaClientProvider
{
    Task<IImageClient?> GetImageAsync();
    Task<ISpeechClient?> GetSpeechAsync();
    Task<IMotionClient?> GetMotionAsync();
    Task<ILipSyncClient?> GetLipSyncAsync();
}

public sealed class MediaClientProvider(MediaSettingsService settings, MediaHttp http, IHostCapabilities host) : IMediaClientProvider
{
    public async Task<IImageClient?> GetImageAsync() => await settings.ResolveAsync(MediaFeature.Image) switch
    {
        (MediaProvider.GoogleAI, var model, var key) => new GoogleImageClient(http, model, key, host.IsBrowser),
        (MediaProvider.OpenAI, var model, var key) => new OpenAIImageClient(http, model, key, host.IsBrowser),
#if DEBUG
        (MediaProvider.Fake, _, _) => new FakeMediaClient(),
#endif
        _ => null,
    };

    public async Task<ISpeechClient?> GetSpeechAsync() => await settings.ResolveAsync(MediaFeature.Speech) switch
    {
        (MediaProvider.GoogleAI, var model, var key) => new GoogleSpeechClient(http, model, key, host.IsBrowser),
        (MediaProvider.ElevenLabs, var model, var key) => new ElevenLabsSpeechClient(http, model, key, host.IsBrowser),
#if DEBUG
        (MediaProvider.Fake, _, _) => new FakeMediaClient(),
#endif
        _ => null,
    };

    public async Task<IMotionClient?> GetMotionAsync() => await settings.ResolveAsync(MediaFeature.Motion) switch
    {
        (MediaProvider.GoogleAI, var model, var key) => new GoogleMotionClient(http, model, key, host.IsBrowser),
#if DEBUG
        (MediaProvider.Fake, _, _) => new FakeMediaClient(),
#endif
        _ => null,
    };

    public async Task<ILipSyncClient?> GetLipSyncAsync() => await settings.ResolveAsync(MediaFeature.LipSync) switch
    {
        (MediaProvider.ElevenLabs, var model, var key) => new ElevenLabsLipSyncClient(http, model, key),
#if DEBUG
        (MediaProvider.Fake, _, _) => new FakeMediaClient(),
#endif
        _ => null,
    };
}
