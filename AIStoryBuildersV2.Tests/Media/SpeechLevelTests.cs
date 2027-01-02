using System.Runtime.InteropServices;
using AIStoryBuildersV2.Shared.Media;

namespace AIStoryBuildersV2.Tests.Media;

/// <summary>Every voice is equally loud (SM32).</summary>
public class SpeechLevelTests
{
    /// <summary>A tone in syllables: a quarter second loud, a quarter second soft.</summary>
    internal static byte[] Voice(double seconds, double amplitude, double pitch = 200)
    {
        var samples = new short[(int)(WavFile.SampleRate * seconds)];
        for (var i = 0; i < samples.Length; i++)
            samples[i] = (short)Math.Round(Math.Sin(2 * Math.PI * pitch * (i + 0.5) / WavFile.SampleRate) * amplitude * 32767 * (i / (WavFile.SampleRate / 4) % 2 == 0 ? 1 : 0.5));
        return WavFile.Wrap(MemoryMarshal.AsBytes(samples.AsSpan()));
    }

    static short[] Samples(byte[] wav) => MemoryMarshal.Cast<byte, short>(WavFile.Samples(wav).Span).ToArray();
    static int Peak(byte[] wav) => Samples(wav).Max(s => Math.Abs((int)s));

    [Fact]
    public void Loudness_is_measured_as_in_the_standard()
    {
        // BS.1770: a 997 Hz sine at full scale in one channel measures -3.01 LUFS.
        var samples = new short[WavFile.SampleRate * 3];
        for (var i = 0; i < samples.Length; i++) samples[i] = (short)Math.Round(Math.Sin(2 * Math.PI * 997 * i / WavFile.SampleRate) * 32767);
        Assert.Equal(-3.01, SpeechLevel.Loudness(WavFile.Wrap(MemoryMarshal.AsBytes(samples.AsSpan())))!.Value, 0.1);
    }

    [Theory]
    [InlineData(4, 0.015)]   // a narrator who can hardly be heard
    [InlineData(4, 0.1)]
    [InlineData(4, 0.9)]
    [InlineData(0.3, 0.02)]  // one short word
    public void Every_voice_ends_up_equally_loud(double seconds, double amplitude) =>
        Assert.Equal(SpeechLevel.Target, SpeechLevel.Loudness(SpeechLevel.Match(Voice(seconds, amplitude)))!.Value, 0.5);

    [Fact]
    public void The_length_stays_and_silence_stays_where_it_was()
    {
        // Made quieter, the smallest samples would round to silence, which would look like a pause between two pieces.
        var wav = WavFile.Join([Voice(1, 0.9), MediaSamples.Sound(0.5), Voice(1, 0.9)], SpeechCues.Gap);
        var made = SpeechLevel.Match(wav);
        Assert.NotEqual(wav, made);
        Assert.Equal(wav.Length, made.Length);
        Assert.Equal(WavFile.Silences(wav, SpeechCues.Gap), WavFile.Silences(made, SpeechCues.Gap));
        Assert.Equal(2, WavFile.Silences(made, SpeechCues.Gap).Count);
    }

    [Fact]
    public void A_quiet_voice_with_a_loud_click_is_not_distorted()
    {
        var samples = Samples(Voice(4, 0.02));
        samples[WavFile.SampleRate] = 30_000;
        samples[0] = samples[^1] = -30_000;
        var made = SpeechLevel.Match(WavFile.Wrap(MemoryMarshal.AsBytes(samples.AsSpan())));
        Assert.InRange(Peak(made), 1, (int)Math.Ceiling(32768 * Math.Pow(10, SpeechLevel.Ceiling / 20)));
        Assert.Equal(SpeechLevel.Target, SpeechLevel.Loudness(made)!.Value, 0.5);
    }

    [Fact]
    public void A_recording_with_nothing_to_hear_stays_as_it_is()
    {
        Assert.All([WavFile.Wrap([]), MediaSamples.Wav(), MediaSamples.Sound(1)], w => Assert.Equal(w, SpeechLevel.Match(w)));
        Assert.Null(SpeechLevel.Loudness(MediaSamples.Wav()));
    }
}
