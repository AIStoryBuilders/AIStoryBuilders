using AIStoryBuildersV2.Shared.Media;

namespace AIStoryBuildersV2.Tests.Media;

/// <summary>Who speaks when, and the clips that follow from it (Docs/Architecture.md, SM §5.7).</summary>
public class ShotTests
{
    static readonly VoiceChoice Low = new("Test", "low", "Low", MediaOrigin.User), High = new("Test", "high", "High", MediaOrigin.User);
    static SpeechCue Cue(double start, double end, string? speaker = null, int? quote = null) => new(speaker, quote, start, end, "Some words.");

    static void Covers(IReadOnlyList<Shot> shots, double total)
    {
        Assert.Equal(0, shots[0].Start);
        Assert.Equal(total, shots.Sum(s => s.Seconds), 6);
        foreach (var (a, b) in shots.Zip(shots.Skip(1))) Assert.Equal(a.End, b.Start, 6);
        if (total >= 3) Assert.All(shots, s => Assert.InRange(s.Seconds, 3 - 1e-6, 10 + 1e-6));
        Assert.All(shots, s => Assert.InRange(s.RequestSeconds, Math.Min(s.Seconds, 3), 10));
    }

    [Fact]
    public void Shots_cut_where_someone_starts_to_speak_and_leave_no_holes()
    {
        double[] starts = [0, 4.1, 8.25, 11.0, 12.81, 21.4, 26.85, 35.08];
        var shots = ShotPlanner.Plan([.. starts.Select((t, i) => Cue(t, i + 1 < starts.Length ? starts[i + 1] - 0.15 : 41))], 41.4);
        Covers(shots, 41.4);
        // 21.4 is within reach of 12.81; nothing starts between 21.4 + 3 and + 10 but 26.85.
        Assert.Equal([0, 8.25, 12.81, 21.4, 26.85, 35.08], shots.Select(s => s.Start));
        Assert.All(shots, s => Assert.All(s.Cues, c => Assert.True(c.End > s.Start && c.Start < s.End)));
    }

    [Theory]
    [InlineData(25)] [InlineData(10.4)] [InlineData(12.9)] [InlineData(600)] [InlineData(2.4)] [InlineData(10)]
    public void One_long_line_is_cut_inside(double total)
    {
        Covers(ShotPlanner.Plan([Cue(0, total - 0.4, "Bob", 1)], total), total);
        Covers(ShotPlanner.Plan([], total), total);
    }

    [Fact]
    public void Lips_follow_only_the_person_who_speaks_longest_in_the_shot()
    {
        // Ann's line is the longest, but most of it is in the shot before.
        SpeechCue ann = Cue(0, 11, "Ann", 1), bob = Cue(11, 14, "Bob", 2), told = Cue(14, 19, null), again = Cue(19, 19.5, "Bob", 3);
        Assert.Equal([bob, again], new Shot(10, 10, [ann, bob, told, again]).LipCues);
        Assert.Empty(new Shot(14, 4, [told]).LipCues);
    }

    [Fact]
    public void Lines_of_one_voice_keep_their_own_speakers()
    {
        // The narrator is Bob, so all of it is one request.
        SpokenPiece piece = new(Low, [new("Bob", 1, "“Yes.”"), new(null, null, " I looked up. "), new("Bob", 2, "“No.”")]);
        var spread = SpeechCues.FromPieces([piece], [2.5]);
        Assert.Equal(["Bob", null, "Bob"], spread.Select(c => c.Speaker));
        Assert.Equal([1, null, 2], spread.Select(c => c.Quote));
        Assert.Equal(0, spread[0].Start);
        Assert.Equal(2.5, spread[2].End);

        var times = Enumerable.Range(0, piece.Text.Length).Select(i => i / 10.0).ToList();
        var exact = SpeechCues.FromPieces([piece], [2.5], [new(new("audio/wav", []), times, [.. times.Select(t => t + 0.1)])]);
        Assert.Equal((0.7, 1.9), (exact[1].Start, exact[1].End));
    }

    [Fact]
    public void Times_continue_after_the_pause_and_a_lone_comma_is_no_line()
    {
        var cues = SpeechCues.FromPieces([new(Low, [new(null, null, "He said ")]), new(High, [new("Ann", 1, "“Go”"), new(null, null, ", "), new("Ann", 2, "“now.”")])], [2, 1]);
        Assert.Equal(3, cues.Count);
        Assert.Equal(2.15, cues[1].Start);
        Assert.Equal(3.15, cues[2].End);
    }

