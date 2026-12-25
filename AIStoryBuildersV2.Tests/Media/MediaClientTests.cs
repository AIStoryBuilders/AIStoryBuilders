using System.Net;
using System.Text.Json;
using AIStoryBuildersV2.Shared.Media;

namespace AIStoryBuildersV2.Tests.Media;

public class MediaClientTests
{
    static string Reply(string type, string mime, byte[] data) =>
        JsonSerializer.Serialize(new { steps = new[] { new { type = "model_output", content = new[] { new { type, mime_type = mime, data = Convert.ToBase64String(data) } } } } });
    static readonly ImageRequest WithSheet = new("A door", [new("Freya", new("image/jpeg", MediaSamples.Jpeg))]);

    [Fact]
    public async Task Google_image_sends_references_first_and_the_key_only_in_a_header()
    {
        var http = new StubHandler((_, _) => StubHandler.Json(Reply("image", "image/jpeg", MediaSamples.Jpeg)));
        var result = await new GoogleImageClient(MediaSamples.Http(http), "m1", "secret-key", false).CreateAsync(WithSheet, default);
        Assert.Equal(MediaOutcomeKind.Ok, result.Kind);
        Assert.Equal(MediaSamples.Jpeg, result.Value!.Data);
        var sent = Assert.Single(http.Sent);
        Assert.Equal("/v1beta/interactions", sent.Uri.AbsolutePath);
        Assert.Equal("secret-key", sent.Headers["x-goog-api-key"]);
        Assert.DoesNotContain("secret-key", sent.Uri + sent.Body);
        using var body = JsonDocument.Parse(sent.Body);
        Assert.Equal("m1", body.RootElement.GetProperty("model").GetString());
        Assert.Equal("image", body.RootElement.GetProperty("input")[0].GetProperty("type").GetString());
        Assert.Equal("A door", body.RootElement.GetProperty("input")[1].GetProperty("text").GetString());
        Assert.Equal("16:9", body.RootElement.GetProperty("response_format").GetProperty("aspect_ratio").GetString());
    }

    [Fact]
    public async Task Google_reply_without_an_image_is_a_refusal()
    {
        var http = new StubHandler((_, _) => StubHandler.Json("""{"steps":[{"type":"model_output","content":[{"type":"text","text":"I can't"}]}]}"""));
        Assert.Equal(MediaOutcomeKind.Refused, (await new GoogleImageClient(MediaSamples.Http(http), "m", "k", false).CreateAsync(WithSheet, default)).Kind);
    }

    [Fact]
    public async Task Google_speech_returns_a_wav_even_for_raw_samples()
    {
        var raw = new byte[4800];
        var http = new StubHandler((_, _) => StubHandler.Json(Reply("audio", "audio/l16", raw)));
        var result = await new GoogleSpeechClient(MediaSamples.Http(http), "m", "k", false).SpeakAsync(new("Kore", "Hello", null, null), default);
        Assert.Equal(0.1, WavFile.Seconds(result.Value!.Audio.Data), 3);
        Assert.Contains("\"voice\":\"Kore\"", http.Sent[0].Body);
    }

    [Fact]
    public async Task Google_offers_thirty_voices() =>
        Assert.Equal(30, (await new GoogleSpeechClient(MediaSamples.Http(new((_, _) => throw new InvalidOperationException())), "m", "k", false).ListVoicesAsync(default)).DistinctBy(v => v.VoiceId).Count());

