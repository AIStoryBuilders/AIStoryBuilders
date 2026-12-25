using System.Text.Json;

namespace AIStoryBuildersV2.Shared.Media;

/// <summary>
/// Eleven Lipsync (Docs/Contracts.md, SM §6.10): changes only the mouths in a clip, so they say what is in the recording. It finds out
/// itself who speaks, and charges for the length of the video, but not for a job that fails.
/// </summary>
/// <param name="delay">For tests: waits between two looks at a job.</param>
public sealed class ElevenLabsLipSyncClient(MediaHttp http, string model, string key, Func<TimeSpan, CancellationToken, Task>? delay = null) : ILipSyncClient
{
    static readonly TimeSpan Pause = TimeSpan.FromSeconds(5);
    readonly Func<TimeSpan, CancellationToken, Task> _delay = delay ?? Task.Delay;

    public async Task<MediaOutcome<MediaBytes>> SyncAsync(LipSyncRequest request, CancellationToken ct)
    {
        // The only call that costs money. It is never repeated.
        var made = await http.SendAsync(MediaProvider.ElevenLabs, key, () => new(HttpMethod.Post, "v1/lipsync")
        {
            Content = new MultipartFormDataContent
            {
                { File(request.Video), "video_file", "clip." + MediaFile.ExtensionFor(request.Video.MimeType) },
                { File(request.Voice), "audio_file", "voice.wav" },
                { new StringContent(model), "model_id" },
            },
        }, ct);
        if (!made.Ok) return MediaOutcome<MediaBytes>.From(made);
        if (Job.Read(made.Body) is not { Id: { Length: > 0 } id } job) return Failed("The provider's answer about the lip sync could not be read.");

        // Looking is free, so a lost connection doesn't lose a job that is paid for.
        string? trouble = null;
        var path = "v1/lipsync/" + Uri.EscapeDataString(id);
        var looks = (int)(TimeSpan.FromMinutes(MediaConstants.LipSyncTimeoutMinutes) / Pause);
        for (var (look, lost) = (0, 0); look < looks; look++)
        {
            switch (job.Status)
            {
                case "failed" or "rejected":
                    return Failed("The provider couldn't match the lips" + (job.Error is { Length: > 0 } why ? ": " + why : "."));
                case "completed" when job.Video is not null:
                    var video = await http.DownloadAsync(job.Video, ct);
                    if (video.Ok) return MediaOutcome<MediaBytes>.Ok(new("video/mp4", video.Body));
                    trouble = video.Error;
                    if (++lost > MediaConstants.LipSyncLostLooks) return Failed(trouble!);
                    break;
            }
            await _delay(Pause, ct);
            var reply = await http.SendAsync(MediaProvider.ElevenLabs, key, () => new(HttpMethod.Get, path), ct);
            if (reply.Ok && Job.Read(reply.Body) is { } next) job = next;
            else if (++lost > MediaConstants.LipSyncLostLooks) return Failed(reply.Error ?? "The provider's answer about the lip sync could not be read.");
        }
        return Failed("Matching the lips took too long. The provider may still have charged you.");

        static MediaOutcome<MediaBytes> Failed(string message) => MediaOutcome<MediaBytes>.Failed(message);
        static ByteArrayContent File(MediaBytes file)
        {
            var part = new ByteArrayContent(file.Data);
            part.Headers.ContentType = new(file.MimeType);
            return part;
        }
    }

    sealed record Job(string? Id, string Status, Uri? Video, string? Error)
    {
        public static Job? Read(byte[] body)
        {
            try
            {
                using var doc = JsonDocument.Parse(body);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object || Text(root, "status") is not { } status) return null;
                var link = root.TryGetProperty("outputs", out var o) ? Text(o, "synced_video") : null;
                var error = root.TryGetProperty("error", out var e) ? Text(e, "message") ?? Text(e, "code") : null;
                return new(Text(root, "lipsync_id"), status, Uri.TryCreate(link, UriKind.Absolute, out var u) ? u : null,
                    error is { Length: > 200 } ? error[..200] + "…" : error);
            }
            catch (JsonException) { return null; }
        }

        static string? Text(JsonElement e, string name) =>
            e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var x) && x.ValueKind == JsonValueKind.String ? x.GetString() : null;
    }
}
