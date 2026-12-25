using System.ComponentModel;
using System.Security.Cryptography;
using AIStoryBuildersV2.Shared.Hosting;
using AIStoryBuildersV2.Shared.Media;
using AIStoryBuildersV2.Shared.Models;
using AIStoryBuildersV2.Shared.Stories;
using Microsoft.Extensions.DependencyInjection;

namespace AIStoryBuildersV2.Shared.Mcp;

public sealed partial class McpToolCatalog
{
    const string PathHelp = " It must be in the importsFolder or exportsFolder that app_info gives; a file name alone means importsFolder. In the browser app leave it out: the user is asked to choose the file";
    const string StyleHelp = "Storyboard, Cartoon or Realistic";
    (MediaJobRequest Request, Task<MediaJobResult> Task)? _lastJob;

    void FileTools(List<McpTool> list)
    {
        Write(list, "export_project", "Saves the story as a .stybld file in the app's exports folder and returns its path. The browser app downloads it.", ([Description(TitleHelp)] string title) => Run("export_project", async () =>
        {
            var story = await FindAsync(title);
            return new { path = await SaveExportAsync(story.Title, ".stybld", _svc.ExportProject(story)) };
        }));

        Write(list, "export_word", "Saves the manuscript as a Word file in the app's exports folder and returns its path. The browser app downloads it.", ([Description(TitleHelp)] string title) => Run("export_word", async () =>
        {
            var story = await FindAsync(title);
            return new { path = await SaveExportAsync(story.Title, ".docx", _svc.ExportWordDocument(story)) };
        }));

        Write(list, "import_project", "Imports a .stybld file from this computer as a new story.", ([Description("A .stybld file." + PathHelp)] string? path = null) => Run("import_project", async () =>
        {
            var file = await ReadLocalAsync("import_project", path, [".stybld"], StoryStorageConstants.MaxStybldImportBytes);
            var message = await _svc.ImportProjectAsync(file.Bytes);
            var title = Path.GetFileNameWithoutExtension(file.Name);
            _svc.RaiseStoryChanged(title, StoryChangeKind.Created);
            return new { message };
        }));

        Paid(list, "import_manuscript", "Imports a manuscript (.docx, .pdf, .txt or .md) as a new story. AI splits it into chapters and sections and finds characters, places and timelines.",
            ([Description("The file." + PathHelp)] string? path = null, [Description(EstimateHelp)] string? estimateId = null) => Run("import_manuscript", async () =>
            {
                string[] kinds = [".docx", ".pdf", ".txt", ".md"];
                // In the browser the second call uses the file the user chose for the estimate.
                var file = _host.IsBrowser && !string.IsNullOrEmpty(estimateId)
                    ? _manuscript ?? throw new McpToolException(EstimateLedger.RedeemError("import_manuscript"))
                    : await ReadLocalAsync("import_manuscript", path, kinds, StoryStorageConstants.MaxManuscriptImportBytes);
                if (_host.IsBrowser) _manuscript = string.IsNullOrEmpty(estimateId) ? file : null;
                var bytes = file.Bytes;
                var title = AIStoryBuildersService.TitleFromFileName(file.Name);
                await _svc.CheckImportTitleAsync(title);
                // Text is about a quarter of a Word or PDF file; each chapter costs a few calls.
                var chars = Path.GetExtension(file.Name).ToLowerInvariant() is ".txt" or ".md" ? bytes.Length : bytes.Length / 4;
                var calls = Math.Max(2, chars / 6000);
                return await Priced("import_manuscript", new { file = file.Name, bytes = bytes.Length, sha256 = Convert.ToHexString(SHA256.HashData(bytes)) }, estimateId,
                    () => AiPrice(chars * 2, 1024 * calls, calls, "Rough: the number of calls depends on how many chapters the AI finds."),
                    async () =>
                    {
                        await ModelAsync();
                        using var stream = new MemoryStream(bytes);
                        Story story;
                        using (await _locks.TakeAsync(title))
                        {
                            story = await Get<ManuscriptParsingService>().ParseManuscriptAsync(stream, file.Name, new Progress<int>(), new Progress<string>());
                            await _svc.PersistImportedStoryAsync(story);
                        }
                        _svc.RaiseStoryChanged(story.Title, StoryChangeKind.Created);
                        return new { title = story.Title, chapters = story.Chapter?.Count ?? 0 };
                    });
            }));
    }

    /// <summary>The manuscript the user chose for an estimate (browser app).</summary>
    AgentFile? _manuscript;

