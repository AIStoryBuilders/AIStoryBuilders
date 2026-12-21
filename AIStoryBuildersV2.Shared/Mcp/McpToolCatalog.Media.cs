using System.ComponentModel;
using AIStoryBuildersV2.Shared.Media;
using AIStoryBuildersV2.Shared.Models;
using AIStoryBuildersV2.Shared.Stories;
using Microsoft.Extensions.DependencyInjection;

namespace AIStoryBuildersV2.Shared.Mcp;

public sealed partial class McpToolCatalog
{
    const string StyleHelp = "Storyboard, Cartoon or Realistic";
    (MediaJobRequest Request, Task<MediaJobResult> Task)? _lastJob;

    void FileTools(List<McpTool> list)
    {
        Write(list, "export_project", "Saves the story as a .stybld file in the app's exports folder. Returns the file's path.", ([Description(TitleHelp)] string title) => Run("export_project", async () =>
        {
            var story = await FindAsync(title);
            return new { path = await SaveExportAsync(story.Title, ".stybld", _svc.ExportProject(story)) };
        }));

        Write(list, "export_word", "Saves the manuscript as a Word file in the app's exports folder. Returns the file's path.", ([Description(TitleHelp)] string title) => Run("export_word", async () =>
        {
            var story = await FindAsync(title);
            return new { path = await SaveExportAsync(story.Title, ".docx", _svc.ExportWordDocument(story)) };
        }));

        Write(list, "import_project", "Imports a .stybld file from this computer as a new story.", ([Description("Full path of a .stybld file")] string path) => Run("import_project", async () =>
        {
            var bytes = await ReadLocalAsync(path, [".stybld"], StoryStorageConstants.MaxStybldImportBytes);
            var message = await _svc.ImportProjectAsync(bytes);
            var title = Path.GetFileNameWithoutExtension(path);
            _svc.RaiseStoryChanged(title, StoryChangeKind.Created);
            return new { message };
        }));

        Paid(list, "import_manuscript", "Imports a manuscript (.docx, .pdf, .txt or .md) as a new story. AI splits it into chapters and sections and finds characters, places and timelines.",
            ([Description("Full path of the file")] string path, [Description(EstimateHelp)] string? estimateId = null) => Run("import_manuscript", async () =>
            {
                string[] kinds = [".docx", ".pdf", ".txt", ".md"];
                var bytes = await ReadLocalAsync(path, kinds, StoryStorageConstants.MaxManuscriptImportBytes);
                var title = AIStoryBuildersService.TitleFromFileName(Path.GetFileName(path));
                await _svc.CheckImportTitleAsync(title);
                // Text is about a quarter of a Word or PDF file; each chapter costs a few calls.
                var chars = Path.GetExtension(path).ToLowerInvariant() is ".txt" or ".md" ? bytes.Length : bytes.Length / 4;
                var calls = Math.Max(2, chars / 6000);
                return await Priced("import_manuscript", new { path = Path.GetFullPath(path), bytes = bytes.Length }, estimateId,
                    () => AiPrice(chars * 2, 1024 * calls, calls, "Rough: the number of calls depends on how many chapters the AI finds."),
                    async () =>
                    {
                        await ModelAsync();
                        using var stream = new MemoryStream(bytes);
                        Story story;
                        using (await _locks.TakeAsync(title))
                        {
                            story = await Get<ManuscriptParsingService>().ParseManuscriptAsync(stream, Path.GetFileName(path), new Progress<int>(), new Progress<string>());
                            await _svc.PersistImportedStoryAsync(story);
                        }
                        _svc.RaiseStoryChanged(story.Title, StoryChangeKind.Created);
                        return new { title = story.Title, chapters = story.Chapter?.Count ?? 0 };
                    });
            }));
    }

    async Task<string> SaveExportAsync(string title, string extension, byte[] bytes)
    {
        Directory.CreateDirectory(ExportsFolder);
        // The title was checked when the story was made; this only guards against old V1 names.
        var name = string.Concat(title.Split(Path.GetInvalidFileNameChars())).Trim();
        var path = Path.Combine(ExportsFolder, (name.Length == 0 ? "Story" : name) + extension);
        await File.WriteAllBytesAsync(path, bytes);
        return path;
    }

