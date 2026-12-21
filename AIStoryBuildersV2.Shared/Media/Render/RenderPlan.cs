namespace AIStoryBuildersV2.Shared.Media;

/// <summary>What asb-media.js encodes (Docs/Contracts.md, SM §6.8).</summary>
public sealed record RenderPlan(int Width, int Height, int Fps, string Container, bool AudioOnly, IReadOnlyList<RenderItem> Items)
{
    public double Seconds => Items.Sum(i => i.Seconds);
}

/// <param name="Card">Text shown on a plain background when there is no picture.</param>
/// <param name="ClipUrls">Motion clips played one after another; the last one's final frame holds if they end early.</param>
public sealed record RenderItem(string? ImageUrl, IReadOnlyList<string>? ClipUrls, string? AudioUrl, double Seconds, bool ZoomIn, string? Card);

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

    /// <summary>A clip's last frame as a JPEG, so the next clip of a long section can start from it. null when it can't be decoded.</summary>
    Task<MediaBytes?> LastFrameAsync(string clipUrl, CancellationToken ct);
}

/// <summary>One section on its way into a file.</summary>
public sealed record RenderSection(int Chapter, string ChapterTitle, string Text, string? ImageUrl, IReadOnlyList<string>? ClipUrls, string? AudioUrl, double? AudioSeconds);

/// <summary>Turns sections into a timeline (Docs/Architecture.md, SM §5.7).</summary>
public static class RenderPlanBuilder
{
    public const double CardSeconds = 2.5;
    const double PauseAfterSpeech = 0.4, WordsPerSecond = 2.5, MinSilent = 4, MaxSilent = 20;

    public static double SecondsFor(string text, double? speech) => speech is { } s
        ? s + PauseAfterSpeech
        : Math.Clamp(text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length / WordsPerSecond, MinSilent, MaxSilent);

    /// <summary>
    /// The lengths of a section's motion clips, played one after another. A section longer than one clip can be gets
    /// several shorter, equal clips, so the picture keeps moving instead of freezing on the last frame.
    /// </summary>
    public static IReadOnlyList<int> ClipParts(string text, double? speech)
    {
        var total = SecondsFor(text, speech);
        var count = (int)Math.Clamp(Math.Ceiling(total / MediaConstants.MaxClipSeconds), 1, MediaConstants.MaxClipParts);
        var each = (int)Math.Clamp(Math.Ceiling(total / count), MediaConstants.MinClipSeconds, MediaConstants.MaxClipSeconds);
        return [.. Enumerable.Repeat(each, count)];
    }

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
            items.Add(new(picture, s.ClipUrls is { Count: > 0 } clips ? clips : null, s.AudioUrl, SecondsFor(s.Text, s.AudioSeconds), zoomIn, picture is null ? s.ChapterTitle : null));
            zoomIn = !zoomIn;
        }
        return new(1920, 1080, 30, container, false, items);
    }

    public static RenderPlan Audiobook(IReadOnlyList<RenderSection> sections, string container) =>
        new(0, 0, 0, container, true, [.. sections.Where(s => s.AudioUrl is not null).Select(s => new RenderItem(null, null, s.AudioUrl, SecondsFor(s.Text, s.AudioSeconds), false, null))]);
}
