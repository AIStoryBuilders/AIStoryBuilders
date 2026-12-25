using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AIStoryBuildersV2.Shared.Media;

/// <summary>Google's Interactions API, shared by images, speech and motion clips (Docs/Contracts.md, SM §6.10).</summary>
static class GoogleInteractions
{
    const string Path = "v1beta/interactions";

    public static JsonObject Image(MediaBytes image) => new() { ["type"] = "image", ["mime_type"] = image.MimeType, ["data"] = Convert.ToBase64String(image.Data) };
    public static JsonObject Text(string text) => new() { ["type"] = "text", ["text"] = text };

    public static async Task<MediaOutcome<MediaBytes>> RunAsync(MediaHttp http, string key, JsonObject body, string type, bool isBrowser, CancellationToken ct)
    {
        var json = body.ToJsonString();
        var reply = await http.SendAsync(MediaProvider.GoogleAI, key, () => new HttpRequestMessage(HttpMethod.Post, Path)
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
        }, ct, isBrowser);
        if (!reply.Ok) return MediaOutcome<MediaBytes>.From(reply);

        if (Find(reply.Body, type) is not { } found)
            return MediaOutcome<MediaBytes>.Refused("The provider returned no result. It may have declined the request.");
        if (found.Data is { } data) return MediaOutcome<MediaBytes>.Ok(new(found.MimeType, data));

        // A large result comes back as an address on the same host.
        var file = await http.SendAsync(MediaProvider.GoogleAI, key, () => new HttpRequestMessage(HttpMethod.Get, found.Uri), ct, isBrowser);
        return file.Ok ? MediaOutcome<MediaBytes>.Ok(new(found.MimeType, file.Body)) : MediaOutcome<MediaBytes>.From(file);
    }

    /// <summary>The last item of the wanted type in a model_output step.</summary>
    static (string MimeType, byte[]? Data, string? Uri)? Find(byte[] body, string type)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (!doc.RootElement.TryGetProperty("steps", out var steps) || steps.ValueKind != JsonValueKind.Array) return null;
            (string, byte[]?, string?)? result = null;
            foreach (var step in steps.EnumerateArray())
            {
                if (!step.TryGetProperty("type", out var t) || t.GetString() != "model_output") continue;
                if (!step.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.Array) continue;
                foreach (var item in content.EnumerateArray())
                {
                    if (!item.TryGetProperty("type", out var it) || it.GetString() != type) continue;
                    var mime = item.TryGetProperty("mime_type", out var m) && m.GetString() is { Length: > 0 } s ? s : type switch { "image" => "image/jpeg", "audio" => "audio/wav", _ => "video/mp4" };
                    if (item.TryGetProperty("data", out var d) && d.ValueKind == JsonValueKind.String) result = (mime, d.GetBytesFromBase64(), null);
                    else if (item.TryGetProperty("uri", out var u) && u.GetString() is { Length: > 0 } uri) result = (mime, null, uri);
                }
            }
            return result;
        }
        catch (Exception ex) when (ex is JsonException or FormatException or InvalidOperationException) { return null; }
    }
}

public sealed class GoogleImageClient(MediaHttp http, string model, string key, bool isBrowser) : IImageClient
{
    public string Signature => "GoogleAI\n" + model;
    public int MaxReferences => 14;
    public int MaxCharacterReferences => 4;

    public Task<MediaOutcome<MediaBytes>> CreateAsync(ImageRequest request, CancellationToken ct)
    {
        var input = new JsonArray();
        foreach (var r in request.References) input.Add((JsonNode)GoogleInteractions.Image(r.Image));
        input.Add((JsonNode)GoogleInteractions.Text(request.Prompt));
        return GoogleInteractions.RunAsync(http, key, new JsonObject
        {
            ["model"] = model,
            ["input"] = input,
            ["response_format"] = new JsonObject { ["type"] = "image", ["mime_type"] = "image/jpeg", ["aspect_ratio"] = "16:9", ["image_size"] = "1K" },
        }, "image", isBrowser, ct);
    }
}

