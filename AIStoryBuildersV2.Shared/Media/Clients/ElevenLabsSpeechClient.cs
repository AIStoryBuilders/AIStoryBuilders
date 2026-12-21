using System.Text.Json;
using System.Text.Json.Nodes;

namespace AIStoryBuildersV2.Shared.Media;

/// <summary>ElevenLabs text-to-speech (Docs/Contracts.md, SM §6.10). The neighbouring text keeps the tone steady between parts.</summary>
public sealed class ElevenLabsSpeechClient(MediaHttp http, string model, string key, bool isBrowser) : ISpeechClient
{
    public string Signature => "ElevenLabs\n" + model;
    public string Provider => nameof(MediaProvider.ElevenLabs);
    public int MaxChars => model.Contains("v3", StringComparison.OrdinalIgnoreCase) ? 5000 : 10_000;

    public async Task<MediaOutcome<MediaBytes>> SpeakAsync(SpeechRequest request, CancellationToken ct)
    {
        var body = new JsonObject { ["text"] = request.Text, ["model_id"] = model };
        if (request.PreviousText is { Length: > 0 } before) body["previous_text"] = before;
        if (request.NextText is { Length: > 0 } after) body["next_text"] = after;
        var json = body.ToJsonString();
        var reply = await http.SendAsync(MediaProvider.ElevenLabs, key,
            () => new HttpRequestMessage(HttpMethod.Post, $"v1/text-to-speech/{Uri.EscapeDataString(request.VoiceId)}?output_format=pcm_{WavFile.SampleRate}")
            {
                Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
            }, ct, isBrowser);
        if (!reply.Ok) return MediaOutcome<MediaBytes>.From(reply);
        return reply.Body.Length < 2 ? MediaOutcome<MediaBytes>.Failed("The provider returned no sound.") : MediaOutcome<MediaBytes>.Ok(new("audio/wav", WavFile.Wrap(reply.Body)));
    }

    public async Task<IReadOnlyList<VoiceInfo>> ListVoicesAsync(CancellationToken ct)
    {
        var reply = await http.SendAsync(MediaProvider.ElevenLabs, key, () => new HttpRequestMessage(HttpMethod.Get, "v2/voices?page_size=100"), ct, isBrowser);
        if (!reply.Ok) throw new IOException(reply.Error);
        var result = new List<VoiceInfo>();
        using var doc = JsonDocument.Parse(reply.Body);
        if (!doc.RootElement.TryGetProperty("voices", out var voices)) return result;
        foreach (var v in voices.EnumerateArray())
        {
            if (!v.TryGetProperty("voice_id", out var id) || id.GetString() is not { Length: > 0 } voiceId) continue;
            string? Label(string name) => v.TryGetProperty("labels", out var l) && l.ValueKind == JsonValueKind.Object && l.TryGetProperty(name, out var x) ? x.GetString() : null;
            result.Add(new(voiceId, v.TryGetProperty("name", out var n) ? n.GetString() ?? voiceId : voiceId, Label("gender"), Label("age"), Label("accent"), Label("descriptive") ?? Label("description")));
        }
        return result;
    }
}
