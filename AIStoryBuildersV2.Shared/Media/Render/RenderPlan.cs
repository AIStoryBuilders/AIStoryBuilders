namespace AIStoryBuildersV2.Shared.Media;

/// <summary>What asb-media.js encodes (Docs/Contracts.md, SM §6.8).</summary>
public sealed record RenderPlan(int Width, int Height, int Fps, string Container, bool AudioOnly, IReadOnlyList<RenderItem> Items)
{
    public double Seconds => Items.Sum(i => i.Seconds);
}

/// <param name="Card">Text shown on a plain background when there is no picture.</param>
/// <param name="Clips">Motion clips in order, together covering the whole item. null: only the still image.</param>
public sealed record RenderItem(string? ImageUrl, IReadOnlyList<RenderClip>? Clips, string? AudioUrl, double Seconds, bool ZoomIn, string? Card);

/// <summary>One motion clip at a fixed time, so a clip that is missing or short never moves the ones after it.</summary>
/// <param name="Url">null: the clip wasn't made, so the still image is shown for this time.</param>
/// <param name="Start">Seconds from the start of the item.</param>
/// <param name="From">Where in the clip to begin, in seconds.</param>
public sealed record RenderClip(string? Url, double Start, double Seconds, double From = 0);

public sealed record RenderSupport(bool H264, bool Aac, bool Vp9, bool Opus)
{
    public string? VideoContainer => H264 && Aac ? "mp4" : Vp9 && Opus ? "webm" : null;
    public string? AudioContainer => Aac ? "m4a" : Opus ? "webm" : null;
}

public interface IMediaRenderer
{
    Task<RenderSupport> GetSupportAsync();

    /// <returns>The length of the finished file in seconds.</returns>
    Task<double> RenderAsync(RenderPlan plan, IMediaWriteSink sink, IProgress<double>? progress, CancellationToken ct);

    /// <summary>The last frame of a clip that is shown, as a JPEG, so the next clip of a long section can start from it. null when it can't be decoded.</summary>
    /// <param name="atSeconds">Where the clip is cut. It can be longer than its shot.</param>
    /// <param name="start">The picture the clip was meant to start from. The colours the provider changed are put back to it (SM29), and so is the framing (SM31).</param>
    Task<MediaBytes?> LastFrameAsync(string clipUrl, double atSeconds, MediaBytes? start, CancellationToken ct);

    /// <summary>A piece of a clip, without sound, as MP4. null when it can't be made.</summary>
    Task<MediaBytes?> CutAsync(string clipUrl, double from, double seconds, CancellationToken ct);
}

/// <summary>One section on its way into a file.</summary>
public sealed record RenderSection(int Chapter, string ChapterTitle, string Text, string? ImageUrl, IReadOnlyList<RenderClip>? Clips, string? AudioUrl, double? AudioSeconds);

/// <summary>Turns sections into a timeline (Docs/Architecture.md, SM §5.7).</summary>
public static class RenderPlanBuilder
{
    public const double CardSeconds = 2.5;
    const double PauseAfterSpeech = 0.4, WordsPerSecond = 2.5, MinSilent = 4, MaxSilent = 20, SpokenWordsPerSecond = 2.2;

    public static double SecondsFor(string text, double? speech) => speech is { } s
        ? s + PauseAfterSpeech
        : Math.Clamp(text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length / WordsPerSecond, MinSilent, MaxSilent);

    /// <summary>How long a recording that isn't made yet will probably be. It has no upper limit, unlike a silent section.</summary>
    public static double ExpectedSpeech(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length / SpokenWordsPerSecond;

    public static RenderPlan Video(IReadOnlyList<RenderSection> sections, string container)
    {
        var items = new List<RenderItem>();
        var severalChapters = sections.Select(s => s.Chapter).Distinct().Count() > 1;
        int? chapter = null;
        string? picture = null;
        var zoomIn = true;
        foreach (var s in sections)
        {
            if (severalChapters && s.Chapter != chapter)
            {
                items.Add(new(null, null, null, CardSeconds, zoomIn, s.ChapterTitle));
                picture = null;
            }
            chapter = s.Chapter;
            // A section without a picture keeps the one before it, within its chapter.
            picture = s.ImageUrl ?? picture;
            items.Add(new(picture, s.Clips?.Any(c => c.Url is not null) == true ? s.Clips : null, s.AudioUrl, SecondsFor(s.Text, s.AudioSeconds), zoomIn, picture is null ? s.ChapterTitle : null));
            zoomIn = !zoomIn;
        }
        return new(1920, 1080, 30, container, false, items);
    }

    public static RenderPlan Audiobook(IReadOnlyList<RenderSection> sections, string container) =>
        new(0, 0, 0, container, true, [.. sections.Where(s => s.AudioUrl is not null).Select(s => new RenderItem(null, null, s.AudioUrl, SecondsFor(s.Text, s.AudioSeconds), false, null))]);
}