public sealed class GoogleMotionClient(MediaHttp http, string model, string key, bool isBrowser) : IMotionClient
{
    public string Signature => "GoogleAI\n" + model;

    public Task<MediaOutcome<MediaBytes>> AnimateAsync(MotionRequest request, CancellationToken ct) =>
        GoogleInteractions.RunAsync(http, key, new JsonObject
        {
            ["model"] = model,
            ["input"] = new JsonArray(GoogleInteractions.Image(request.FirstFrame), GoogleInteractions.Text(request.Prompt)),
            ["response_format"] = new JsonObject
            {
                ["type"] = "video",
                ["aspect_ratio"] = "16:9",
                ["resolution"] = "720p",
                ["duration"] = Math.Clamp(request.Seconds, MediaConstants.MinClipSeconds, MediaConstants.MaxClipSeconds) + "s",
            },
        }, "video", isBrowser, ct);
}

public sealed class GoogleSpeechClient(MediaHttp http, string model, string key, bool isBrowser) : ISpeechClient
{
    public string Signature => "GoogleAI\n" + model;
    public string Provider => nameof(MediaProvider.GoogleAI);

    /// <summary>Google's documentation gives no limit, so this stays cautious.</summary>
    public int MaxChars => 4000;

    public async Task<MediaOutcome<SpokenAudio>> SpeakAsync(SpeechRequest request, CancellationToken ct)
    {
        var result = await GoogleInteractions.RunAsync(http, key, new JsonObject
        {
            ["model"] = model,
            ["input"] = new JsonArray(new JsonObject { ["type"] = "user_input", ["content"] = new JsonArray(GoogleInteractions.Text(request.Text)) }),
            ["generation_config"] = new JsonObject { ["speech_config"] = new JsonArray(new JsonObject { ["voice"] = request.VoiceId }) },
            ["response_format"] = new JsonObject { ["type"] = "audio", ["mime_type"] = "audio/wav", ["sample_rate"] = WavFile.SampleRate },
        }, "audio", isBrowser, ct);
        if (result.Value is not { } audio) return new(result.Kind, null, result.Message, result.Stops);
        // Some replies are bare samples, whatever was asked for.
        return MediaOutcome<SpokenAudio>.Ok(new(new("audio/wav", MediaFile.MatchesContent("wav", audio.Data) ? audio.Data : WavFile.Wrap(audio.Data))));
    }

    public Task<IReadOnlyList<VoiceInfo>> ListVoicesAsync(CancellationToken ct) => Task.FromResult(Voices);

    /// <summary>The 30 preset voices. They are fixed names, so listing them needs no request.</summary>
    static readonly IReadOnlyList<VoiceInfo> Voices =
    [
        .. "Zephyr:bright,Kore:firm,Leda:youthful,Aoede:breezy,Callirrhoe:easy-going,Autonoe:bright,Despina:smooth,Erinome:clear,Laomedeia:upbeat,Achernar:soft,Gacrux:mature,Pulcherrima:forward,Vindemiatrix:gentle,Sulafat:warm"
            .Split(',').Select(v => Voice(v, "female")),
        .. "Puck:upbeat,Charon:informative,Fenrir:excitable,Orus:firm,Enceladus:breathy,Iapetus:clear,Umbriel:easy-going,Algieba:smooth,Algenib:gravelly,Rasalgethi:informative,Alnilam:firm,Schedar:even,Achird:friendly,Zubenelgenubi:casual,Sadachbia:lively,Sadaltager:knowledgeable"
            .Split(',').Select(v => Voice(v, "male")),
    ];

    static VoiceInfo Voice(string pair, string gender) => pair.Split(':') is [var name, var tone] ? new(name, name, gender, null, null, tone) : throw new FormatException(pair);
}