    [Fact]
    public void Text_cut_for_the_provider_keeps_every_line()
    {
        SpokenPiece piece = new(Low, [new(null, null, "One two. Three four. "), new("Bob", 1, "“Five six. Seven.”")]);
        var chunks = piece.Chunk(24).ToList();
        Assert.True(chunks.Count > 1);
        Assert.Equal(piece.Text, string.Concat(chunks.Select(c => c.Text)));
        Assert.Equal("“Five six. Seven.”", string.Concat(chunks.SelectMany(c => c.Lines).Where(l => l.Quote == 1).Select(l => l.Text)));
    }

    [Fact]
    public void An_old_recording_is_cut_at_its_silences()
    {
        var pieces = Enumerable.Range(0, 16).Select(i => new SpokenPiece(i % 2 == 0 ? Low : High, [new(i % 2 == 0 ? null : "Ann", i % 2 == 0 ? null : i, "Some words.")])).ToList();
        var lengths = pieces.Select((_, i) => 1 + i / 4.0).ToList();
        var wav = WavFile.Join([.. lengths.Select(MediaSamples.Sound)], SpeechCues.Gap);
        Assert.Equal(15, WavFile.Silences(wav, SpeechCues.Gap).Count);
        var lines = pieces.SelectMany(p => p.Lines).ToList();
        Assert.Equal(SpeechCues.FromPieces(pieces, lengths).Select(c => c.Start), SpeechCues.FromRecording(wav, pieces, lines).Select(c => c.Start), (a, b) => Math.Abs(a - b) < 0.002);

        // Another number of pieces: shared out over the whole recording.
        var guessed = SpeechCues.FromRecording(wav, [.. pieces.Take(9)], lines);
        Assert.Equal(16, guessed.Count);
        Assert.Equal(WavFile.Seconds(wav), guessed[^1].End, 2);
    }

    [Fact]
    public void The_prompt_says_who_talks_when_and_never_what()
    {
        Shot shot = new(10, 8, [new("Ann", 1, 9, 12.5, "“Leave the paper.”"), new(null, null, 12.65, 15, "She points at the desk"), new(null, 2, 15.1, 19, "“Why?”")]);
        var text = MediaWork.MotionPrompt("Ann says “Leave it” to Bob.", ImageStyle.Realistic, shot);
        Assert.Contains("From 0.0s to 2.5s, Ann talks", text);
        Assert.Contains("From 2.7s to 5.0s, nobody talks and all lips stay closed. Action: She points at the desk.", text);
        Assert.Contains("From 5.1s to 8.0s, the person speaking talks", text);
        foreach (var never in (string[])["Leave", "Why", "“", "Stop before", "Already shown"]) Assert.DoesNotContain(never, text);
        Assert.Contains("Nobody talks", MediaWork.MotionPrompt("A room", ImageStyle.Realistic, new(0, 5, [Cue(0, 4)])));
    }

    [Fact]
    public void Clips_without_dialogue_or_speech_keep_the_hash_they_had()
    {
        var client = new ScriptedMedia();
        Assert.Equal(MediaHash.Of("clip", "Test", "img", "6", "p"), MediaWork.ClipHash(client, "img", "p", new(0, 5.4, [Cue(0, 5)])));
        Assert.Equal(MediaHash.Of("clip", "Test", "img", "8", "p", "1/3", "b", "s"), MediaWork.ClipHash(client, "img", "p", new(7.3, 7.3, []), 1, 3, "b", "s"));
        Assert.Equal(MediaHash.Of("speech", "Test", "low", "Hello."), MediaWork.SpeechHash(client, [new(Low, [new(null, null, "Hello.")])]));

        Shot shot = new(3, 6, [Cue(3, 8, "Ann", 1)]);
        var hash = MediaWork.ClipHash(client, "img", "p", shot, 1, 3);
        Assert.NotEqual(hash, MediaWork.ClipHash(client, "img", "p", shot with { Start = 3.1 }, 1, 3));
        Assert.NotEqual(hash, MediaWork.ClipHash(client, "img", "p", shot with { Seconds = 5.9 }, 1, 3));
        Assert.NotEqual(hash, MediaWork.ClipHash(client, "img", "p", shot with { Cues = [Cue(3, 8, "Bob", 1)] }, 1, 3));
    }
}
