namespace AIStoryBuildersV2.Shared.Media;

/// <summary><see cref="Everything"/> makes sheets, images, speech, clips (with a motion key), an audiobook per chapter and a video.</summary>
public enum MediaJobKind { Sheets, Images, Audiobook, Video, Everything }
public enum VideoMode { NarratedStills, MotionClips }

/// <param name="Sections">Chapter and section numbers. Both lists null means the complete story.</param>
public sealed record MediaScope(IReadOnlyList<(int Chapter, int Sequence)>? Sections = null, IReadOnlyList<int>? Chapters = null)
{
    public static readonly MediaScope Story = new();
    public bool Contains(int chapter, int sequence) =>
        Sections is not null ? Sections.Contains((chapter, sequence)) : Chapters is null || Chapters.Contains(chapter);
}

/// <param name="Sheets">For <see cref="MediaJobKind.Sheets"/>: which ones. null means every character, location and timeline.</param>
/// <param name="Recreate">Make the chosen images again even if they are up to date or were declined. For <see cref="MediaJobKind.Everything"/>:
/// sheets, images, speech and clips.</param>
/// <param name="Style">null: the story's active style. A job never changes the active style.</param>
public sealed record MediaJobRequest(string Title, MediaJobKind Kind, MediaScope Scope, VideoMode Mode = VideoMode.NarratedStills,
                                     bool Recreate = false, IReadOnlyList<SheetKey>? Sheets = null, ImageStyle? Style = null, bool Motion = true);

/// <summary>What a job would make. Images and characters are exact; clip seconds are an upper bound (SM22).</summary>
public sealed record MediaEstimate(int Sections, int SheetsToGuess, int VoicesToGuess, int SheetImages, int ParagraphImages, int SpeechCharacters,
                                   int MotionClips, int MotionSecondsMax, int UpToDate, int AudiobookFiles = 0, int VideoFiles = 0)
{
    public bool IsFree => SheetImages + ParagraphImages + SpeechCharacters + MotionClips == 0;
}

/// <param name="Phase">For jobs with several steps: which one, from 1. 0 when there is one step.</param>
public sealed record MediaJobState(MediaJobRequest Request, string Stage, int Done, int Total, int Refused, int Failed, int Phase = 0, int Phases = 0);

/// <param name="Notes">Things the user should know, such as sections without speech.</param>
public sealed record MediaJobResult(bool Completed, string? StoppedReason, int Made, int Skipped, int Refused, int Failed,
                                    IReadOnlyList<string> OutputIds, IReadOnlyList<string> Notes);

public interface IMediaJobService
{
    /// <summary>The running job, or null. One at a time for the whole app (SM18).</summary>
    MediaJobState? Current { get; }

    /// <summary>Saves the story first, then counts (SM20).</summary>
    Task<MediaEstimate> EstimateAsync(MediaJobRequest request, CancellationToken ct = default);

    /// <exception cref="InvalidOperationException">Another job is running.</exception>
    Task<MediaJobResult> RunAsync(MediaJobRequest request);

    /// <summary>Asks the job to stop and waits until it has.</summary>
    Task CancelAsync();
    event Action? Changed;
}
