namespace AIStoryBuildersV2.Shared.Media;

/// <summary>One motion clip's place in its section: when it is shown, for how long, and who speaks in it.</summary>
/// <param name="Start">Seconds from the start of the section.</param>
/// <param name="Cues">The speech in this shot, with times from the start of the section.</param>
public sealed record Shot(double Start, double Seconds, IReadOnlyList<SpeechCue> Cues)
{
    public double End => Start + Seconds;

    /// <summary>Providers make whole seconds, so a clip can be a little longer than its shot. The rest isn't shown.</summary>
    public int RequestSeconds => (int)Math.Clamp(Math.Ceiling(Seconds - 1e-6), MediaConstants.MinClipSeconds, MediaConstants.MaxClipSeconds);
    public bool HasDialogue => Cues.Any(c => c.Quote is not null);

    /// <summary>What the person who speaks longest in this shot says. Only their lips are matched to the recording (SM30).</summary>
    public IReadOnlyList<SpeechCue> LipCues => Cues.Where(c => c.Quote is not null).GroupBy(c => c.Speaker)
        .MaxBy(g => g.Sum(c => Math.Min(c.End, End) - Math.Max(c.Start, Start)))?.ToList() ?? [];

    /// <summary>
    /// What others say in this shot, each with a little time around it. The time after it covers a mouth that moves too late in the
    /// clip. A piece never touches another line, because then the provider could pick the wrong face.
    /// </summary>
    public IReadOnlyList<LipReply> Replies
    {
        get
        {
            const double before = 0.15, after = 0.6, shortest = 0.4;
            var (main, lines) = (LipCues, Cues.Where(c => c.Quote is not null).ToList());
            var replies = new List<LipReply>();
            foreach (var (i, c) in lines.Index())
            {
                if (main.Contains(c)) continue;
                var start = Math.Max(Math.Max(c.Start - before, Start), i > 0 ? lines[i - 1].End : 0);
                var end = Math.Min(Math.Min(c.End + after, End), i + 1 < lines.Count ? lines[i + 1].Start : double.MaxValue);
                if (end - start >= shortest) replies.Add(new(c, start, end - start));
            }
            return replies;
        }
    }
}

/// <summary>A line by someone else than the shot's main speaker, and the piece of the section its lips are matched in (SM30).</summary>
public sealed record LipReply(SpeechCue Cue, double Start, double Seconds)
{
    /// <summary>Providers charge by the second.</summary>
    public int RequestSeconds => (int)Math.Ceiling(Seconds - 1e-6);
}

/// <summary>Cuts a section into shots for its motion clips (Docs/Architecture.md, SM §5.7).</summary>
public static class ShotPlanner
{
    /// <summary>
    /// A cut goes where someone starts to speak, as late as one clip allows. A line longer than a clip is cut inside. Without
    /// speech the shots are equally long. The shots always cover the whole section.
    /// </summary>
    public static IReadOnlyList<Shot> Plan(IReadOnlyList<SpeechCue> cues, double total)
    {
        const double min = MediaConstants.MinClipSeconds, max = MediaConstants.MaxClipSeconds, tiny = 1e-6;
        var shots = new List<Shot>();
        if (cues.Count == 0)
        {
            var count = Math.Max(1, (int)Math.Ceiling((total - tiny) / max));
            for (var i = 0; i < count; i++) shots.Add(new(total * i / count, total / count, []));
            return shots;
        }
        var start = 0.0;
        while (total - start > max + tiny)
        {
            var cut = cues.Select(c => c.Start).Where(t => t >= start + min && t <= start + max && total - t >= min).DefaultIfEmpty(Math.Min(start + max, total - min)).Max();
            Add(cut);
            start = cut;
        }
        Add(total);
        return shots;

        // A cue that only touches the shot by rounding doesn't belong to it.
        void Add(double end) => shots.Add(new(start, end - start, [.. cues.Where(c => c.End > start + 0.05 && c.Start < end - 0.05)]));
    }
}
