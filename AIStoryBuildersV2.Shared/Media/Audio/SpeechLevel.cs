using System.Runtime.InteropServices;

namespace AIStoryBuildersV2.Shared.Media;

/// <summary>
/// Makes every voice equally loud. Providers return some voices up to 20 dB quieter than others, so a narrator could hardly be
/// heard next to a character (Docs/Decisions.md, SM32). Loudness is measured as in ITU-R BS.1770, which weighs it as people hear it.
/// </summary>
public static class SpeechLevel
{
    /// <summary>The loudness of every piece, in LUFS. Mono speech at this level leaves room for its peaks.</summary>
    public const double Target = -19;
    /// <summary>No sample gets louder than this, in dB below full scale.</summary>
    public const double Ceiling = -1.5;
    /// <summary>More than this would mostly make noise louder.</summary>
    const double MostGain = 30;
    const double Close = 0.2;
    /// <summary>How far ahead and behind a peak the limiter turns the sound down: 10 ms.</summary>
    const int Reach = WavFile.SampleRate / 100;

    /// <summary>The same recording at <see cref="Target"/>. Its length stays the same, and so does where it is exactly silent.</summary>
    public static byte[] Match(byte[] wav)
    {
        var from = MemoryMarshal.Cast<byte, short>(WavFile.Samples(wav).Span);
        var sound = new double[from.Length];
        for (var i = 0; i < sound.Length; i++) sound[i] = from[i] / 32768.0;
        if (Loudness(sound) is not { } now) return wav;

        // Holding back the peaks costs some loudness, so look again and add what is missing.
        var (gain, result) = (0.0, sound);
        for (var pass = 0; pass < 4 && Math.Abs(Target - now) > Close && gain < MostGain; pass++)
        {
            gain = Math.Min(gain + Target - now, MostGain);
            result = Limit(sound, Math.Pow(10, gain / 20));
            now = Loudness(result) ?? Target;
        }
        if (ReferenceEquals(result, sound)) return wav;

        var to = new short[result.Length];
        for (var i = 0; i < to.Length; i++)
        {
            to[i] = (short)Math.Clamp(Math.Round(result[i] * 32768), short.MinValue, short.MaxValue);
            // Exact silence marks the pauses between pieces (SpeechCues.Gap), so a quiet sample must not turn into it.
            if (to[i] == 0 && from[i] != 0) to[i] = (short)Math.Sign(from[i]);
        }
        return WavFile.Wrap(MemoryMarshal.AsBytes(to.AsSpan()));
    }

    /// <summary>The loudness of a recording in LUFS, without its pauses; null when there is nothing to hear.</summary>
    public static double? Loudness(byte[] wav)
    {
        var from = MemoryMarshal.Cast<byte, short>(WavFile.Samples(wav).Span);
        var sound = new double[from.Length];
        for (var i = 0; i < sound.Length; i++) sound[i] = from[i] / 32768.0;
        return Loudness(sound);
    }

    static double? Loudness(double[] sound)
    {
        if (sound.Length == 0) return null;
        var heard = Weigh(sound);
        // Blocks of 400 ms, a new one every 100 ms. A shorter sound is one block.
        var (length, step) = (Math.Min(WavFile.SampleRate * 2 / 5, heard.Length), WavFile.SampleRate / 10);
        var sums = new double[heard.Length + 1];
        for (var i = 0; i < heard.Length; i++) sums[i + 1] = sums[i] + heard[i] * heard[i];
        var blocks = new List<double>();
        for (var at = 0; at + length <= heard.Length; at += step) blocks.Add((sums[at + length] - sums[at]) / length);

        // Silence doesn't count, and neither do pauses: blocks 10 LU below the rest.
        var loud = blocks.Where(b => Lufs(b) > -70).ToList();
        if (loud.Count == 0) return null;
        var gate = Lufs(loud.Average()) - 10;
        return Lufs(loud.Where(b => Lufs(b) > gate).Average());
    }

    static double Lufs(double power) => power <= 0 ? double.NegativeInfinity : -0.691 + 10 * Math.Log10(power);

    /// <summary>The K-weighting of BS.1770 for our sample rate: a shelf for the head, then a high-pass.</summary>
    static double[] Weigh(double[] sound)
    {
        const double shelfQ = 0.7071752369554196, passQ = 0.5003270373238773;
        var k = Math.Tan(Math.PI * 1681.974450955533 / WavFile.SampleRate);
        var high = Math.Pow(10, 3.999843853973347 / 20);
        var band = Math.Pow(high, 0.4996667741545416);
        var a0 = 1 + k / shelfQ + k * k;
        var shelved = Filter(sound, (high + band * k / shelfQ + k * k) / a0, 2 * (k * k - high) / a0, (high - band * k / shelfQ + k * k) / a0,
            2 * (k * k - 1) / a0, (1 - k / shelfQ + k * k) / a0);
        k = Math.Tan(Math.PI * 38.13547087602444 / WavFile.SampleRate);
        a0 = 1 + k / passQ + k * k;
        return Filter(shelved, 1, -2, 1, 2 * (k * k - 1) / a0, (1 - k / passQ + k * k) / a0);
    }

    static double[] Filter(double[] x, double b0, double b1, double b2, double a1, double a2)
    {
        var y = new double[x.Length];
        double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
        for (var i = 0; i < x.Length; i++)
        {
            y[i] = b0 * x[i] + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
            (x2, x1, y2, y1) = (x1, x[i], y1, y[i]);
        }
        return y;
    }

    /// <summary>Applies the gain, turned down smoothly around each peak that would pass <see cref="Ceiling"/>.</summary>
    static double[] Limit(double[] sound, double gain)
    {
        var n = sound.Length;
        var ceiling = Math.Pow(10, Ceiling / 20);
        double Allowed(int i) => Math.Min(1, ceiling / Math.Max(Math.Abs(sound[i]) * gain, 1e-9));

        // The lowest allowed level within reach of each sample...
        var lowest = new double[n];
        var queue = new LinkedList<(int At, double Level)>();
        for (int i = 0, next = 0; i < n; i++)
        {
            for (; next < n && next <= i + Reach; next++)
            {
                var level = Allowed(next);
                while (queue.Last is { } last && last.Value.Level >= level) queue.RemoveLast();
                queue.AddLast((next, level));
            }
            while (queue.First!.Value.At < i - Reach) queue.RemoveFirst();
            lowest[i] = queue.First.Value.Level;
        }

        // ...averaged over the same reach. Every value in the average allows for the sample itself, so no peak gets through.
        var sums = new double[n + 1];
        for (var i = 0; i < n; i++) sums[i + 1] = sums[i] + lowest[i];
        var result = new double[n];
        for (var i = 0; i < n; i++)
        {
            var (a, b) = (Math.Max(0, i - Reach), Math.Min(n, i + Reach + 1));
            result[i] = sound[i] * gain * (sums[b] - sums[a]) / (b - a);
        }
        return result;
    }
}
