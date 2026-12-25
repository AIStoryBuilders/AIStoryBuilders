using System.Net;
using AIStoryBuildersV2.Shared.Hosting;
using AIStoryBuildersV2.Shared.Media;
using AIStoryBuildersV2.Shared.Settings;

namespace AIStoryBuildersV2.Tests.Media;

public sealed class MemoryMediaSettingsStore : IMediaSettingsStore
{
    public StoredMediaSettings Value { get; set; } = StoredMediaSettings.Default;
    public Task<StoredMediaSettings> LoadAsync() => Task.FromResult(Value);
    public Task SaveAsync(StoredMediaSettings settings) { Value = settings; return Task.CompletedTask; }
}

public sealed class MemoryChatSettingsStore(StoredSettings value) : ISettingsStore
{
    public Task<StoredSettings> LoadAsync() => Task.FromResult(value);
    public Task SaveAsync(StoredSettings settings) => Task.CompletedTask;
    public Task ClearApiKeyAsync() => Task.CompletedTask;
}

public sealed class NoExport : IFileExportService
{
    public Task<bool> SaveAsync(string suggestedFileName, Stream content, string contentType, CancellationToken ct = default) => Task.FromResult(true);
}

/// <summary>Answers each request from a function, and records what was sent.</summary>
public sealed class StubHandler(Func<HttpRequestMessage, string, HttpResponseMessage> answer) : HttpMessageHandler
{
    public List<(HttpMethod Method, Uri Uri, string Body, Dictionary<string, string> Headers)> Sent { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(ct);
        Sent.Add((request.Method, request.RequestUri!, body, request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value))));
        return answer(request, body);
    }

    public static HttpResponseMessage Json(string json, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };
    public static HttpResponseMessage Bytes(byte[] data) => new(HttpStatusCode.OK) { Content = new ByteArrayContent(data) };
}

public static class MediaSamples
{
    public static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4];
    public static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 9, 9];
    public static byte[] Wav(double seconds = 1) => WavFile.Wrap(new byte[(int)(WavFile.SampleRate * seconds) * 2]);

    /// <summary>A recording without a sample of exact silence, like a provider's.</summary>
    public static byte[] Sound(double seconds)
    {
        var pcm = new byte[(int)Math.Round(WavFile.SampleRate * seconds) * 2];
        for (var i = 0; i < pcm.Length; i += 2) pcm[i] = 1;
        return WavFile.Wrap(pcm);
    }

    public static MediaHttp Http(StubHandler handler, List<TimeSpan>? waits = null) =>
        new(new HttpClient(handler), (t, _) => { waits?.Add(t); return Task.CompletedTask; });

    public static ParagraphMedia Entry(int chapter, int sequence, string text, bool withImage = true)
    {
        var entry = new ParagraphMedia { Chapter = chapter, Sequence = sequence, SourceText = text, TextHash = MediaHash.OfText(text) };
        if (withImage) entry.Images[ImageStyle.Sketch] = new() { AssetId = Guid.NewGuid().ToString("N"), Ext = "jpg", InputHash = "x" };
        return entry;
    }
}