    async Task<string> SaveExportAsync(string title, string extension, byte[] bytes)
    {
        if (_host.IsBrowser)
        {
            await _ui.RunAsync(async sp =>
            {
                using var stream = new MemoryStream(bytes);
                return await sp.GetRequiredService<IFileExportService>().SaveAsync(title + extension, stream, "application/octet-stream");
            });
            return $"{title}{extension} (in the browser's downloads)";
        }
        Directory.CreateDirectory(ExportsFolder);
        // The title was checked when the story was made; this only guards against old V1 names.
        var name = string.Concat(title.Split(Path.GetInvalidFileNameChars())).Trim();
        var path = Path.Combine(ExportsFolder, (name.Length == 0 ? "Story" : name) + extension);
        await File.WriteAllBytesAsync(path, bytes);
        return path;
    }

    async Task<AgentFile> ReadLocalAsync(string tool, string? path, string[] extensions, long max)
    {
        if (_host.IsBrowser) return await Get<AgentGate>().PickFileAsync(tool, extensions, max);
        var full = ImportFile(path, extensions, max);
        return new(Path.GetFileName(full), await File.ReadAllBytesAsync(full));
    }

    /// <summary>
    /// The full path of a file an agent may import: only from the imports and exports folders (SEC-012). The folder check
    /// is on the text alone, because even asking whether a network path exists makes Windows send the user's credentials.
    /// </summary>
    string ImportFile(string? path, string[] extensions, long max)
    {
        Directory.CreateDirectory(ImportsFolder);
        if (string.IsNullOrWhiteSpace(path)) throw new McpToolException($"Give the name of a file in {ImportsFolder}.");
        var full = Path.GetFullPath(path.Trim(), ImportsFolder);
        var root = new[] { ImportsFolder, ExportsFolder }.Select(f => Path.GetFullPath(f) + Path.DirectorySeparatorChar)
                       .FirstOrDefault(f => full.StartsWith(f, StringComparison.OrdinalIgnoreCase))
                   ?? throw new McpToolException($"Agents can only import files from one folder. Ask the user to put the file in {ImportsFolder} first.");
        if (!extensions.Contains(Path.GetExtension(full).ToLowerInvariant())) throw new McpToolException("The file must end in " + string.Join(", ", extensions) + ".");
        // A link inside the folder could lead out of it.
        for (var at = full; at.Length > root.Length; at = Path.GetDirectoryName(at)!)
            if (new FileInfo(at).LinkTarget is not null) throw new McpToolException("Links can't be imported. Ask the user to copy the file itself.");
        var info = new FileInfo(full);
        if (!info.Exists) throw new McpToolException("There is no such file.");
        if (info.Length > max) throw new McpToolException($"The file is larger than {max / 1024 / 1024} MB.");
        return full;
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
            var outputs = (await Index(last.Request.Title)).Outputs.Where(o => r.OutputIds.Contains(o.Id)).Select(o => o.FileName).ToList();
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

    async Task<object?> StartMediaAsync(string tool, MediaJobRequest request, object args, string? estimateId)
    {
        // Set by the count made just before the job starts, which can't be higher than the one that was approved.
        var agreed = request;
        return await Priced(tool, args, estimateId, async () =>
        {
            var e = await _ui.RunAsync(sp => sp.GetRequiredService<MediaJobService>().EstimateAsync(request));
            agreed = request.Agreed(e);
            return (Counts(e), new Dictionary<string, long>
            {
                ["sheetImages"] = e.SheetImages, ["images"] = e.ParagraphImages, ["speechCharacters"] = e.SpeechCharacters, ["motionClips"] = e.MotionClips, ["motionSeconds"] = e.MotionSecondsMax,
                ["lipSyncClips"] = e.LipSyncClips, ["lipSyncSeconds"] = e.LipSyncSecondsMax,
            });
        }, async () =>
        {
            return await _ui.RunAsync(sp =>
            {
                var jobs = sp.GetRequiredService<MediaJobService>();
                if (jobs.Current is not null) throw new McpToolException("Something is already being created. Call media_status, or media_cancel.");
                // Started on the window's dispatcher, so the progress bar shows it like a job started in the app.
                var run = jobs.RunAsync(agreed);
                _lastJob = (request, run);
                return Task.FromResult<object?>(new { started = true, title = request.Title, kind = KindName(request.Kind), next = "Call media_status until running is false." });
            });
        });
    }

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
        speechCharacters = e.SpeechCharacters, motionClips = e.MotionClips, motionSecondsMax = e.MotionSecondsMax, lipSyncClips = e.LipSyncClips, lipSyncSecondsMax = e.LipSyncSecondsMax, upToDate = e.UpToDate,
        audiobookFiles = e.AudiobookFiles, videoFiles = e.VideoFiles, free = e.IsFree,
    };
}
