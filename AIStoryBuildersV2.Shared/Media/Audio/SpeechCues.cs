namespace AIStoryBuildersV2.Shared.Media;

/// <summary>One stretch of a section's text on its way to the speech provider.</summary>
/// <param name="Speaker">null: the narrator, or a quote whose speaker isn't known (then <paramref name="Quote"/> is set).</param>
/// <param name="Text">The exact text, with its spaces, so lines join back into the piece they came from.</param>
public sealed record SpokenLine(string? Speaker, int? Quote, string Text);

/// <summary>What one voice says without a pause. The narrator and a character can share a voice, so a piece can hold several lines.</summary>
public sealed record SpokenPiece(VoiceChoice Voice, IReadOnlyList<SpokenLine> Lines)
{
    public string Text { get; } = string.Concat(Lines.Select(l => l.Text));

    /// <summary>The requests this piece takes, with each line's share in each of them.</summary>
    public IEnumerable<SpokenPiece> Chunk(int max)
    {
        var from = 0;
        foreach (var text in DialogueSplitter.Chunk(Text, max))
        {
            var to = from + text.Length;
            var lines = new List<SpokenLine>();
            var at = 0;
            foreach (var line in Lines)
            {
                var (a, b) = (Math.Max(from, at), Math.Min(to, at + line.Text.Length));
                if (a < b) lines.Add(line with { Text = line.Text[(a - at)..(b - at)] });
                at += line.Text.Length;
            }
            yield return new(Voice, lines);
            from = to;
        }
    }
}

/// <summary>Works out who speaks when in a section's recording (Docs/Architecture.md, SM §5.7).</summary>
public static class SpeechCues
{
    /// <summary>The pause between two pieces of a recording. It is exact silence, so old recordings can be cut at it again.</summary>
    public static readonly TimeSpan Gap = TimeSpan.FromMilliseconds(150);

    /// <param name="seconds">How long each piece lasts, in the order they are joined.</param>
    /// <param name="sounds">The provider's times for each piece, where it gives them.</param>
    public static List<SpeechCue> FromPieces(IReadOnlyList<SpokenPiece> pieces, IReadOnlyList<double> seconds, IReadOnlyList<SpokenAudio>? sounds = null)
    {
        var cues = new List<SpeechCue>();
        var start = 0.0;
        for (var n = 0; n < pieces.Count; n++)
        {
            cues.AddRange(OfPiece(pieces[n].Lines, start, seconds[n], sounds?[n]));
            start += seconds[n] + Gap.TotalSeconds;
        }
        return cues;
    }

    /// <summary>Shares a length out over lines by their number of characters. For speech without better times, and for estimates.</summary>
    public static List<SpeechCue> Spread(IReadOnlyList<SpokenLine> lines, double seconds) => [.. OfPiece(lines, 0, seconds, null)];

    /// <summary>
    /// The times of a recording made before they were saved. The pauses between its pieces are exact silence, so they show where
    /// each piece starts; when their number doesn't fit, the length is shared out instead.
    /// </summary>
    public static List<SpeechCue> FromRecording(byte[] wav, IReadOnlyList<SpokenPiece> pieces, IReadOnlyList<SpokenLine> lines)
    {
        var total = WavFile.Seconds(wav);
        var gaps = WavFile.Silences(wav, Gap);
        if (pieces.Count == 0 || gaps.Count != pieces.Count - 1) return Spread(lines, total);
        var cues = new List<SpeechCue>();
        var start = 0.0;
        for (var n = 0; n < pieces.Count; n++)
        {
            cues.AddRange(OfPiece(pieces[n].Lines, start, (n < gaps.Count ? gaps[n].Start : total) - start, null));
            if (n < gaps.Count) start = gaps[n].End;
        }
        return cues;
    }

    static IEnumerable<SpeechCue> OfPiece(IReadOnlyList<SpokenLine> lines, double start, double seconds, SpokenAudio? sound)
    {
        var whole = string.Concat(lines.Select(l => l.Text));
        // The provider gets the text without the spaces around it, so its times count from the first other character.
        var lead = whole.Length - whole.TrimStart().Length;
        var length = whole.Trim().Length;
        var (starts, ends) = (sound?.CharStarts, sound?.CharEnds);
        var exact = starts?.Count == length && ends?.Count == length;
        var at = -lead;
        foreach (var line in lines)
        {
            var from = at;
            at += line.Text.Length;
            // A lone comma between two quotes isn't speech.
            if (!line.Text.Any(char.IsLetterOrDigit)) continue;
            var first = from + line.Text.Length - line.Text.TrimStart().Length;
            var last = from + line.Text.TrimEnd().Length - 1;
            var (a, b) = exact ? (starts![first], ends![last]) : (seconds * first / length, seconds * (last + 1) / length);
            a = Math.Clamp(a, 0, seconds);
            yield return new(line.Speaker, line.Quote, Math.Round(start + a, 3), Math.Round(start + Math.Clamp(b, a, seconds), 3), line.Text.Trim());
        }
    }
}
