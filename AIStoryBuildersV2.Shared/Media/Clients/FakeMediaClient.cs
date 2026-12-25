#if DEBUG
using System.IO.Compression;

namespace AIStoryBuildersV2.Shared.Media;

/// <summary>
/// Makes test images and tones without a provider, so the screens can be tried for free. A prompt or text containing
/// "refuse" is declined, and one containing "fail" fails.
/// </summary>
public sealed class FakeMediaClient : IImageClient, ISpeechClient, IMotionClient, ILipSyncClient
{
    public string Signature => "Fake";
    public string Provider => nameof(MediaProvider.Fake);
    public int MaxReferences => 6;
    public int MaxCharacterReferences => 4;
    public int MaxChars => 500;

    public async Task<MediaOutcome<MediaBytes>> CreateAsync(ImageRequest request, CancellationToken ct)
    {
        await Task.Delay(300, ct);
        return Trouble(request.Prompt) ?? MediaOutcome<MediaBytes>.Ok(new("image/png", Picture(request.Prompt)));
    }

    public async Task<MediaOutcome<SpokenAudio>> SpeakAsync(SpeechRequest request, CancellationToken ct)
    {
        await Task.Delay(100, ct);
        var pitch = 180 + Math.Abs(MediaHash.Of(request.VoiceId)[0] % 8) * 40;
        var samples = new byte[(int)(WavFile.SampleRate * Math.Max(1, request.Text.Length / 15.0)) * 2];
        for (var i = 0; i < samples.Length / 2; i++)
        {
            var value = (short)(Math.Sin(2 * Math.PI * pitch * i / WavFile.SampleRate) * 4000 * (i / (WavFile.SampleRate / 4) % 2 == 0 ? 1 : 0.3));
            BitConverter.TryWriteBytes(samples.AsSpan(i * 2), value);
        }
        return Trouble(request.Text) is { } trouble ? new(trouble.Kind, null, trouble.Message) : MediaOutcome<SpokenAudio>.Ok(new(new("audio/wav", WavFile.Wrap(samples))));
    }

    public Task<IReadOnlyList<VoiceInfo>> ListVoicesAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<VoiceInfo>>(
        [new("low", "Adrian", "male", "adult", null, "low"), new("mid", "Clara", "female", "adult", null, "calm"), new("high", "Elin", "female", "young", null, "warm")]);

    /// <summary>Always declined: a video can't be made from nothing. It exercises the fallback to the still image.</summary>
    public Task<MediaOutcome<MediaBytes>> AnimateAsync(MotionRequest request, CancellationToken ct) => Task.FromResult(MediaOutcome<MediaBytes>.Refused());

    /// <summary>Gives the clip back as it is.</summary>
    public Task<MediaOutcome<MediaBytes>> SyncAsync(LipSyncRequest request, CancellationToken ct) => Task.FromResult(MediaOutcome<MediaBytes>.Ok(request.Video));

    static MediaOutcome<MediaBytes>? Trouble(string text) =>
        text.Contains("refuse", StringComparison.OrdinalIgnoreCase) ? MediaOutcome<MediaBytes>.Refused()
        : text.Contains("fail", StringComparison.OrdinalIgnoreCase) ? MediaOutcome<MediaBytes>.Failed("The fake provider failed on purpose.") : null;

    /// <summary>A 320x180 PNG whose colours come from the prompt.</summary>
    static byte[] Picture(string prompt)
    {
        const int w = 320, h = 180;
        var seed = Convert.FromHexString(MediaHash.Of(prompt)[..12]);
        var raw = new byte[h * (1 + w * 3)];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
            {
                var ground = y > 110 + Math.Sin(x / 30.0 + seed[0]) * 12;
                var at = y * (1 + w * 3) + 1 + x * 3;
                for (var c = 0; c < 3; c++) raw[at + c] = (byte)(ground ? seed[c] / 2 : 120 + seed[c + 3] / 2 * (h - y) / h);
            }
        using var output = new MemoryStream();
        output.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Chunk(output, "IHDR", [.. BigEndian(w), .. BigEndian(h), 8, 2, 0, 0, 0]);
        using var packed = new MemoryStream();
        using (var z = new ZLibStream(packed, CompressionLevel.Fastest, leaveOpen: true)) z.Write(raw);
        Chunk(output, "IDAT", packed.ToArray());
        Chunk(output, "IEND", []);
        return output.ToArray();
    }

    static byte[] BigEndian(uint v) => [(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v];

    static void Chunk(Stream output, string type, byte[] data)
    {
        byte[] body = [.. System.Text.Encoding.ASCII.GetBytes(type), .. data];
        var crc = 0xFFFFFFFFu;
        foreach (var b in body)
        {
            crc ^= b;
            for (var k = 0; k < 8; k++) crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
        }
        output.Write(BigEndian((uint)data.Length));
        output.Write(body);
        output.Write(BigEndian(~crc));
    }
}
#endif
