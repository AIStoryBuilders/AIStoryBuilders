using System.Text.Json;
using System.Text.Json.Nodes;

namespace AIStoryBuildersV2.Shared.Media;

/// <summary>ElevenLabs text-to-speech (Docs/Contracts.md, SM §6.10). The neighbouring text keeps the tone steady between parts.</summary>
public sealed class ElevenLabsSpeechClient(MediaHttp http, string model, string key, bool isBrowser) : ISpeechClient
{
    public string Signature => "ElevenLabs\n" + model;
    public string Provider => nameof(MediaProvider.ElevenLabs);
    public int MaxChars => model.Contains("v3", StringComparison.OrdinalIgnoreCase) ? 5000 : 10_000;

    public async Task<MediaOutcome<SpokenAudio>> SpeakAsync(SpeechRequest request, CancellationToken ct)
    {
        var body = new JsonObject { ["text"] = request.Text, ["model_id"] = model };
        if (request.PreviousText is { Length: > 0 } before) body["previous_text"] = before;
        if (request.NextText is { Length: > 0 } after) body["next_text"] = after;
        var json = body.ToJsonString();
        var reply = await http.SendAsync(MediaProvider.ElevenLabs, key,
            () => new HttpRequestMessage(HttpMethod.Post, $"v1/text-to-speech/{Uri.EscapeDataString(request.VoiceId)}/with-timestamps?output_format=pcm_{WavFile.SampleRate}")
            {
                Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
            }, ct, isBrowser);
        return reply.Ok ? Read(reply.Body, request.Text) : MediaOutcome<SpokenAudio>.From(reply);
    }

    static MediaOutcome<SpokenAudio> Read(byte[] body, string text)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("audio_base64", out var coded) || coded.ValueKind != JsonValueKind.String
                || !coded.TryGetBytesFromBase64(out var sound) || sound.Length < 2)
                return MediaOutcome<SpokenAudio>.Failed("The provider returned no sound.");
            var wav = new MediaBytes("audio/wav", MediaFile.MatchesContent("wav", sound) ? sound : WavFile.Wrap(sound));
            var (starts, ends) = Times(root, text);
            return MediaOutcome<SpokenAudio>.Ok(new(wav, starts, ends));
        }
        catch (JsonException) { return MediaOutcome<SpokenAudio>.Failed("The provider returned no sound."); }
    }

    /// <summary>
    /// One start and end for each char of the text. The recording is paid for by now, so times that are missing or don't fit the
    /// text are left out instead of failing it.
    /// </summary>
    static (List<double>? Starts, List<double>? Ends) Times(JsonElement root, string text)
    {
        if (!root.TryGetProperty("alignment", out var a) || a.ValueKind != JsonValueKind.Object) return default;
        if (List("characters") is not { } characters || List("character_start_times_seconds") is not { } from || List("character_end_times_seconds") is not { } to
            || from.Count != characters.Count || to.Count != characters.Count) return default;
        var (starts, ends, at) = (new List<double>(), new List<double>(), 0);
        for (var i = 0; i < characters.Count; i++)
        {
            if (characters[i].ValueKind != JsonValueKind.String || from[i].ValueKind != JsonValueKind.Number || to[i].ValueKind != JsonValueKind.Number) return default;
            var c = characters[i].GetString()!;
            if (string.CompareOrdinal(text, at, c, 0, c.Length) != 0) return default;
            at += c.Length;
            // One character can take two chars, such as an emoji.
            for (var n = 0; n < c.Length; n++) { starts.Add(from[i].GetDouble()); ends.Add(to[i].GetDouble()); }
        }
        return at == text.Length ? (starts, ends) : default;

        List<JsonElement>? List(string name) => a.TryGetProperty(name, out var x) && x.ValueKind == JsonValueKind.Array ? [.. x.EnumerateArray()] : null;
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
