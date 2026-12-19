using AIStoryBuildersV2.Shared.Media;

namespace AIStoryBuildersV2.Tests.Media;

public class SpeechTextTests
{
    [Theory]
    [InlineData("“Where is it?” he said. “Tell me.”", 2)]
    [InlineData("\"Where?\" he said.", 1)]
    [InlineData("«Non», dit-il.", 1)]
    [InlineData("It's the keeper's lamp, isn't it?", 0)]
    [InlineData("She said, “Come in. It’s cold.", 1)]
    [InlineData("", 0)]
    [InlineData("“”", 1)]
    public void Parts_always_join_back_to_the_exact_text(string text, int quotes)
    {
        var parts = DialogueSplitter.Split(text);
        Assert.Equal(text, string.Concat(parts.Select(p => p.Text)));
        Assert.Equal(quotes, parts.Count(p => p.Quote is not null));
        Assert.Equal(quotes, DialogueSplitter.Number(text).Quotes.Count);
    }

    [Fact]
    public void Long_text_is_cut_at_sentences_and_nothing_is_lost()
    {
        var text = string.Concat(Enumerable.Range(0, 60).Select(i => $"Sentence number {i}. "));
        var chunks = DialogueSplitter.Chunk(text, 100).ToList();
        Assert.Equal(text, string.Concat(chunks));
        Assert.All(chunks, c => Assert.InRange(c.Length, 1, 100));
        Assert.EndsWith(".", chunks[0]);
        Assert.Equal(new string('x', 250), string.Concat(DialogueSplitter.Chunk(new string('x', 250), 100)));
    }

    [Fact]
    public void Joined_sound_is_as_long_as_its_parts_and_gaps() =>
        Assert.Equal(3.15, WavFile.Seconds(WavFile.Join([MediaSamples.Wav(1), MediaSamples.Wav(2)], TimeSpan.FromMilliseconds(150))), 3);

    [Fact]
    public void A_wav_in_another_format_is_refused()
    {
        var wav = MediaSamples.Wav();
        wav[22] = 2;
        Assert.Throws<InvalidDataException>(() => WavFile.Samples(wav));
    }
}