    static async Task<byte[]> ReadLocalAsync(string path, string[] extensions, long max)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path)) throw new McpToolException("Give the file's full path.");
        if (!extensions.Contains(Path.GetExtension(path).ToLowerInvariant())) throw new McpToolException("The file must end in " + string.Join(", ", extensions) + ".");
        var info = new FileInfo(path);
        if (!info.Exists) throw new McpToolException("There is no such file.");
        if (info.Length > max) throw new McpToolException($"The file is larger than {max / 1024 / 1024} MB.");
        return await File.ReadAllBytesAsync(path);
    }

    // Media (needs the window, MC-D6)

    void MediaTools(List<McpTool> list)
    {
        Read(list, "media_status", "What is being created now, or how the last job started through MCP ended, with its notes and files.", () => Run("media_status", async () =>
        {
            var jobs = _ui.Services?.GetService<MediaJobService>() ?? throw new McpToolException(UiScope.NoWindow);
            if (jobs.Current is { } now)
                return new { running = true, title = now.Request.Title, kind = KindName(now.Request.Kind), stage = now.Stage, done = now.Done, total = now.Total, step = now.Phase, steps = now.Phases, notMade = now.Refused + now.Failed };
            if (_lastJob is not { } last) return new { running = false };
            if (!last.Task.IsCompleted) return new { running = true, title = last.Request.Title, kind = KindName(last.Request.Kind), stage = "Getting ready" };
            var r = await last.Task;
            var outputs = await _ui.RunAsync(async sp => (await sp.GetRequiredService<MediaIndexService>().ReconcileAsync(new Story { Title = last.Request.Title })).Outputs
                .Where(o => r.OutputIds.Contains(o.Id)).Select(o => o.FileName).ToList());
            return new { running = false, title = last.Request.Title, kind = KindName(last.Request.Kind), completed = r.Completed, stopped = r.StoppedReason, made = r.Made, skipped = r.Skipped, refused = r.Refused, failed = r.Failed, outputs, notes = r.Notes };
        }));

        Read(list, "media_estimate", "Counts what a media job would make, without making anything.",
            ([Description(TitleHelp)] string title, [Description("images, audiobook, video, sheets or everything")] string kind, [Description("Leave out for the whole story")] int? chapter = null,
             [Description(StyleHelp + "; leave out for the story's style")] string? style = null, bool recreate = false, [Description("For video: stills or motion")] string? mode = null) =>
            Run("media_estimate", async () =>
            {
                var request = await MediaRequestAsync(title, ParseKind(kind), chapter, style, recreate, mode);
                return Counts(await _ui.RunAsync(sp => sp.GetRequiredService<MediaJobService>().EstimateAsync(request)));
            }));

        Paid(list, "media_create", "Starts one kind of media job: images, audiobook, video or sheets. Returns at once; call media_status until it ends.",
            ([Description(TitleHelp)] string title, [Description("images, audiobook, video or sheets")] string kind, [Description("Leave out for the whole story")] int? chapter = null,
             [Description(StyleHelp + "; leave out for the story's style")] string? style = null, bool recreate = false, [Description("For video: stills or motion")] string? mode = null,
             [Description(EstimateHelp)] string? estimateId = null) =>
            Run("media_create", async () =>
            {
                var k = ParseKind(kind);
                if (k == MediaJobKind.Everything) throw new McpToolException("Use media_create_all for everything.");
                var request = await MediaRequestAsync(title, k, chapter, style, recreate, mode);
                return await StartMediaAsync("media_create", request, new { title = request.Title, kind = KindName(k), chapter, style, recreate, mode }, estimateId);
            }));

        Paid(list, "media_create_all", "Creates all media for a chapter or the whole story in one style: reference sheets, images, narration, motion clips (with a motion key), an audiobook per chapter and a video. Returns at once; call media_status until it ends.",
            ([Description(TitleHelp)] string title, [Description(StyleHelp)] string style, [Description("Leave out for the whole story")] int? chapter = null,
             [Description("false: only what is missing. true: make everything again")] bool recreate = false, [Description("false: the video uses still images, no motion clips")] bool motion = true, [Description(EstimateHelp)] string? estimateId = null) =>
            Run("media_create_all", async () =>
            {
                if (string.IsNullOrWhiteSpace(style)) throw new McpToolException("Give a style: " + StyleHelp + ".");
                var request = await MediaRequestAsync(title, MediaJobKind.Everything, chapter, style, recreate, null) with { Motion = motion };
                return await StartMediaAsync("media_create_all", request, new { title = request.Title, chapter, style = ParseStyle(style).ToString(), recreate, motion }, estimateId);
            }));

        Write(list, "media_cancel", "Stops the media job that is running. Everything finished so far is kept.", () => Run("media_cancel", async () =>
        {
            await _ui.RunAsync(async sp => { await sp.GetRequiredService<MediaJobService>().CancelAsync(); return 0; });
            return new { stopped = true };
        }));

        Read(list, "media_list_outputs", "Lists a story's finished audiobooks and videos.", ([Description(TitleHelp)] string title) => Run("media_list_outputs", async () =>
        {
            var story = await FindAsync(title);
            return await _ui.RunAsync(async sp => (await sp.GetRequiredService<MediaIndexService>().ReconcileAsync(new Story { Title = story.Title })).Outputs
                .Select(o => new { file = o.FileName, kind = o.Kind.ToString(), seconds = Math.Round(o.Seconds, 1), bytes = o.Bytes, created = o.CreatedUtc }).ToList());
        }));
    }

    async Task<object?> StartMediaAsync(string tool, MediaJobRequest request, object args, string? estimateId) =>
        await Priced(tool, args, estimateId, async () =>
        {
            var e = await _ui.RunAsync(sp => sp.GetRequiredService<MediaJobService>().EstimateAsync(request));
            return (Counts(e), new Dictionary<string, long>
            {
                ["sheetImages"] = e.SheetImages, ["images"] = e.ParagraphImages, ["speechCharacters"] = e.SpeechCharacters, ["motionClips"] = e.MotionClips,
            });
        }, async () =>
        {
            return await _ui.RunAsync(sp =>
            {
                var jobs = sp.GetRequiredService<MediaJobService>();
                if (jobs.Current is not null) throw new McpToolException("Something is already being created. Call media_status, or media_cancel.");
                // Started on the window's dispatcher, so the progress bar shows it like a job started in the app.
                var run = jobs.RunAsync(request);
                _lastJob = (request, run);
                return Task.FromResult<object?>(new { started = true, title = request.Title, kind = KindName(request.Kind), next = "Call media_status until running is false." });
            });
        });

    async Task<MediaJobRequest> MediaRequestAsync(string title, MediaJobKind kind, int? chapter, string? style, bool recreate, string? mode)
    {
        var story = await FindAsync(title);
        if (chapter is { } n) ChapterOf(story, n);
        var scope = chapter is { } c ? new MediaScope(Chapters: [c]) : MediaScope.Story;
        var videoMode = (mode ?? "").Trim().ToLowerInvariant() switch
        {
            "" or "stills" or "narratedstills" => VideoMode.NarratedStills,
            "motion" or "motionclips" => VideoMode.MotionClips,
            _ => throw new McpToolException("mode is stills or motion."),
        };
        return new(story.Title, kind, scope, videoMode, recreate, null, string.IsNullOrWhiteSpace(style) ? null : ParseStyle(style),
            Motion: kind != MediaJobKind.Everything || !string.Equals(mode, "stills", StringComparison.OrdinalIgnoreCase));
    }

    static MediaJobKind ParseKind(string kind) => (kind ?? "").Trim().ToLowerInvariant() switch
    {
        "images" or "image" => MediaJobKind.Images,
        "audiobook" or "audio" => MediaJobKind.Audiobook,
        "video" => MediaJobKind.Video,
        "sheets" or "sheet" => MediaJobKind.Sheets,
        "everything" or "all" => MediaJobKind.Everything,
        _ => throw new McpToolException("kind is images, audiobook, video, sheets or everything."),
    };

    static string KindName(MediaJobKind kind) => kind == MediaJobKind.Everything ? "everything" : kind.ToString().ToLowerInvariant();

    static ImageStyle ParseStyle(string style) => (style ?? "").Trim().ToLowerInvariant() switch
    {
        "storyboard" or "sketch" => ImageStyle.Sketch,
        "cartoon" => ImageStyle.Cartoon,
        "realistic" => ImageStyle.Realistic,
        _ => throw new McpToolException("style is " + StyleHelp + "."),
    };

    static object Counts(MediaEstimate e) => new
    {
        sections = e.Sections, sheetsToDescribe = e.SheetsToGuess, voicesToChoose = e.VoicesToGuess, sheetImages = e.SheetImages, sectionImages = e.ParagraphImages,
        speechCharacters = e.SpeechCharacters, motionClips = e.MotionClips, motionSecondsMax = e.MotionSecondsMax, upToDate = e.UpToDate,
        audiobookFiles = e.AudiobookFiles, videoFiles = e.VideoFiles, free = e.IsFree,
    };
}
