using System.Buffers.Binary;

namespace AIStoryBuildersV2.Shared.Media;

/// <summary>The one sound format the app stores: PCM WAV, 24 kHz, mono, 16-bit.</summary>
public static class WavFile
{
    public const int SampleRate = 24_000;
    const int BytesPerSecond = SampleRate * 2;

    /// <summary>Adds a WAV header to raw samples.</summary>
    public static byte[] Wrap(ReadOnlySpan<byte> pcm)
    {
        pcm = pcm[..(pcm.Length & ~1)];
        var wav = new byte[44 + pcm.Length];
        "RIFF"u8.CopyTo(wav);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(4), 36 + pcm.Length);
        "WAVEfmt "u8.CopyTo(wav.AsSpan(8));
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(16), 16);
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(20), 1);
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(22), 1);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(24), SampleRate);
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(28), BytesPerSecond);
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(32), 2);
        BinaryPrimitives.WriteInt16LittleEndian(wav.AsSpan(34), 16);
        "data"u8.CopyTo(wav.AsSpan(36));
        BinaryPrimitives.WriteInt32LittleEndian(wav.AsSpan(40), pcm.Length);
        pcm.CopyTo(wav.AsSpan(44));
        return wav;
    }

    /// <summary>The samples of a WAV in the app's format.</summary>
    /// <exception cref="InvalidDataException">Another rate, channel count or sample size.</exception>
    public static ReadOnlyMemory<byte> Samples(byte[] wav)
    {
        if (!MediaFile.MatchesContent("wav", wav)) throw new InvalidDataException("The sound is not a WAV file.");
        for (var at = 12; at + 8 <= wav.Length;)
        {
            var size = BinaryPrimitives.ReadUInt32LittleEndian(wav.AsSpan(at + 4));
            var body = at + 8;
            if (wav.AsSpan(at, 4).SequenceEqual("fmt "u8) && body + 16 <= wav.Length)
            {
                if (BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(body + 2)) != 1 || BinaryPrimitives.ReadInt32LittleEndian(wav.AsSpan(body + 4)) != SampleRate
                    || BinaryPrimitives.ReadInt16LittleEndian(wav.AsSpan(body + 14)) != 16)
                    throw new InvalidDataException("The sound has an unexpected format.");
            }
            // A streamed WAV may not know its length; take what is there.
            else if (wav.AsSpan(at, 4).SequenceEqual("data"u8)) return wav.AsMemory(body, (int)Math.Min(size, wav.Length - body) & ~1);
            at = (int)Math.Min(body + size + (size & 1), int.MaxValue / 2);
        }
        throw new InvalidDataException("The WAV file has no sound.");
    }

    /// <summary>Joins parts with a pause between them.</summary>
    public static byte[] Join(IReadOnlyList<byte[]> wavs, TimeSpan gap)
    {
        var silence = new byte[(int)(BytesPerSecond * gap.TotalSeconds) & ~1];
        using var pcm = new MemoryStream();
        for (var i = 0; i < wavs.Count; i++)
        {
            if (i > 0) pcm.Write(silence);
            pcm.Write(Samples(wavs[i]).Span);
        }
        return Wrap(pcm.GetBuffer().AsSpan(0, (int)pcm.Length));
    }

    /// <summary>The stretches of exact silence at least this long, in seconds. Sound from a provider has noise in its pauses.</summary>
    public static List<(double Start, double End)> Silences(byte[] wav, TimeSpan atLeast)
    {
        var samples = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, short>(Samples(wav).Span);
        var least = (int)(SampleRate * atLeast.TotalSeconds);
        var found = new List<(double, double)>();
        for (int i = 0, from = 0; i <= samples.Length; i++)
        {
            if (i < samples.Length && samples[i] == 0) continue;
            if (i - from >= least) found.Add((from / (double)SampleRate, i / (double)SampleRate));
            from = i + 1;
        }
        return found;
    }

    /// <summary>A piece of a recording in which only the given stretches can be heard. All times count from the start of the recording.</summary>
    public static byte[] Only(byte[] wav, double start, double seconds, IEnumerable<(double Start, double End)> heard)
    {
        var from = Samples(wav).Span;
        // Rounded down, so the sound is never longer than the clip it goes with.
        var piece = new byte[(int)(seconds * SampleRate) * 2];
        var offset = (int)Math.Round(start * SampleRate) * 2;
        foreach (var (a, b) in heard)
        {
            var first = Math.Clamp((int)Math.Round(a * SampleRate) * 2, offset, offset + piece.Length);
            var last = Math.Min(Math.Clamp((int)Math.Round(b * SampleRate) * 2, first, offset + piece.Length), from.Length);
            if (last > first) from[first..last].CopyTo(piece.AsSpan(first - offset));
        }
        return Wrap(piece);
    }

    public static double Seconds(byte[] wav) => Samples(wav).Length / (double)BytesPerSecond;
}