    [Fact]
    public async Task Google_clip_length_is_limited_and_a_uri_is_downloaded_from_the_same_host_only()
    {
        byte[] mp4 = [0, 0, 0, 24, .. "ftypmp42"u8];
        var uri = "https://generativelanguage.googleapis.com/v1beta/files/a:download";
        var http = new StubHandler((r, _) => r.Method == HttpMethod.Get ? StubHandler.Bytes(mp4)
            : StubHandler.Json($$"""{"steps":[{"type":"model_output","content":[{"type":"video","mime_type":"video/mp4","uri":"{{uri}}"}]}]}"""));
        var client = new GoogleMotionClient(MediaSamples.Http(http), "m", "k", false);
        Assert.Equal(mp4, (await client.AnimateAsync(new(new("image/jpeg", MediaSamples.Jpeg), "p", 60), default)).Value!.Data);
        Assert.Contains("\"duration\":\"10s\"", http.Sent[0].Body);

        uri = "https://evil.example/x";
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.AnimateAsync(new(new("image/jpeg", MediaSamples.Jpeg), "p", 5), default));
        Assert.DoesNotContain(http.Sent, s => s.Uri.Host == "evil.example");
    }

    [Fact]
    public async Task OpenAI_uses_generations_without_sheets_and_edits_with_them()
    {
        var http = new StubHandler((_, _) => StubHandler.Json($$"""{"data":[{"b64_json":"{{Convert.ToBase64String(MediaSamples.Jpeg)}}"}]}"""));
        var client = new OpenAIImageClient(MediaSamples.Http(http), "gpt-image", "k", false);
        Assert.Equal(MediaOutcomeKind.Ok, (await client.CreateAsync(new("p", []), default)).Kind);
        Assert.Equal(MediaOutcomeKind.Ok, (await client.CreateAsync(WithSheet, default)).Kind);
        Assert.Equal("/v1/images/generations", http.Sent[0].Uri.AbsolutePath);
        Assert.Equal("/v1/images/edits", http.Sent[1].Uri.AbsolutePath);
        Assert.Contains("image[]", http.Sent[1].Body);
        Assert.Equal("Bearer k", http.Sent[0].Headers["Authorization"]);
    }

    [Fact]
    public async Task OpenAI_moderation_is_a_refusal()
    {
        var http = new StubHandler((_, _) => StubHandler.Json("""{"error":{"code":"moderation_blocked","message":"no"}}""", HttpStatusCode.BadRequest));
        Assert.Equal(MediaOutcomeKind.Refused, (await new OpenAIImageClient(MediaSamples.Http(http), "m", "k", false).CreateAsync(new("p", []), default)).Kind);
        Assert.Single(http.Sent);
    }

    /// <summary>A reply with a tenth of a second for each character.</summary>
    static string Timed(byte[] pcm, string text) => JsonSerializer.Serialize(new
    {
        audio_base64 = Convert.ToBase64String(pcm),
        alignment = new { characters = text.EnumerateRunes().Select(r => r.ToString()), character_start_times_seconds = text.EnumerateRunes().Select((_, i) => i / 10.0), character_end_times_seconds = text.EnumerateRunes().Select((_, i) => (i + 1) / 10.0) },
    });

    [Theory]
    [InlineData("alignment", null)]
    [InlineData("characters", "x")]
    public async Task ElevenLabs_times_that_do_not_fit_never_cost_the_recording(string part, string? wrong)
    {
        var json = Timed(new byte[4800], "Hello");
        json = wrong is null ? json.Replace("\"alignment\":{", "\"alignment\":null,\"" + part + "2\":{") : json.Replace("\"H\"", "\"" + wrong + "\"");
        var result = await new ElevenLabsSpeechClient(MediaSamples.Http(new((_, _) => StubHandler.Json(json))), "m", "k", false).SpeakAsync(new("v", "Hello", null, null), default);
        Assert.Equal(MediaOutcomeKind.Ok, result.Kind);
        Assert.Null(result.Value!.CharStarts);
    }

    [Fact]
    public async Task ElevenLabs_times_count_an_emoji_as_two_chars_and_no_sound_is_a_failure()
    {
        var http = new StubHandler((_, _) => StubHandler.Json(Timed(new byte[4800], "a😀b")));
        var result = await new ElevenLabsSpeechClient(MediaSamples.Http(http), "m", "k", false).SpeakAsync(new("v", "a😀b", null, null), default);
        Assert.Equal([0, 0.1, 0.1, 0.2], result.Value!.CharStarts!);
        foreach (var bad in (string[])["{}", "[]", "sound", """{"audio_base64":"?"}"""])
            Assert.Equal(MediaOutcomeKind.Failed, (await new ElevenLabsSpeechClient(MediaSamples.Http(new((_, _) => StubHandler.Json(bad))), "m", "k", false).SpeakAsync(new("v", "a", null, null), default)).Kind);
    }

    [Fact]
    public async Task ElevenLabs_sends_neighbouring_text_and_wraps_the_samples()
    {
        var http = new StubHandler((r, _) => r.Method == HttpMethod.Get
            ? StubHandler.Json("""{"voices":[{"voice_id":"v1","name":"Clara","labels":{"gender":"female","accent":"british"}},{"name":"broken"}]}""")
            : StubHandler.Json(Timed(new byte[48_000], "Open the door.")));
        var client = new ElevenLabsSpeechClient(MediaSamples.Http(http), "eleven_multilingual_v2", "k", false);
        var result = await client.SpeakAsync(new("v1", "Open the door.", "Freya said:", null), default);
        Assert.Equal(1, WavFile.Seconds(result.Value!.Audio.Data), 3);
        Assert.Equal(14, result.Value.CharStarts!.Count);
        Assert.Equal(1.4, result.Value.CharEnds![^1], 3);
        Assert.Equal("/v1/text-to-speech/v1/with-timestamps?output_format=pcm_24000", http.Sent[0].Uri.PathAndQuery);
        Assert.Contains("previous_text", http.Sent[0].Body);
        Assert.DoesNotContain("next_text", http.Sent[0].Body);
        var voice = Assert.Single(await client.ListVoicesAsync(default));
        Assert.Equal("Clara, female, british", voice.Label);
    }

    [Fact]
    public async Task Errors_are_never_retried_except_429()
    {
        var waits = new List<TimeSpan>();
        var http = new StubHandler((_, _) => StubHandler.Json("""{"error":{"message":"boom sk-abcdefghijklmnop"}}""", HttpStatusCode.InternalServerError));
        var failed = await MediaSamples.Http(http, waits).SendAsync(MediaProvider.OpenAI, "k", () => new(HttpMethod.Post, "x"), default);
        Assert.Single(http.Sent);
        Assert.False(failed.Stops);
        Assert.DoesNotContain("abcdefghijklmnop", failed.Error);

        var calls = 0;
        http = new StubHandler((_, _) =>
        {
            if (++calls > 2) return StubHandler.Json("{}");
            var busy = StubHandler.Json("{}", HttpStatusCode.TooManyRequests);
            busy.Headers.RetryAfter = new(TimeSpan.FromSeconds(calls == 1 ? 7 : 500));
            return busy;
        });
        Assert.True((await MediaSamples.Http(http, waits).SendAsync(MediaProvider.OpenAI, "k", () => new(HttpMethod.Post, "x"), default)).Ok);
        Assert.Equal([TimeSpan.FromSeconds(7), TimeSpan.FromSeconds(60)], waits);

        http = new StubHandler((_, _) => StubHandler.Json("{}", HttpStatusCode.TooManyRequests));
        Assert.True((await MediaSamples.Http(http).SendAsync(MediaProvider.OpenAI, "k", () => new(HttpMethod.Post, "x"), default)).Stops);
        Assert.Equal(1 + MediaConstants.Max429Waits, http.Sent.Count);
    }

    [Fact]
    public async Task A_rejected_key_shows_the_reason_but_never_the_key()
    {
        var http = new StubHandler((_, _) => StubHandler.Json("""{"error":{"message":"Incorrect API key provided: sk-proj-********************wxyz. You have insufficient permissions."}}""", HttpStatusCode.Unauthorized));
        var error = (await MediaSamples.Http(http).SendAsync(MediaProvider.OpenAI, "k", () => new(HttpMethod.Get, "x"), default)).Error!;
        Assert.Contains("insufficient permissions", error);
        Assert.DoesNotContain("wxyz", error);
        Assert.DoesNotContain("sk-proj", error);
    }

    [Fact]
    public void A_motion_prompt_keeps_a_sketch_black_and_white_in_one_shot()
    {
        var sketch = MediaWork.MotionPrompt("Mara climbs.", ImageStyle.Sketch);
        Assert.Contains("no cuts", sketch);
        Assert.Contains("no colour", sketch);
        Assert.Contains("Mara climbs.", sketch);
        Assert.DoesNotContain("no colour", MediaWork.MotionPrompt("Mara climbs.", ImageStyle.Cartoon));
    }

    [Fact]
    public void A_long_passage_is_told_in_order_across_its_clips()
    {
        var beats = MediaWork.Beats("The wolf came. He knocked on the door. The pig said no. The wolf huffed and puffed. The house fell down.", 3);
        Assert.Equal(3, beats.Count);
        Assert.StartsWith("The wolf came.", beats[0]);
        Assert.EndsWith("The house fell down.", beats[2]);
        Assert.Equal(3, MediaWork.Beats("Too few words here", 3).Count);

        var second = MediaWork.MotionPrompt("Straw house", ImageStyle.Cartoon, new(8, 8, []), beats[1], continues: true);
        Assert.Contains("last frame of the previous clip", second);
        Assert.Contains("Action: " + beats[1], second);
        Assert.DoesNotContain(beats[0], second);
        Assert.DoesNotContain(beats[2], second);
    }

    /// <summary>Google allows web pages to send only these headers. One more and the browser blocks the call.</summary>
    [Fact]
    public async Task Google_requests_carry_only_the_headers_a_browser_may_send()
    {
        var headers = new List<string>();
        var http = new StubHandler((request, _) =>
        {
            headers.AddRange(request.Headers.Select(h => h.Key.ToLowerInvariant()));
            return StubHandler.Json("""{"error":{"message":"API key not valid. Please pass a valid API key."}}""", HttpStatusCode.BadRequest);
        });
        var reply = await MediaSamples.Http(http).SendAsync(MediaProvider.GoogleAI, "k", () => new(HttpMethod.Get, "x"), default);
        Assert.Equal(["x-goog-api-key"], headers);
        Assert.True(reply.Stops);
    }

    [Fact]
    public async Task A_rejected_key_stops_the_job()
    {
        var http = new StubHandler((_, _) => StubHandler.Json("{}", HttpStatusCode.Unauthorized));
        Assert.True((await MediaSamples.Http(http).SendAsync(MediaProvider.GoogleAI, "k", () => new(HttpMethod.Get, "x"), default)).Stops);
    }

    [Fact]
    public void Each_provider_keeps_its_own_cast()
    {
        var index = new MediaIndex();
        VoiceChoice V(string p, string id) => new(p, id, id, MediaOrigin.User);
        index.SetVoice(null, "A", V("A", "narrator-a"));
        index.SetVoice("Mara", "A", V("A", "mara-a"));
        index.SetVoice(null, "B", V("B", "narrator-b"));
        index.SetVoice("Mara", "B", V("B", "mara-b"));
        Assert.Equal("narrator-a", index.Voice(null, "A")?.VoiceId);
        Assert.Equal("mara-a", index.Voice("Mara", "A")?.VoiceId);
        Assert.Equal("narrator-b", index.Voice(null, "B")?.VoiceId);

        index.SetVoice("Mara", "B", null);
        index.SetVoice(null, "A", V("A", "new-a"));
        Assert.Null(index.Voice("Mara", "B"));
        Assert.Equal("mara-a", index.Voice("Mara", "A")?.VoiceId);
        Assert.Equal("new-a", index.Voice(null, "A")?.VoiceId);
        Assert.Equal("narrator-b", index.Voice(null, "B")?.VoiceId);
    }

    static readonly LipSyncRequest Lips = new(new("video/mp4", [0, 0, 0, 24, .. "ftypmp42"u8]), new("audio/wav", MediaSamples.Wav()));
    static (ElevenLabsLipSyncClient Client, StubHandler Http) LipSync(params HttpResponseMessage[] looks)
    {
        var (look, http) = (0, (StubHandler?)null);
        http = new((r, _) => r.Method == HttpMethod.Post ? StubHandler.Json("""{"lipsync_id":"job 1","status":"preparing"}""", HttpStatusCode.Accepted)
            : r.RequestUri!.Host == "files.example" ? StubHandler.Bytes([7]) : looks[Math.Min(look++, looks.Length - 1)]);
        return (new(MediaSamples.Http(http), "m", "secret-key", (_, _) => Task.CompletedTask), http);
    }

    [Fact]
    public async Task Lip_sync_is_asked_for_once_and_downloaded_without_the_key()
    {
        var (client, http) = LipSync(StubHandler.Json("""{"status":"processing"}"""), new(HttpStatusCode.BadGateway),
            StubHandler.Json("""{"status":"completed","outputs":{"synced_video":"https://files.example/a.mp4?signature=x"}}"""));
        var result = await client.SyncAsync(Lips, default);
        Assert.Equal([7], result.Value!.Data);
        var post = Assert.Single(http.Sent, s => s.Method == HttpMethod.Post);
        Assert.Equal(("api.elevenlabs.io", "/v1/lipsync"), (post.Uri.Host, post.Uri.AbsolutePath));
        foreach (var field in new[] { "video_file", "audio_file", "model_id" }) Assert.Contains(field, post.Body);
        Assert.Equal("/v1/lipsync/job%201", http.Sent[1].Uri.AbsolutePath);
        Assert.Equal("secret-key", http.Sent[1].Headers["xi-api-key"]);
        Assert.DoesNotContain("secret-key", string.Concat(http.Sent[^1].Headers.Values));
    }

    [Fact]
    public async Task Lip_sync_that_fails_says_why_and_is_not_repeated()
    {
        var (client, http) = LipSync(StubHandler.Json("""{"status":"failed","error":{"code":"no_face","message":"No face found"}}"""));
        var result = await client.SyncAsync(Lips, default);
        Assert.Equal(MediaOutcomeKind.Failed, result.Kind);
        Assert.Contains("No face found", result.Message);
        Assert.Single(http.Sent, s => s.Method == HttpMethod.Post);
    }
}
