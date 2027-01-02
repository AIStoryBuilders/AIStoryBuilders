using AIStoryBuildersV2.Shared.Stories;

namespace AIStoryBuildersV2.Shared.Media;

/// <summary>
/// Makes sheets, images, speech, clips and finished files (Docs/Architecture.md, SM §7). Everything that is up to date is skipped, so
/// running a stopped job again continues it (SM17). Scoped, with one job at a time (SM18).
/// </summary>
public sealed class MediaJobService(IMediaSettingsService settings, IMediaClientProvider clients, MediaIndexService index, MediaTextAssistant assistant,
    IStoryPersistence persistence, AIStoryBuildersService stories, IMediaStore store, IMediaRenderer renderer, LogService log) : IMediaJobService
{
    CancellationTokenSource? _cts;
    Task _running = Task.CompletedTask;

    public MediaJobState? Current { get; private set; }
    public event Action? Changed;

    // Estimating

    public async Task<MediaEstimate> EstimateAsync(MediaJobRequest request, CancellationToken ct = default)
    {
        var work = await PrepareAsync(request.Title, ct, request.Style);
        var sections = InScope(work, request);
        int sheetGuesses = 0, voiceGuesses = 0, sheetImages = 0, images = 0, characters = 0, current = 0;
        var all = request.Kind == MediaJobKind.Everything;
        var speech = request.Kind is MediaJobKind.Audiobook or MediaJobKind.Video or MediaJobKind.Everything ? await clients.GetSpeechAsync() : null;
        var motion = WantsMotion(request) ? await clients.GetMotionAsync() : null;
        var lips = motion is not null && speech is not null ? await clients.GetLipSyncAsync() : null;
        var (imageMade, speechMade) = (new HashSet<(int, int)>(), new HashSet<(int, int)>());

        if (request.Kind != MediaJobKind.Audiobook && await clients.GetImageAsync() is { } image)
        {
            var missingSheet = new HashSet<SheetKey>();
            foreach (var key in SheetsToMake(work, request, sections))
            {
                var sheet = work.Index.Sheet(key);
                if (sheet is not { Description.Length: > 0 }) sheetGuesses++;
                if (sheet is null || MediaWork.ShouldMake(sheet.Images.GetValueOrDefault(work.Style), MediaWork.SheetHash(image, sheet, work.Style), RecreatesSheets(request)))
                {
                    sheetImages++;
                    missingSheet.Add(key);
                }
            }
            if (request.Kind != MediaJobKind.Sheets)
            {
                foreach (var s in sections)
                {
                    var prompt = work.Entry(s)?.Prompt?.Text ?? "";
                    var make = work.NeedsPrompt(s) || work.SheetsFor(s).Any(missingSheet.Contains)
                               || MediaWork.ShouldMake(work.Entry(s)?.Images.GetValueOrDefault(work.Style), work.ImageHash(s, prompt, image), RecreatesImages(request));
                    if (make) { images++; imageMade.Add((s.ChapterNumber, s.Sequence)); } else current++;
                }
            }
        }
        if (speech is not null)
        {
            voiceGuesses = MissingVoices(work, sections, speech.Provider).Count;
            // Without a chat model nothing new can be guessed, so recordings that exist stay current.
            var guesses = await assistant.IsAvailableAsync();
            foreach (var s in sections)
            {
                var parts = work.SpokenParts(s, speech.Provider);
                var mayChange = guesses && (work.NeedsSpeakers(s) || MissingVoices(work, [s], speech.Provider).Count > 0);
                if (Recreates(request) || mayChange || parts.Count == 0 || work.Entry(s)?.Speech?.IsCurrent(MediaWork.SpeechHash(speech, parts)) != true)
                {
                    characters += s.Text.Length;
                    speechMade.Add((s.ChapterNumber, s.Sequence));
                }
                else if (request.Kind == MediaJobKind.Audiobook) current++;
            }
        }
        int clips = 0, known = 0, expected = 0, mouths = 0, mouthsKnown = 0, mouthsExpected = 0;
        if (motion is not null)
            foreach (var s in sections)
            {
                var at = (s.ChapterNumber, s.Sequence);
                // Without a picture there will be nothing to animate.
                if (!imageMade.Contains(at) && work.Entry(s)?.Images.GetValueOrDefault(work.Style)?.File is null) continue;
                if (speechMade.Contains(at))
                {
                    // A new recording changes where every clip starts and ends. Its length is a guess until it is made, unless this
                    // text already has one: then it is about as long, and asking again after SM28 stopped a job can't guess too low twice.
                    var recorded = speech is not null && work.Entry(s)?.Speech is { Seconds: not null } r && r.IsCurrent(MediaWork.SpeechHash(speech, work.SpokenParts(s, speech.Provider)));
                    var spoken = RenderPlanBuilder.ExpectedSpeech(s.Text);
                    var shots = recorded ? PlanClips(work, s, await CuesAsync(work, s, speech, ct)).Shots
                        : ShotPlanner.Plan(SpeechCues.Spread(work.Lines(s), spoken), RenderPlanBuilder.SecondsFor(s.Text, spoken));
                    clips += shots.Count;
                    expected += shots.Sum(x => x.RequestSeconds);
                    if (lips is not null && shots.Sum(x => x.HasDialogue ? 1 + x.Replies.Count : 0) is > 0 and var talking)
                    {
                        // The recording decides which clips have dialogue, so all of them count for the most it can cost.
                        mouths += talking;
                        mouthsExpected += shots.Sum(x => x.RequestSeconds + x.Replies.Sum(r => r.RequestSeconds));
                    }
                    continue;
                }
                var plan = PlanClips(work, s, await CuesAsync(work, s, speech, ct));
                var first = imageMade.Contains(at) ? 0 : FirstToMake(work, s, plan, motion, Recreates(request));
                clips += plan.Shots.Count - first;
                known += plan.Shots.Skip(first).Sum(x => x.RequestSeconds);
                if (lips is null) continue;
                var toSync = plan.Shots.Index().Where(x => x.Item.HasDialogue && (x.Index >= first || NeedsLips(work.Entry(s)!, work.Style, x.Index, x.Item))).ToList();
                mouths += toSync.Count;
                mouthsKnown += toSync.Sum(x => x.Item.RequestSeconds);
                // A clip that is matched again gets new replies too, because they are cut from it.
                var again = toSync.Select(x => x.Index).ToHashSet();
                var replies = plan.Shots.Index().SelectMany(x => again.Contains(x.Index) ? x.Item.Replies : RepliesToMake(work.Entry(s)!, work.Style, x.Index, x.Item)).ToList();
                mouths += replies.Count;
                mouthsKnown += replies.Sum(r => r.RequestSeconds);
            }
        int audiobooks = 0, videos = 0;
        if (all && sections.Count > 0)
        {
            audiobooks = speech is null ? 0 : sections.Select(s => s.ChapterNumber).Distinct().Count();
            videos = 1;
        }
        return new(sections.Count, sheetGuesses, voiceGuesses, sheetImages, images, characters, clips, known + (int)Math.Ceiling(expected * SpeechLengthMargin), current, audiobooks, videos,
            mouths, mouthsKnown + (int)Math.Ceiling(mouthsExpected * SpeechLengthMargin));
    }

    /// <summary>Voices speak at different speeds, so the highest number of seconds is this much above the expected one.</summary>
    const double SpeechLengthMargin = 1.15;

    static bool WantsMotion(MediaJobRequest r) => r is { Kind: MediaJobKind.Video, Mode: VideoMode.MotionClips } or { Kind: MediaJobKind.Everything, Motion: true };

    /// <param name="Actions">What each shot shows when the section has no speech. Otherwise the shot's own lines say it.</param>
    sealed record ClipPlan(IReadOnlyList<Shot> Shots, IReadOnlyList<string> Actions);

    static ClipPlan PlanClips(MediaWork work, MediaWork.Section s, IReadOnlyList<SpeechCue> cues)
    {
        var shots = ShotPlanner.Plan(cues, RenderPlanBuilder.SecondsFor(s.Text, work.Entry(s)?.Speech?.Seconds));
        return new(shots, cues.Count > 0 ? [.. shots.Select(_ => "")] : MediaWork.Beats(s.Text, shots.Count));
    }

    /// <summary>
    /// The first clip to make, or the number of shots when there is none. Each clip starts where the one before ended, so once
    /// one is made again, every later one is too.
    /// </summary>
    static int FirstToMake(MediaWork work, MediaWork.Section s, ClipPlan plan, IMotionClient client, bool recreate)
    {
        // Without a picture there is nothing to animate.
        if (work.Entry(s) is not { } entry || entry.Images.GetValueOrDefault(work.Style)?.File is not { } image) return plan.Shots.Count;
        for (var part = 0; part < plan.Shots.Count; part++)
        {
            var start = part == 0 ? "" : MediaWork.Fitting(entry.ClipPart(work.Style, part - 1))?.AssetId ?? "";
            var hash = MediaWork.ClipHash(client, image.Id, entry.Prompt?.Text ?? "", plan.Shots[part], part, plan.Shots.Count, plan.Actions[part], start);
            if (MediaWork.ShouldMake(entry.ClipPart(work.Style, part), hash, recreate)) return part;
        }
        return plan.Shots.Count;
    }

    /// <summary>true for a made clip with dialogue whose lips weren't matched to the current recording yet.</summary>
    static bool NeedsLips(ParagraphMedia e, ImageStyle style, int part, Shot shot) =>
        shot.HasDialogue && e.Speech?.AssetId is { } speech && MediaWork.Fitting(e.ClipPart(style, part))?.AssetId is { } clip
        && MediaWork.ShouldMake(e.LipPart(style, part), MediaWork.LipHash(clip, speech, shot), false);

    /// <summary>The lip synced clip of a shot, when it belongs to the current clip and recording.</summary>
    static MediaSlot? Synced(ParagraphMedia e, ImageStyle style, int part, Shot shot) =>
        e.Speech?.AssetId is { } speech && MediaWork.Fitting(e.ClipPart(style, part))?.AssetId is { } clip
        && e.LipPart(style, part) is { } lips && lips.IsCurrent(MediaWork.LipHash(clip, speech, shot)) ? lips : null;

    static List<LipReply> RepliesToMake(ParagraphMedia e, ImageStyle style, int part, Shot shot) =>
        Synced(e, style, part, shot)?.AssetId is not { } synced ? []
            : [.. shot.Replies.Where(r => MediaWork.ShouldMake(e.LipReply(style, ParagraphMedia.ReplyKey(part, r.Cue.Quote!.Value)), MediaWork.ReplyHash(synced, e.Speech!.AssetId!, r), false))];

    /// <summary>Who speaks when in a section's recording. Empty when it has none. Times are worked out for recordings that lack them.</summary>
    async Task<IReadOnlyList<SpeechCue>> CuesAsync(MediaWork work, MediaWork.Section s, ISpeechClient? client, CancellationToken ct)
    {
        if (work.Entry(s) is not { Speech: { File: { } file } speech } entry) return [];
        if (entry.Cues is { } known) return known;
        var (lines, pieces) = (work.Lines(s), new List<SpokenPiece>());
        if (client is not null && work.SpokenParts(s, client.Provider) is var parts && speech.IsCurrent(MediaWork.SpeechHash(client, parts)))
            pieces = [.. parts.SelectMany(p => p.Chunk(client.MaxChars))];
        try
        {
            await using var stream = await store.OpenReadAsync(work.Title, file, ct);
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy, ct);
            return SpeechCues.FromRecording(copy.ToArray(), pieces, lines);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return SpeechCues.Spread(lines, speech.Seconds ?? RenderPlanBuilder.ExpectedSpeech(s.Text));
        }
    }

    // Running

    public async Task<MediaJobResult> RunAsync(MediaJobRequest request)
    {
        if (Current is not null) throw new InvalidOperationException("Something is already being created. Wait for it to finish, or stop it first.");
        using var cts = _cts = new CancellationTokenSource();
        Report(new(request, "Getting ready", 0, 0, 0, 0));
        var job = new Run(this, request, cts.Token);
        var task = job.ExecuteAsync();
        _running = task;
        try
        {
            var result = await task;
            log.WriteToLog($"Media: {request.Kind} for {request.Title}: {result.Made} made, {result.Skipped} skipped, {result.Refused} declined, {result.Failed} failed{(result.Completed ? "" : ", stopped")}.");
            return result;
        }
        finally
        {
            _cts = null;
            Report(null);
        }
    }

    public async Task CancelAsync()
    {
        _cts?.Cancel();
        try { await _running; }
        catch (Exception) { /* RunAsync reports it to its own caller. */ }
    }

    void Report(MediaJobState? state)
    {
        Current = state;
        Changed?.Invoke();
    }

    /// <summary>Saves the story, then reads it back, so nothing is made from text that isn't stored (SM20).</summary>
    async Task<MediaWork> PrepareAsync(string title, CancellationToken ct, ImageStyle? style = null)
    {
        await persistence.FlushAsync(title, ct);
        var matched = await index.ReconcileStrictAsync(new Story { Title = title }, ct);
        return MediaWork.Load(await stories.LoadFullStoryAsync(new Story { Title = title }), matched, stories, style);
    }

    static bool Recreates(MediaJobRequest r) => r is { Kind: MediaJobKind.Everything, Recreate: true };
    static bool RecreatesSheets(MediaJobRequest r) => r.Recreate && r.Kind is MediaJobKind.Sheets or MediaJobKind.Everything;
    static bool RecreatesImages(MediaJobRequest r) => r.Recreate && r.Kind is MediaJobKind.Images or MediaJobKind.Everything;

    static List<MediaWork.Section> InScope(MediaWork work, MediaJobRequest request) =>
        request.Kind == MediaJobKind.Sheets ? [] : [.. work.Sections.Where(s => request.Scope.Contains(s.ChapterNumber, s.Sequence))];

    static List<SheetKey> SheetsToMake(MediaWork work, MediaJobRequest request, List<MediaWork.Section> sections) =>
        request.Kind == MediaJobKind.Sheets ? [.. request.Sheets ?? [.. work.AllSheetKeys()]] : [.. sections.SelectMany(work.SheetsFor).Distinct()];

    static List<string> MissingVoices(MediaWork work, List<MediaWork.Section> sections, string provider)
    {
        var names = sections.Where(s => DialogueSplitter.Split(s.Text).Any(p => p.Quote is not null)).SelectMany(s => s.Characters).Distinct()
            .Where(n => work.Index.Voice(n, provider) is null).ToList();
        if (work.Index.Voice(null, provider) is null) names.Insert(0, MediaTextAssistant.Narrator);
        return names;
    }

    // Single actions the Media tab and the editor offer

    /// <summary>Writes descriptions for entities that have none. Makes no images.</summary>
    public async Task<AssistResult<int>> GuessSheetsAsync(string title, IReadOnlyList<SheetKey>? keys, CancellationToken ct = default)
    {
        var work = await PrepareAsync(title, ct);
        var missing = (keys ?? [.. work.AllSheetKeys()]).Where(k => keys is not null || work.Index.Sheet(k) is not { Description.Length: > 0 }).ToList();
        return await GuessSheetsAsync(work, missing, ct);
    }

    async Task<AssistResult<int>> GuessSheetsAsync(MediaWork work, List<SheetKey> missing, CancellationToken ct)
    {
        if (missing.Count == 0) return new(AssistStatus.Ok, 0);
        var guesses = await assistant.GuessSheetsAsync(work.StoryFacts, [.. missing.Select(k => new SheetSubject(k, work.FactsOf(k)))], ct);
        var found = (guesses.Value ?? []).ToDictionary(g => g.Key, g => g.Description);
        await index.UpdateAsync(work.Title, i =>
        {
            foreach (var key in missing)
            {
                // Without a guess, what the author already wrote is used; a name alone still gives the image something.
                var text = found.GetValueOrDefault(key) ?? work.FactsOf(key);
                if (text.Length == 0) text = key.Name;
                if (i.Sheet(key) is not { } sheet) i.Sheets.Add(sheet = new() { Kind = key.Kind, Name = key.Name, Timeline = key.Timeline });
                (sheet.Description, sheet.Origin) = (text.Length > MediaConstants.MaxSheetDescriptionChars ? text[..MediaConstants.MaxSheetDescriptionChars] : text, MediaOrigin.Guessed);
            }
        }, ct);
        return new(guesses.Status, found.Count, guesses.Message);
    }

    public async Task<AssistResult<int>> GuessVoicesAsync(string title, CancellationToken ct = default)
    {
        if (await clients.GetSpeechAsync() is not { } speech) return new(AssistStatus.Failed, 0, "Speech is off. Turn it on in Settings.");
        var work = await PrepareAsync(title, ct);
        var names = (work.Story.Character ?? []).Select(c => c.CharacterName).Where(n => work.Index.Voice(n, speech.Provider) is null).ToList();
        if (work.Index.Voice(null, speech.Provider) is null) names.Insert(0, MediaTextAssistant.Narrator);
        return await GuessVoicesAsync(work, names, speech, ct);
    }

    async Task<AssistResult<int>> GuessVoicesAsync(MediaWork work, List<string> names, ISpeechClient speech, CancellationToken ct)
    {
        if (names.Count == 0) return new(AssistStatus.Ok, 0);
        var voices = await speech.ListVoicesAsync(ct);
        if (voices.Count == 0) return new(AssistStatus.Failed, 0, "The speech provider offers no voices for this key.");
        var guesses = await assistant.GuessVoicesAsync([.. names.Select(n => (n, n == MediaTextAssistant.Narrator ? "Reads everything that isn't dialogue." : work.CharacterFacts(n, null)))], voices, ct);
        var found = (guesses.Value ?? []).ToDictionary(g => g.Speaker, g => g.Voice);
        await index.UpdateAsync(work.Title, i =>
        {
            foreach (var name in names)
            {
                // A character without a guess is read by the narrator, so only the narrator needs a fallback.
                var voice = found.GetValueOrDefault(name) ?? (name == MediaTextAssistant.Narrator ? voices[0] : null);
                if (voice is null) continue;
                i.SetVoice(name == MediaTextAssistant.Narrator ? null : name, speech.Provider, new(speech.Provider, voice.VoiceId, voice.Name, MediaOrigin.Guessed));
            }
        }, ct);
        return new(guesses.Status, found.Count, guesses.Message);
    }

    /// <summary>Writes a new guiding prompt for one section.</summary>
    public async Task<AssistResult<string>> SuggestPromptAsync(string title, int chapter, int sequence, CancellationToken ct = default)
    {
        var work = await PrepareAsync(title, ct);
        return work.Sections.FirstOrDefault(s => s.ChapterNumber == chapter && s.Sequence == sequence) is { } section
            ? await SuggestAsync(work, section, ct) : new(AssistStatus.Failed, null, "This section has no text yet.");
    }

    async Task<AssistResult<string>> SuggestAsync(MediaWork work, MediaWork.Section s, CancellationToken ct)
    {
        string Look(SheetKey k) => $"{k.Name}: {(work.Index.Sheet(k)?.Description is { Length: > 0 } d ? d : work.FactsOf(k))}";
        var keys = work.SheetsFor(s).ToList();
        var result = await assistant.SuggestImagePromptAsync(s.Text, string.Join("\n", keys.Where(k => k.Kind == MediaEntityKind.Character).Select(Look)),
            string.Join("\n", keys.Where(k => k.Kind == MediaEntityKind.Location).Select(Look)), string.Join("\n", keys.Where(k => k.Kind == MediaEntityKind.Timeline).Select(Look)), s.Previous, ct);
        // Without a chat model the section itself is the prompt.
        var text = result.Value ?? (s.Text.Length > 600 ? s.Text[..600] : s.Text);
        await SetPromptAsync(work.Title, s.ChapterNumber, s.Sequence, s.Text, text, MediaOrigin.Guessed, ct);
        return result with { Value = text };
    }

    public Task SetPromptAsync(string title, int chapter, int sequence, string sectionText, string prompt, MediaOrigin origin, CancellationToken ct = default) =>
        index.UpdateAsync(title, i =>
        {
            var entry = EntryFor(i, chapter, sequence, sectionText);
            entry.Prompt = new() { Text = prompt.Length > MediaConstants.MaxPromptChars ? prompt[..MediaConstants.MaxPromptChars] : prompt, Origin = origin, TextHash = entry.TextHash };
        }, ct);

    public static ParagraphMedia EntryFor(MediaIndex i, int chapter, int sequence, string text)
    {
        if (i.At(chapter, sequence) is { } found) return found;
        var entry = new ParagraphMedia { Chapter = chapter, Sequence = sequence, SourceText = text, TextHash = MediaHash.OfText(text) };
        i.Paragraphs.Add(entry);
        return entry;
    }

    static MediaSlot SlotOf(Dictionary<ImageStyle, MediaSlot> slots, ImageStyle style) => slots.TryGetValue(style, out var s) ? s : slots[style] = new();

    /// <summary>One job from start to finish.</summary>
    sealed class Run(MediaJobService owner, MediaJobRequest request, CancellationToken ct)
    {
        int _made, _skipped, _refused, _failed, _inARow, _phase, _phases;
        bool _motion, _overLimit;
        string? _lastFailure;
        string? _stopped;
        readonly List<string> _outputs = [], _notes = [];
        readonly MediaIndexService _index = owner.Index;
        MediaWork _work = null!;

        public async Task<MediaJobResult> ExecuteAsync()
        {
            try
            {
                var can = await owner.Settings.GetCapabilitiesAsync();
                var allowed = request.Kind == MediaJobKind.Audiobook ? can.Speech : can.Images;
                if (!allowed) return Result("This feature is off. Turn it on in Settings.");
                string? container = null, audio = null;
                var all = request.Kind == MediaJobKind.Everything;
                if (request.Kind is MediaJobKind.Audiobook or MediaJobKind.Video or MediaJobKind.Everything)
                {
                    // Checked before anything is paid for.
                    var support = await owner.Renderer.GetSupportAsync();
                    container = request.Kind == MediaJobKind.Audiobook ? support.AudioContainer : support.VideoContainer;
                    if (container is null) return Result(request.Kind == MediaJobKind.Audiobook ? "This device can't encode audio." : "This device can't encode video.");
                    audio = support.AudioContainer;
                }

                _work = await owner.PrepareAsync(request.Title, ct, request.Style);
                var sections = InScope(_work, request);
                if (request.Kind != MediaJobKind.Sheets && sections.Count == 0) return Result("There is no text to work from.");

                var speech = request.Kind is MediaJobKind.Audiobook or MediaJobKind.Video or MediaJobKind.Everything ? await owner.Clients.GetSpeechAsync() : null;
                var motion = WantsMotion(request) ? await owner.Clients.GetMotionAsync() : null;
                _motion = all ? motion is not null : request.Mode == VideoMode.MotionClips && motion is not null;
                var lips = motion is not null && speech is not null ? await owner.Clients.GetLipSyncAsync() : null;
                if (all) _phases = 1 + (speech is null ? 0 : 1) + (motion is null ? 0 : 1) + (lips is null ? 0 : 1) + 1;

                if (request.Kind != MediaJobKind.Audiobook) { Phase(); await ImagesAsync(sections); }
                if (_stopped is null && speech is not null) { Phase(); await SpeechAsync(sections, speech); }
                if (all && speech is null) _notes.Add("Speech is off, so the video is silent and there is no audiobook.");
                if (_stopped is null && (all || request is { Kind: MediaJobKind.Video, Mode: VideoMode.MotionClips }))
                {
                    if (motion is not null) { Phase(); await ClipsAsync(sections, motion); }
                    if (_stopped is null && lips is not null) { Phase(); await LipsAsync(sections, lips); }
                    else if (!all) _notes.Add("Motion clips are off, so still images were used.");
                }
                if (_stopped is null && container is not null)
                {
                    Phase();
                    if (all) await EverythingFilesAsync(sections, container, audio, speech is not null);
                    else await FilesAsync(sections, container);
                }
                return Result(_stopped);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { return Result("Stopped. Everything finished so far is kept."); }
            catch (Exception ex)
            {
                owner.Log.WriteToLog($"Media: {request.Kind} stopped ({ex.GetType().Name}): {ex.Message}");
                return Result(ex is Knowledge.StorageQuotaExceededException ? "Storage is full. Everything finished so far is kept." : ex.Message);
            }
        }

        /// <summary>Says once what the AI didn't do. Without a model there is one reason for everything.</summary>
        void Note<T>(AssistResult<T> result, string text)
        {
            if (result.Ok) return;
            if (result.Status == AssistStatus.NoChatModel)
                text = "No AI model is set up, so your own descriptions and text were used as they are. Choose a model in Settings for better prompts and voices.";
            lock (_notes) if (!_notes.Contains(text)) _notes.Add(text);
        }

        MediaJobResult Result(string? stopped)
        {
            // "3 failed" alone gives nobody a way to fix it.
            if (_lastFailure is { } why && stopped?.Contains(why) != true) _notes.Add("The last error was: " + why);
            return new(stopped is null, stopped, _made, _skipped, _refused, _failed, _outputs, _notes, _overLimit);
        }

        void Step(string stage, int done, int total) => owner.Report(new(request, stage, done, total, _refused, _failed, _phases == 0 ? 0 : _phase, _phases));

        void Phase() { if (_phases > 0) _phase = Math.Min(_phase + 1, _phases); }

        async Task RefreshAsync() => _work = MediaWork.Load(_work.Story, await _index.ReconcileAsync(new Story { Title = _work.Title }, ct), owner.Stories, _work.Style);

        // Images

        async Task ImagesAsync(List<MediaWork.Section> sections)
        {
            var client = await owner.Clients.GetImageAsync() ?? throw new InvalidOperationException("Images are off. Turn them on in Settings.");
            var keys = SheetsToMake(_work, request, sections);
            var missing = keys.Where(k => _work.Index.Sheet(k) is not { Description.Length: > 0 }).ToList();
            if (missing.Count > 0)
            {
                Step("Describing characters and places", 0, missing.Count);
                var guess = await owner.GuessSheetsAsync(_work, missing, ct);
                Note(guess, "The AI couldn't describe every character and place, so your own descriptions were used.");
                await RefreshAsync();
            }

            var style = _work.Style;
            var sheets = keys.Select(_work.Index.Sheet).OfType<MediaSheet>().DistinctBy(s => s.Key)
                .Where(s => MediaWork.ShouldMake(s.Images.GetValueOrDefault(style), MediaWork.SheetHash(client, s, style), RecreatesSheets(request))).ToList();
            if (request.Kind == MediaJobKind.Sheets) _skipped += keys.Count - sheets.Count;
            await ForgetErrorsAsync(i => keys.Select(i.Sheet).OfType<MediaSheet>().Select(s => (s.Images.GetValueOrDefault(style), MediaWork.SheetHash(client, s, style))));
            await EachAsync("Drawing reference sheets", sheets, MediaConstants.ImageConcurrency, async sheet =>
            {
                var (key, hash) = (sheet.Key, MediaWork.SheetHash(client, sheet, style));
                var outcome = await client.CreateAsync(new(MediaWork.SheetPrompt(sheet, style), []), ct);
                return await KeepAsync(outcome, MediaIndex.Owners.Sheet(key, style), hash, null, i => i.Sheet(key) is { } s ? SlotOf(s.Images, style) : new());
            });
            if (_stopped is not null || request.Kind == MediaJobKind.Sheets) return;
            await RefreshAsync();

            var prompts = sections.Where(_work.NeedsPrompt).ToList();
            await AssistAsync("Writing image prompts", prompts, async s =>
                Note(await owner.SuggestAsync(_work, s, ct), "Some image prompts were taken straight from the text, because the AI didn't answer."));
            if (prompts.Count > 0) await RefreshAsync();

            var recreate = RecreatesImages(request);
            var work = _work;
            var todo = sections.Where(s => MediaWork.ShouldMake(work.Entry(s)?.Images.GetValueOrDefault(style), work.ImageHash(s, work.Entry(s)?.Prompt?.Text ?? "", client), recreate)).ToList();
            _skipped += sections.Count - todo.Count;
            await ForgetErrorsAsync(_ => sections.Select(s => (work.Entry(s)?.Images.GetValueOrDefault(style), work.ImageHash(s, work.Entry(s)?.Prompt?.Text ?? "", client))));
            await EachAsync("Drawing images", todo, MediaConstants.ImageConcurrency, async s =>
            {
                var entry = work.Entry(s)!;
                var prompt = entry.Prompt?.Text ?? "";
                var (pictures, words) = work.References(s, client);
                var references = new List<ReferenceImage>();
                foreach (var p in pictures) references.Add(new(p.Name, await ReadAsync(p.Images[style].File!)));
                var outcome = await client.CreateAsync(new(work.ImagePrompt(prompt, pictures, words), references), ct);
                return await KeepAsync(outcome, MediaIndex.Owners.Image(entry.Key, style), work.ImageHash(s, prompt, client), null,
                    i => i.Paragraphs.FirstOrDefault(p => p.Key == entry.Key) is { } e ? SlotOf(e.Images, style) : new());
            });
        }

        // Speech

        async Task SpeechAsync(List<MediaWork.Section> sections, ISpeechClient client)
        {
            await RefreshAsync();
            var missing = MissingVoices(_work, sections, client.Provider);
            if (missing.Count > 0)
            {
                Step("Choosing voices", 0, missing.Count);
                var guess = await owner.GuessVoicesAsync(_work, missing, client, ct);
                Note(guess, "The AI couldn't choose every voice, so the narrator reads those characters.");
                await RefreshAsync();
            }

            var ask = sections.Where(_work.NeedsSpeakers).ToList();
            await AssistAsync("Working out who is speaking", ask, async s =>
            {
                var answer = await owner.Assistant.AssignSpeakersAsync(DialogueSplitter.Number(s.Text), s.Characters, ct);
                Note(answer, "The AI couldn't tell who is speaking in every section, so the narrator reads those.");
                // Only a real answer is stored, so a failed one is asked again next time.
                if (answer.Value is { } speakers)
                    await _index.UpdateAsync(_work.Title, i => EntryFor(i, s.ChapterNumber, s.Sequence, s.Text).Script = new() { TextHash = MediaHash.OfText(s.Text), Speakers = speakers }, ct);
            });
            await RefreshAsync();

            var work = _work;
            var todo = sections.Select(s => (Section: s, Parts: work.SpokenParts(s, client.Provider))).Where(x => x.Parts.Count > 0)
                .Where(x => MediaWork.ShouldMake(work.Entry(x.Section)?.Speech, MediaWork.SpeechHash(client, x.Parts), Recreates(request))).ToList();
            if (request.Kind == MediaJobKind.Audiobook) _skipped += sections.Count - todo.Count;
            // Every entry exists before the parallel part, so nothing adds to the list while another item reads it.
            await _index.UpdateAsync(work.Title, i => { foreach (var x in todo) EntryFor(i, x.Section.ChapterNumber, x.Section.Sequence, x.Section.Text); }, ct);
            await EachAsync("Recording speech", todo, MediaConstants.SpeechConcurrency, async x =>
            {
                var (s, parts) = x;
                var hash = MediaWork.SpeechHash(client, parts);
                var sounds = new List<SpokenAudio>();
                var pieces = parts.SelectMany(p => p.Chunk(client.MaxChars)).ToList();
                var key = work.Entry(s)!.Key;
                MediaSlot Slot(MediaIndex i) => i.Paragraphs.FirstOrDefault(p => p.Key == key) is { } e ? e.Speech ??= new() : new();
                for (var n = 0; n < pieces.Count; n++)
                {
                    var said = await client.SpeakAsync(new(pieces[n].Voice.VoiceId, pieces[n].Text.Trim(), n > 0 ? pieces[n - 1].Text : null, n + 1 < pieces.Count ? pieces[n + 1].Text : null), ct);
                    // A recording with a hole in it would mislead, so one missing part fails the section.
                    if (said.Kind != MediaOutcomeKind.Ok) return await KeepAsync(new(said.Kind, null, said.Message, said.Stops), MediaIndex.Owners.Speech(key), hash, null, Slot);
                    sounds.Add(said.Value!);
                }
                // Each piece keeps its length, so the provider's character times still fit.
                var whole = WavFile.Join([.. sounds.Select(x => SpeechLevel.Match(x.Audio.Data))], SpeechCues.Gap);
                var kept = await KeepAsync(MediaOutcome<MediaBytes>.Ok(new("audio/wav", whole)), MediaIndex.Owners.Speech(key), hash, WavFile.Seconds(whole), Slot);
                if (kept == MediaOutcomeKind.Ok)
                {
                    var cues = SpeechCues.FromPieces(pieces, [.. sounds.Select(x => WavFile.Seconds(x.Audio.Data))], sounds);
                    await _index.UpdateAsync(work.Title, i => SetTiming(i, key, cues), CancellationToken.None);
                }
                return kept;
            });
        }

        // Motion clips

        async Task ClipsAsync(List<MediaWork.Section> sections, IMotionClient client)
        {
            await RefreshAsync();
            var speech = await owner.Clients.GetSpeechAsync();
            await _index.UpdateAsync(_work.Title, await TimesAsync(sections, speech), ct);
            await RefreshAsync();
            var (work, style) = (_work, _work.Style);
            var todo = new List<(ParagraphMedia Entry, MediaFile Image, int Part, ClipPlan Plan)>();
            foreach (var s in sections)
            {
                if (work.Entry(s) is not { } entry || entry.Images.GetValueOrDefault(style)?.File is not { } image) continue;
                var plan = PlanClips(work, s, entry.Cues ?? []);
                for (var part = FirstToMake(work, s, plan, client, Recreates(request)); part < plan.Shots.Count; part++) todo.Add((entry, image, part, plan));
            }
            // The estimate had to guess how long new speech would be. Now it is known, and the clips cost the most (SM28).
            var seconds = todo.Sum(c => c.Plan.Shots[c.Part].RequestSeconds);
            if (request.MotionSecondsLimit is { } limit && seconds > limit)
            {
                _overLimit = true;
                _stopped = $"Stopped before animating: the speech needs {todo.Count} motion clips with {seconds} seconds of video, and you agreed to at most {limit}. "
                    + "The images and recordings are kept. Run it again for only what is missing to see the new numbers.";
                return;
            }
            // The picture that follows each clip, by the clip's asset ID, so a chain is read once.
            var after = new Dictionary<string, MediaBytes?>();
            await EachAsync("Animating", todo, 1, async c =>
            {
                var (shot, prompt) = (c.Plan.Shots[c.Part], c.Entry.Prompt?.Text ?? "");
                if (c.Part > 0) await RefreshAsync();
                var (first, start, continues) = await StartAsync(c.Entry.Key, c.Image, c.Part, c.Plan);
                var hash = MediaWork.ClipHash(client, c.Image.Id, prompt, shot, c.Part, c.Plan.Shots.Count, c.Plan.Actions[c.Part], start);
                var outcome = await client.AnimateAsync(new(first, MediaWork.MotionPrompt(prompt, style, shot, c.Plan.Actions[c.Part], continues), shot.RequestSeconds), ct);
                return await KeepAsync(outcome, MediaIndex.Owners.Clip(c.Entry.Key, style, c.Part), hash, shot.RequestSeconds,
                    i => i.Paragraphs.FirstOrDefault(p => p.Key == c.Entry.Key) is { } e ? e.ClipSlot(style, c.Part) : new());
            });
            if (_refused + _failed > 0) _notes.Add("Where a clip is missing, the still image is shown.");

            // The picture a clip starts from: where the clip before it ends, in the colours of the section's own image (SM29).
            async Task<(MediaBytes First, string Id, bool Continues)> StartAsync(string key, MediaFile image, int part, ClipPlan plan)
            {
                var slot = part == 0 ? null : MediaWork.Fitting(_work.Index.Paragraphs.FirstOrDefault(p => p.Key == key)?.ClipPart(style, part - 1));
                if (slot is not { AssetId: { } id, File: { } previous }) return (await ReadAsync(image), "", false);
                if (!after.TryGetValue(id, out var frame))
                {
                    // Worked out from the section's image on, so it is also right when an earlier run made the clips before this one.
                    var (from, _, _) = await StartAsync(key, image, part - 1, plan);
                    after[id] = frame = await LastFrameAsync(previous, plan.Shots[part - 1].Seconds, from);
                }
                // The ID is part of the hash even when the frame can't be read; otherwise the next run would pay for this clip again.
                return frame is null ? (await ReadAsync(image), id, false) : (frame, id, true);
            }
        }

        /// <summary>
        /// Matches the mouths in clips with dialogue to the recording (SM30). The clips stay as they are, because later ones start
        /// from them. Without it a clip is still good enough to show, so trouble here never costs the user their video.
        /// </summary>
        async Task LipsAsync(List<MediaWork.Section> sections, ILipSyncClient client)
        {
            await RefreshAsync();
            var style = _work.Style;
            IEnumerable<(ParagraphMedia Entry, int Part, Shot Shot)> Shots() => sections.Where(s => _work.Entry(s) is not null)
                .SelectMany(s => PlanClips(_work, s, _work.Entry(s)!.Cues ?? []).Shots.Index().Select(x => (_work.Entry(s)!, x.Index, x.Item)));
            var todo = Shots().Where(x => NeedsLips(x.Entry, style, x.Part, x.Shot)).ToList();
            // Those cut from a clip that is matched first. The others are found after that.
            var again = todo.Select(c => (c.Entry.Key, c.Part)).ToHashSet();
            var replies = Shots().Sum(x => (again.Contains((x.Entry.Key, x.Part)) ? x.Shot.Replies : RepliesToMake(x.Entry, style, x.Part, x.Shot)).Sum(r => r.RequestSeconds));
            var seconds = todo.Sum(c => c.Shot.RequestSeconds) + replies;
            if (request.LipSyncSecondsLimit is { } limit && seconds > limit)
            {
                _overLimit = true;
                _stopped = $"Stopped before matching lips: {seconds} seconds of video need it, and you agreed to at most {limit}. "
                    + "Everything finished so far is kept. Run it again for only what is missing to see the new numbers.";
                return;
            }
            var before = _refused + _failed;
            await EachAsync("Matching lips", todo, MediaConstants.LipSyncConcurrency, async c =>
            {
                var clip = c.Entry.ClipPart(style, c.Part)!;
                // Only one person. The provider finds the speaker itself, and gives a second voice to the same mouth.
                var voice = WavFile.Only((await ReadAsync(c.Entry.Speech!.File!)).Data, c.Shot.Start, c.Shot.Seconds, c.Shot.LipCues.Select(x => (x.Start, x.End)));
                var outcome = await client.SyncAsync(new(await ReadAsync(clip.File!), new("audio/wav", voice)), ct);
                return await KeepAsync(outcome, MediaIndex.Owners.Lips(c.Entry.Key, style, c.Part), MediaWork.LipHash(clip.AssetId!, c.Entry.Speech!.AssetId!, c.Shot), clip.Seconds,
                    i => i.Paragraphs.FirstOrDefault(p => p.Key == c.Entry.Key) is { } e ? e.LipSlot(style, c.Part) : new());
            });
            if (_stopped is null)
            {
                await RefreshAsync();
                var pieces = Shots().SelectMany(x => RepliesToMake(x.Entry, style, x.Part, x.Shot).Select(r => (x.Entry, x.Part, x.Shot, Reply: r))).ToList();
                await EachAsync("Matching lips in short replies", pieces, MediaConstants.LipSyncConcurrency, async c =>
                {
                    var (synced, speech, at) = (Synced(c.Entry, style, c.Part, c.Shot)!, c.Entry.Speech!, ParagraphMedia.ReplyKey(c.Part, c.Reply.Cue.Quote!.Value));
                    var piece = await CutAsync(synced.File!, c.Reply.Start - c.Shot.Start, c.Reply.Seconds);
                    var voice = WavFile.Only((await ReadAsync(speech.File!)).Data, c.Reply.Start, c.Reply.Seconds, [(c.Reply.Cue.Start, c.Reply.Cue.End)]);
                    var outcome = piece is null ? MediaOutcome<MediaBytes>.Failed("A piece of a clip couldn't be cut out.") : await client.SyncAsync(new(piece, new("audio/wav", voice)), ct);
                    return await KeepAsync(outcome, MediaIndex.Owners.Reply(c.Entry.Key, style, at), MediaWork.ReplyHash(synced.AssetId!, speech.AssetId!, c.Reply), c.Reply.Seconds,
                        i => i.Paragraphs.FirstOrDefault(p => p.Key == c.Entry.Key) is { } e ? e.LipReplySlot(style, at) : new());
                });
            }
            if (_refused + _failed == before) return;
            _notes.Add("Where the lips couldn't be matched to the voices, the clip is shown as it was made.");
            _stopped = null;
        }

        /// <summary>Works out the speaker times of older recordings, and saves them so the shots stay the same from now on.</summary>
        async Task<Action<MediaIndex>> TimesAsync(List<MediaWork.Section> sections, ISpeechClient? speech)
        {
            var found = new List<(string Key, IReadOnlyList<SpeechCue> Cues)>();
            foreach (var s in sections)
                if (_work.Entry(s) is { Speech.AssetId: not null, Cues: null } entry) found.Add((entry.Key, await owner.CuesAsync(_work, s, speech, ct)));
            return i => { foreach (var (key, cues) in found) SetTiming(i, key, cues); };
        }

        static void SetTiming(MediaIndex index, string key, IReadOnlyList<SpeechCue> cues)
        {
            if (index.Paragraphs.FirstOrDefault(p => p.Key == key) is { Speech.AssetId: { } id } entry) entry.Timing = new(id, cues);
        }

        async Task<MediaBytes?> CutAsync(MediaFile clip, double from, double seconds)
        {
            var url = await owner.Store.GetUrlAsync(_work.Title, clip, ct);
            try { return await owner.Renderer.CutAsync(url, from, seconds, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                owner.Log.WriteToLog($"Media: a piece of a clip couldn't be cut out ({ex.GetType().Name}).");
                return null;
            }
            finally { owner.Store.ReleaseUrl(url); }
        }

        /// <summary>The last frame shown of a made clip, so the next clip carries on from it. null when it can't be read.</summary>
        async Task<MediaBytes?> LastFrameAsync(MediaFile clip, double seconds, MediaBytes start)
        {
            var url = await owner.Store.GetUrlAsync(_work.Title, clip, ct);
            try { return await owner.Renderer.LastFrameAsync(url, seconds, start, ct); }
            catch (Exception ex) when (ex is not OperationCanceledException) { return null; }
            finally { owner.Store.ReleaseUrl(url); }
        }

        // Finished files

        async Task FilesAsync(List<MediaWork.Section> sections, string container)
        {
            await RefreshAsync();
            var silent = sections.Where(s => _work.Entry(s)?.Speech?.AssetId is null).ToList();
            if (request.Kind == MediaJobKind.Audiobook)
            {
                if (silent.Count > 0)
                {
                    _stopped = "The audiobook wasn't made, because some sections have no speech: " + Names(silent) + ". Run it again to try those.";
                    return;
                }
                var wholeChapters = request.Scope.Sections is null;
                foreach (var group in sections.GroupBy(s => wholeChapters ? s.ChapterNumber : 0))
                    await FileAsync([.. group], container, wholeChapters ? $"Chapter {group.Key}" : Selection(sections), MediaOutputKind.Audiobook);
                return;
            }
            await VideoAsync(sections, container, silent, null);
        }

        /// <summary>Create all media: one audiobook per chapter when every section has speech, then one video (BM-D8, BM-D10).</summary>
        async Task EverythingFilesAsync(List<MediaWork.Section> sections, string container, string? audio, bool speaking)
        {
            await RefreshAsync();
            var silent = sections.Where(s => _work.Entry(s)?.Speech?.AssetId is null).ToList();
            var group = $"everything:{Scope()}:{_work.Style}";
            if (!speaking) { }
            else if (silent.Count > 0) _notes.Add("The audiobook wasn't made, because some sections have no speech: " + Names(silent) + ". Run it again to try those.");
            else if (audio is null) _notes.Add("This device can't encode audio, so there is no audiobook.");
            else
                foreach (var chapter in sections.GroupBy(s => s.ChapterNumber))
                {
                    await FileAsync([.. chapter], audio, $"Chapter {chapter.Key}", MediaOutputKind.Audiobook, $"{group}:audio:{chapter.Key}");
                    if (_stopped is not null) return;
                }
            await VideoAsync(sections, container, speaking ? silent : [], group + ":video");
        }

        string Scope() => request.Scope switch
        {
            { Sections: not null } => "s" + string.Join(".", request.Scope.Sections.Select(x => $"{x.Chapter}-{x.Sequence}")),
            { Chapters: not null } => "c" + string.Join(".", request.Scope.Chapters),
            _ => "story",
        };

        async Task VideoAsync(List<MediaWork.Section> sections, string container, List<MediaWork.Section> silent, string? group)
        {
            if (silent.Count > 0 && silent.Count < sections.Count) _notes.Add("These sections are silent: " + Names(silent) + ".");
            var bare = sections.Where(s => _work.Entry(s)?.Images.GetValueOrDefault(_work.Style)?.AssetId is null).ToList();
            if (bare.Count > 0) _notes.Add("These sections have no image of their own: " + Names(bare) + ".");
            var what = request.Scope switch
            {
                { Sections: not null } => Selection(sections),
                { Chapters: [var only] } => $"Chapter {only}",
                { Chapters: not null } => "Selected chapters",
                _ => "Complete story",
            };
            await FileAsync(sections, container, $"{what} ({StyleName(_work.Style)}{(_motion ? ", motion" : "")})", MediaOutputKind.Video, group);
        }

        /// <summary>Names a file by what is in it, so files from several selections can be told apart.</summary>
        static string Selection(List<MediaWork.Section> sections) => sections is [var one] ? $"Chapter {one.ChapterNumber} section {one.Sequence}"
            : sections.Select(s => s.ChapterNumber).Distinct().Count() == 1 ? $"Chapter {sections[0].ChapterNumber} sections {string.Join(" ", sections.Take(8).Select(s => s.Sequence))}{(sections.Count > 8 ? " and more" : "")}"
            : $"{sections.Count} selected sections";

        static string StyleName(ImageStyle style) => style == ImageStyle.Sketch ? "Storyboard" : style.ToString();

        static string Names(List<MediaWork.Section> sections) =>
            string.Join(", ", sections.Take(5).Select(s => $"chapter {s.ChapterNumber} section {s.Sequence}")) + (sections.Count > 5 ? $" and {sections.Count - 5} more" : "");

        async Task FileAsync(List<MediaWork.Section> sections, string container, string what, MediaOutputKind kind, string? group = null)
        {
            var urls = new List<string>();
            async Task<string?> Url(MediaSlot? slot)
            {
                if (slot?.File is not { } file) return null;
                var url = await owner.Store.GetUrlAsync(_work.Title, file, ct);
                urls.Add(url);
                return url;
            }
            // One for each shot, at its own time. A clip that wasn't made leaves its time to the still image.
            async Task<List<RenderClip>?> Clips(ParagraphMedia? e, MediaWork.Section s)
            {
                if (e is null) return null;
                var list = new List<RenderClip>();
                foreach (var (part, shot) in PlanClips(_work, s, e.Cues ?? []).Shots.Index())
                {
                    var clip = MediaWork.Fitting(e.ClipPart(_work.Style, part));
                    var synced = Synced(e, _work.Style, part, shot);
                    var (url, at) = (await Url(synced ?? clip), shot.Start);
                    foreach (var r in synced is null ? [] : shot.Replies)
                    {
                        if (e.LipReply(_work.Style, ParagraphMedia.ReplyKey(part, r.Cue.Quote!.Value)) is not { } reply || !reply.IsCurrent(MediaWork.ReplyHash(synced.AssetId!, e.Speech!.AssetId!, r))) continue;
                        // Over the clip, which goes on after it as if it had never stopped.
                        if (r.Start > at + 1e-6) list.Add(new(url, at, r.Start - at, at - shot.Start));
                        list.Add(new(await Url(reply), r.Start, r.Seconds));
                        at = r.Start + r.Seconds;
                    }
                    if (shot.End > at + 1e-6) list.Add(new(url, at, shot.End - at, at - shot.Start));
                }
                return list;
            }
            var output = MediaFile.New(MediaFolder.Outputs, container);
            try
            {
                var rows = new List<RenderSection>();
                foreach (var s in sections)
                {
                    var e = _work.Entry(s);
                    var video = kind == MediaOutputKind.Video;
                    rows.Add(new(s.ChapterNumber, $"Chapter {s.ChapterNumber}", s.Text, video ? await Url(e?.Images.GetValueOrDefault(_work.Style)) : null,
                        video && _motion ? await Clips(e, s) : null, await Url(e?.Speech), e?.Speech?.Seconds));
                }
                var plan = kind == MediaOutputKind.Video ? RenderPlanBuilder.Video(rows, container) : RenderPlanBuilder.Audiobook(rows, container);
                var stage = kind == MediaOutputKind.Video ? "Putting the video together" : "Putting the audiobook together";
                Step(stage, 0, 100);
                await using var sink = await owner.Store.CreateSinkAsync(_work.Title, output, ct);
                var seconds = await owner.Renderer.RenderAsync(plan, sink, new Direct(f => Step(stage, (int)(f * 100), 100)), ct);
                var bytes = await sink.CommitAsync();
                var replaced = new List<MediaOutput>();
                await _index.UpdateAsync(_work.Title, i =>
                {
                    // The new file is saved first, so an older one is only removed once it has a replacement (BM-D11).
                    if (group is not null) { replaced.AddRange(i.Outputs.Where(o => o.Group == group)); i.Outputs.RemoveAll(o => o.Group == group); }
                    i.Outputs.Insert(0, new()
                    {
                        Id = output.Id, Ext = container, Kind = kind, Seconds = seconds, Bytes = bytes, CreatedUtc = DateTimeOffset.UtcNow,
                        FileName = $"{_work.Title} - {what}.{container}", Group = group,
                    });
                }, CancellationToken.None);
                foreach (var old in replaced)
                    try { await owner.Store.DeleteAsync(_work.Title, old.File, CancellationToken.None); }
                    catch (Exception ex) { owner.Log.WriteToLog($"Media: couldn't delete a replaced file ({ex.GetType().Name})."); }
                _outputs.Add(output.Id);
            }
            finally { urls.ForEach(owner.Store.ReleaseUrl); }
        }

        // Shared steps

        sealed class Direct(Action<double> report) : IProgress<double> { public void Report(double value) => report(value); }

        async Task<MediaBytes> ReadAsync(MediaFile file)
        {
            await using var stream = await owner.Store.OpenReadAsync(_work.Title, file, ct);
            using var copy = new MemoryStream();
            await stream.CopyToAsync(copy, ct);
            return new(file.ContentType, copy.ToArray());
        }

        /// <summary>Stores a result, or notes why there is none. A failure never touches the file that was there before (SM6).</summary>
        async Task<MediaOutcomeKind> KeepAsync(MediaOutcome<MediaBytes> outcome, string name, string hash, double? seconds, Func<MediaIndex, MediaSlot> slot)
        {
            var error = outcome.Message;
            if (outcome is { Kind: MediaOutcomeKind.Ok, Value: { } media })
            {
                try
                {
                    await _index.AddAssetAsync(_work.Title, name, media, hash, seconds, slot, ct);
                    return MediaOutcomeKind.Ok;
                }
                catch (InvalidDataException ex) { error = ex.Message; }
            }
            var state = outcome.Kind == MediaOutcomeKind.Refused ? MediaFailureState.Refused : MediaFailureState.Failed;
            await _index.UpdateAsync(_work.Title, i => slot(i).LastError = new(state, hash, error ?? "It didn't work."), CancellationToken.None);
            if (state == MediaFailureState.Failed) _lastFailure = error;
            if (outcome.Stops) _stopped ??= error;
            return state == MediaFailureState.Refused ? MediaOutcomeKind.Refused : MediaOutcomeKind.Failed;
        }

        /// <summary>Asks the chat model about several sections at once; one at a time, a novel would take hours.</summary>
        async Task AssistAsync(string stage, List<MediaWork.Section> sections, Func<MediaWork.Section, Task> ask)
        {
            if (sections.Count == 0) return;
            // Every entry exists first, so nothing adds to the list while another request reads it.
            await _index.UpdateAsync(_work.Title, i => { foreach (var s in sections) EntryFor(i, s.ChapterNumber, s.Sequence, s.Text); }, ct);
            var done = 0;
            Step(stage, 0, sections.Count);
            using var slots = new SemaphoreSlim(MediaConstants.AssistConcurrency);
            var tasks = new List<Task>();
            foreach (var s in sections)
            {
                await slots.WaitAsync(ct);
                tasks.Add(One(s));
            }
            await Task.WhenAll(tasks);

            async Task One(MediaWork.Section s)
            {
                try
                {
                    await ask(s);
                    Step(stage, Interlocked.Increment(ref done), sections.Count);
                }
                finally { slots.Release(); }
            }
        }

        /// <summary>An old failure, such as a wrong model name since corrected, says nothing about an image that is up to date.</summary>
        async Task ForgetErrorsAsync(Func<MediaIndex, IEnumerable<(MediaSlot? Slot, string Hash)>> slots)
        {
            if (slots(_work.Index).Any(x => x.Slot is { LastError: not null } s && s.IsCurrent(x.Hash)))
                await _index.UpdateAsync(_work.Title, i => { foreach (var (slot, hash) in slots(i)) if (slot?.IsCurrent(hash) == true) slot.LastError = null; }, ct);
        }

        async Task EachAsync<T>(string stage, List<T> items, int concurrency, Func<T, Task<MediaOutcomeKind>> make)
        {
            if (items.Count == 0) return;
            var done = 0;
            Step(stage, 0, items.Count);
            using var slots = new SemaphoreSlim(concurrency);
            var tasks = new List<Task>();
            foreach (var item in items)
            {
                await slots.WaitAsync(ct);
                if (_stopped is not null) { slots.Release(); break; }
                tasks.Add(One(item));
            }
            await Task.WhenAll(tasks);

            async Task One(T item)
            {
                try
                {
                    switch (await make(item))
                    {
                        case MediaOutcomeKind.Ok: Interlocked.Increment(ref _made); Interlocked.Exchange(ref _inARow, 0); break;
                        case MediaOutcomeKind.Refused: Interlocked.Increment(ref _refused); Interlocked.Exchange(ref _inARow, 0); break;
                        default:
                            Interlocked.Increment(ref _failed);
                            if (Interlocked.Increment(ref _inARow) >= MediaConstants.MaxFailuresInARow)
                                _stopped ??= "It stopped after several failures in a row. Everything finished so far is kept.";
                            break;
                    }
                    Step(stage, Interlocked.Increment(ref done), items.Count);
                }
                finally { slots.Release(); }
            }
        }
    }

    // For the nested class
    IMediaSettingsService Settings => settings;
    IMediaClientProvider Clients => clients;
    MediaIndexService Index => index;
    MediaTextAssistant Assistant => assistant;
    AIStoryBuildersService Stories => stories;
    IMediaStore Store => store;
    IMediaRenderer Renderer => renderer;
    LogService Log => log;
}
