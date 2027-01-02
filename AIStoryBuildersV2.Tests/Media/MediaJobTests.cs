using AIStoryBuildersV2.Shared.Media;
using AIStoryBuildersV2.Shared.Models;
using AIStoryBuildersV2.Shared.Stories;

namespace AIStoryBuildersV2.Tests.Media;

/// <summary>Records every paid call, and can be told how to answer.</summary>
public sealed class ScriptedMedia : IImageClient, ISpeechClient, IMotionClient, ILipSyncClient, IMediaClientProvider
{
    public bool Images = true, Speech = true, Motion = true, LipSync;
    public Func<string, MediaOutcome<MediaBytes>?> OnImage = _ => null, OnSpeech = _ => null, OnMotion = _ => null;
    public Action<int>? AfterImage;
    public List<ImageRequest> ImageCalls { get; } = [];
    public List<SpeechRequest> SpeechCalls { get; } = [];
    public List<MotionRequest> MotionCalls { get; } = [];
    public List<LipSyncRequest> LipCalls { get; } = [];
    public Func<MediaOutcome<MediaBytes>?> OnLips = () => null;
    public int Paid => ImageCalls.Count + SpeechCalls.Count + MotionCalls.Count + LipCalls.Count;

    public string Signature => "Test";
    public string Provider => "Test";
    public int MaxReferences => 4;
    public int MaxCharacterReferences => 2;
    public int MaxChars => 1000;

    public Task<MediaOutcome<MediaBytes>> CreateAsync(ImageRequest request, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        lock (ImageCalls) ImageCalls.Add(request);
        var result = OnImage(request.Prompt) ?? MediaOutcome<MediaBytes>.Ok(new("image/jpeg", MediaSamples.Jpeg));
        AfterImage?.Invoke(ImageCalls.Count);
        return Task.FromResult(result);
    }

    /// <summary>How long each recording is.</summary>
    public Func<string, double> SpeechSeconds = _ => 1;

    public Task<MediaOutcome<SpokenAudio>> SpeakAsync(SpeechRequest request, CancellationToken ct)
    {
        lock (SpeechCalls) SpeechCalls.Add(request);
        return Task.FromResult(OnSpeech(request.Text) is { } other ? new(other.Kind, other.Value is { } v ? new(v) : null, other.Message, other.Stops)
            : MediaOutcome<SpokenAudio>.Ok(new(new("audio/wav", MediaSamples.Sound(SpeechSeconds(request.Text))))));
    }

    public Task<MediaOutcome<MediaBytes>> AnimateAsync(MotionRequest request, CancellationToken ct)
    {
        lock (MotionCalls) MotionCalls.Add(request);
        return Task.FromResult(OnMotion(request.Prompt) ?? MediaOutcome<MediaBytes>.Ok(new("video/mp4", [0, 0, 0, 24, .. "ftypmp42"u8])));
    }

    public Task<IReadOnlyList<VoiceInfo>> ListVoicesAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<VoiceInfo>>([new("v1", "Clara", "female", null, null, null), new("v2", "Adrian", "male", null, null, null), new("v3", "Elin", "female", null, null, null)]);

    public Task<MediaOutcome<MediaBytes>> SyncAsync(LipSyncRequest request, CancellationToken ct)
    {
        lock (LipCalls) LipCalls.Add(request);
        return Task.FromResult(OnLips() ?? MediaOutcome<MediaBytes>.Ok(new("video/mp4", [0, 0, 0, 24, .. "ftypmp42lips"u8])));
    }

    public Task<IImageClient?> GetImageAsync() => Task.FromResult<IImageClient?>(Images ? this : null);
    public Task<ISpeechClient?> GetSpeechAsync() => Task.FromResult<ISpeechClient?>(Speech ? this : null);
    public Task<IMotionClient?> GetMotionAsync() => Task.FromResult<IMotionClient?>(Motion ? this : null);
    public Task<ILipSyncClient?> GetLipSyncAsync() => Task.FromResult<ILipSyncClient?>(LipSync ? this : null);
}

public sealed class FakeRenderer : IMediaRenderer
{
    public RenderSupport Support = new(true, true, true, true);
    public List<RenderPlan> Plans { get; } = [];
    public bool Fail;
    public Task<RenderSupport> GetSupportAsync() => Task.FromResult(Support);
    public async Task<double> RenderAsync(RenderPlan plan, IMediaWriteSink sink, IProgress<double>? progress, CancellationToken ct)
    {
        Plans.Add(plan);
        await sink.WriteAtAsync(0, [0, 0, 0, 24, .. "ftypmp42"u8]);
        if (Fail) throw new InvalidOperationException("The file could not be encoded.");
        progress?.Report(1);
        return plan.Seconds;
    }
    public List<(string Url, double From, double Seconds)> Cuts { get; } = [];
    public Task<MediaBytes?> CutAsync(string clipUrl, double from, double seconds, CancellationToken ct)
    {
        lock (Cuts) Cuts.Add((clipUrl, from, seconds));
        return Task.FromResult<MediaBytes?>(new("video/mp4", [0, 0, 0, 24, .. "ftypmp42cut"u8]));
    }
    public List<string> LastFrames { get; } = [];
    /// <summary>The picture each of those clips was said to start from, and the frame given back.</summary>
    public List<(byte[]? Start, byte[] Frame)> Frames { get; } = [];
    public Task<MediaBytes?> LastFrameAsync(string clipUrl, double atSeconds, MediaBytes? start, CancellationToken ct)
    {
        LastFrames.Add(clipUrl);
        Frames.Add((start?.Data, [0xFF, 0xD8, 0xFF, (byte)LastFrames.Count]));
        return Task.FromResult<MediaBytes?>(new("image/jpeg", Frames[^1].Frame));
    }
}

sealed class Capabilities(ScriptedMedia media) : IMediaSettingsService
{
    public Task<MediaCapabilities> GetCapabilitiesAsync() => Task.FromResult(new MediaCapabilities(media.Images, media.Speech, media.Images && media.Motion));
    public Task<MediaSettingsView> GetAsync() => throw new NotSupportedException();
    public Task SaveChoiceAsync(MediaFeature feature, MediaFeatureChoice choice) => throw new NotSupportedException();
    public Task SaveKeyAsync(MediaProvider provider, string key) => throw new NotSupportedException();
    public Task<bool> CopyChatKeyAsync(MediaProvider provider) => throw new NotSupportedException();
    public Task ClearKeyAsync(MediaProvider provider) => throw new NotSupportedException();
    public Task<string?> CheckKeyAsync(MediaProvider provider, CancellationToken ct = default) => throw new NotSupportedException();
    public Task ReloadAsync() => Task.CompletedTask;
    public event Action? Changed { add { } remove { } }
}

public sealed class MediaJobTests : IDisposable
{
    readonly ServiceFixture _f;
    readonly TempDir _root = new();
    readonly ScriptedChatClient _chat = new();
    readonly ScriptedMedia _media = new();
    readonly FakeRenderer _renderer = new();
    readonly DiskMediaStore _store;
    readonly MediaIndexService _index;
    readonly FlushSpy _persistence = new();
    readonly MediaJobService _jobs;
    static string Title => FixtureFactory.Title;

    public MediaJobTests()
    {
        _f = new();
        // A chat model that never helps, unless a test queues an answer.
        _chat.Fallback = () => new([_chat.Text("{}")]);
        _store = new(_root.Path, new NoExport());
        _index = new(_store, _f.Service, _f.Log);
        _jobs = new(new Capabilities(_media), _media, _index, new(new FakeChatClientProvider(_chat), new StubSettings(), _f.Log), _persistence, _f.Service, _store, _renderer, _f.Log);
    }

    public void Dispose() { _index.Dispose(); _f.Dispose(); _root.Dispose(); }

    sealed class FlushSpy : IStoryPersistence
    {
        readonly RecordingPersistence _inner = new();
        public Exception? Failure;
        public int Flushes;
        public Task FlushAsync(string? title = null, CancellationToken ct = default) { Flushes++; return Failure is null ? Task.CompletedTask : Task.FromException(Failure); }
        public Task OpenAsync(string title, CancellationToken ct = default) => _inner.OpenAsync(title, ct);
        public void MarkDirty(string title) => _inner.MarkDirty(title);
        public Task DeleteAsync(string title, CancellationToken ct = default) => _inner.DeleteAsync(title, ct);
        public Task ReloadAsync(string title, CancellationToken ct = default) => _inner.ReloadAsync(title, ct);
        public bool IsDirty(string title) => false;
        public Task<StorageUsage?> GetUsageAsync(CancellationToken ct = default) => Task.FromResult<StorageUsage?>(null);
        public event Action<StoryPersistenceEvent>? Changed { add { } remove { } }
    }

    static MediaJobRequest Images(params int[] chapters) => new(Title, MediaJobKind.Images, chapters.Length == 0 ? MediaScope.Story : new(Chapters: chapters));
    static MediaJobRequest Video(VideoMode mode = VideoMode.NarratedStills, params int[] chapters) => new(Title, MediaJobKind.Video, chapters.Length == 0 ? MediaScope.Story : new(Chapters: chapters), mode);
    Task<MediaIndex> Index() => _index.ReconcileAsync(_f.Story);

    [Fact]
    public async Task Images_come_with_sheets_and_the_estimate_matches()
    {
        var estimate = await _jobs.EstimateAsync(Images());
        var result = await _jobs.RunAsync(Images());
        Assert.True(result.Completed, result.StoppedReason);
        Assert.Equal(5, estimate.ParagraphImages);
        Assert.Equal(estimate.SheetImages + estimate.ParagraphImages, _media.ImageCalls.Count);
        Assert.Equal(7, estimate.SheetImages); // Balt, Father, Freya, Ridge, Village and both timelines
        Assert.Equal(7, estimate.SheetsToGuess);
        // Chapter 1 section 1 shows Balt and Father at the Ridge, Years Before.
        var first = _media.ImageCalls.First(c => c.References.Count == 4);
        Assert.Contains("image 1 is", first.Prompt);
        Assert.StartsWith(MediaWork.StyleLine(ImageStyle.Sketch), first.Prompt);
    }

    [Fact]
    public async Task Running_again_costs_nothing()
    {
        await _jobs.RunAsync(Images());
        var paid = _media.Paid;
        Assert.True((await _jobs.EstimateAsync(Images())).IsFree);
        var again = await _jobs.RunAsync(Images());
        Assert.Equal(paid, _media.Paid);
        Assert.Equal((0, 5), (again.Made, again.Skipped));
    }

    [Fact]
    public async Task A_stopped_job_continues_where_it_was()
    {
        _media.AfterImage = n => { if (n == 9) _ = _jobs.CancelAsync(); };
        var first = await _jobs.RunAsync(Images());
        Assert.False(first.Completed);
        _media.AfterImage = null;
        Assert.Null(_jobs.Current);
        var second = await _jobs.RunAsync(Images());
        Assert.True(second.Completed);
        Assert.InRange(_media.ImageCalls.Count, 12, 12 + MediaConstants.ImageConcurrency);
        Assert.Equal(5, (await Index()).Paragraphs.Count(p => p.Images.GetValueOrDefault(ImageStyle.Sketch)?.AssetId is not null));
    }

    [Fact]
    public async Task Nothing_is_sent_when_the_story_cannot_be_saved()
    {
        _persistence.Failure = new Shared.Knowledge.StorageQuotaExceededException(1);
        var result = await _jobs.RunAsync(Images());
        Assert.False(result.Completed);
        Assert.Equal(0, _media.Paid);
        Assert.Empty(_chat.Requests);
    }

    [Theory]
    [InlineData(MediaJobKind.Images)]
    [InlineData(MediaJobKind.Sheets)]
    [InlineData(MediaJobKind.Audiobook)]
    [InlineData(MediaJobKind.Video)]
    public async Task Nothing_is_sent_when_the_feature_is_off(MediaJobKind kind)
    {
        _media.Images = _media.Speech = _media.Motion = false;
        Assert.False((await _jobs.RunAsync(new(Title, kind, MediaScope.Story))).Completed);
        Assert.Equal(0, _media.Paid);
        Assert.Empty(_chat.Requests);
    }

    [Fact]
    public async Task Nothing_is_paid_for_when_the_device_cannot_encode()
    {
        _renderer.Support = new(false, false, false, false);
        Assert.Contains("can't encode", (await _jobs.RunAsync(Video())).StoppedReason);
        Assert.Equal(0, _media.Paid);
    }

    [Fact]
    public async Task Only_one_job_runs_at_a_time()
    {
        InvalidOperationException? second = null;
        _media.AfterImage = n => { if (n == 1) second = Assert.Throws<InvalidOperationException>(() => _jobs.RunAsync(Images()).GetAwaiter().GetResult()); };
        await _jobs.RunAsync(Images());
        Assert.NotNull(second);
    }

    [Fact]
    public async Task A_declined_image_is_not_asked_for_again_unless_recreated()
    {
        await _jobs.RunAsync(new(Title, MediaJobKind.Sheets, MediaScope.Story));
        _media.OnImage = _ => MediaOutcome<MediaBytes>.Refused();
        var result = await _jobs.RunAsync(Images(2));
        Assert.Equal(2, result.Refused);
        Assert.True(result.Completed);
        var paid = _media.Paid;
        await _jobs.RunAsync(Images(2));
        Assert.Equal(paid, _media.Paid);
        _media.OnImage = _ => null;
        Assert.Equal(2, (await _jobs.RunAsync(Images(2) with { Recreate = true })).Made);
    }

    [Fact]
    public async Task A_failed_recreate_keeps_the_old_image()
    {
        await _jobs.RunAsync(Images(2));
        var before = (await Index()).At(2, 1)!.Images[ImageStyle.Sketch].AssetId;
        _media.OnImage = _ => MediaOutcome<MediaBytes>.Failed("boom");
        await _jobs.RunAsync(Images(2) with { Recreate = true });
        var slot = (await Index()).At(2, 1)!.Images[ImageStyle.Sketch];
        Assert.Equal(before, slot.AssetId);
        Assert.Equal("boom", slot.LastError!.Error);
    }

    [Fact]
    public async Task Three_failures_in_a_row_stop_the_job_and_a_rejected_key_stops_it_at_once()
    {
        _media.OnImage = _ => MediaOutcome<MediaBytes>.Failed("boom");
        var stopped = await _jobs.RunAsync(Images());
        Assert.False(stopped.Completed);
        Assert.Contains(stopped.Notes, n => n.Contains("boom"));
        Assert.InRange(_media.Paid, 3, 4);

        _media.ImageCalls.Clear();
        _media.OnImage = _ => MediaOutcome<MediaBytes>.Failed("The provider rejected the API key (401).", stops: true);
        Assert.Contains("rejected", (await _jobs.RunAsync(Images())).StoppedReason);
        Assert.InRange(_media.Paid, 1, MediaConstants.ImageConcurrency);
    }

    [Fact]
    public async Task Switching_style_keeps_the_other_images()
    {
        await _jobs.RunAsync(Images(1));
        await _index.UpdateAsync(Title, i => i.ActiveStyle = ImageStyle.Cartoon);
        Assert.Equal(3, (await _jobs.EstimateAsync(Images(1))).ParagraphImages);
        await _jobs.RunAsync(Images(1));
        await _index.UpdateAsync(Title, i => i.ActiveStyle = ImageStyle.Sketch);
        Assert.True((await _jobs.EstimateAsync(Images(1))).IsFree);
    }

    [Fact]
    public async Task An_authors_prompt_is_used_and_never_rewritten()
    {
        var text = _f.Service.GetParagraphs(_f.Chapter(2))[0];
        await _jobs.SetPromptAsync(Title, 2, 1, text.ParagraphContent, "A raven over water", MediaOrigin.User);
        await _jobs.RunAsync(Images(2));
        Assert.Contains(_media.ImageCalls, c => c.Prompt.Contains("A raven over water"));

        var changed = _f.Service.GetParagraphs(_f.Chapter(2))[0];
        changed.ParagraphContent += " It was black.";
        await _f.Service.UpdateParagraph(_f.Chapter(2), changed);
        Assert.True((await Index()).At(2, 1)!.TextChanged);
        Assert.Equal("A raven over water", (await Index()).At(2, 1)!.Prompt!.Text);
    }

    [Fact]
    public async Task Guesses_are_used_and_marked()
    {
        _chat.EnqueueText("""{"sheets":[{"kind":"character","name":"balt","description":"Tall, scarred."},{"kind":"character","name":"Nobody","description":"x"}]}""");
        var guess = await _jobs.GuessSheetsAsync(Title, null);
        Assert.Equal(1, guess.Value);
        var index = await Index();
        Assert.Equal("Tall, scarred.", index.Sheet(new(MediaEntityKind.Character, "Balt"))!.Description);
        Assert.All(index.Sheets, s => Assert.Equal(MediaOrigin.Guessed, s.Origin));
        Assert.Contains("windswept", index.Sheet(new(MediaEntityKind.Location, "Ridge"))!.Description); // the author's own words
        Assert.Equal(0, _media.Paid);
    }

    async Task AddDialogueAsync()
    {
        var p = _f.Service.GetParagraphs(_f.Chapter(1))[2]; // Balt and Freya
        p.ParagraphContent = "“Where is he?” asked Freya. “Gone,” said Balt.";
        await _f.Service.UpdateParagraph(_f.Chapter(1), p);
    }

    [Fact]
    public async Task Speech_uses_each_speakers_voice_and_the_narrator_for_the_rest()
    {
        await AddDialogueAsync();
        _chat.EnqueueText("""{"voices":[{"speaker":"Narrator","voiceId":"v1"},{"speaker":"Balt","voiceId":"v2"},{"speaker":"Freya","voiceId":"v3"}]}""");
        _chat.EnqueueText("""{"speakers":[{"quote":1,"name":"Freya"},{"quote":2,"name":"Balt"},{"quote":9,"name":"Balt"}]}""");
        var result = await _jobs.RunAsync(new(Title, MediaJobKind.Audiobook, new([(1, 3)])));
        Assert.True(result.Completed, result.StoppedReason);
        Assert.Equal(["v3", "v1", "v2", "v1"], _media.SpeechCalls.Select(c => c.VoiceId));
        Assert.Equal("“Where is he?”", _media.SpeechCalls[0].Text);
        Assert.Contains("asked Freya", _media.SpeechCalls[0].NextText);
        Assert.Equal(4.45, (await Index()).At(1, 3)!.Speech!.Seconds!.Value, 2);
        Assert.Single(result.OutputIds);
    }

    [Fact]
    public async Task Without_a_helpful_chat_model_the_narrator_reads_everything()
    {
        await AddDialogueAsync();
        var result = await _jobs.RunAsync(new(Title, MediaJobKind.Audiobook, new(Chapters: [1])));
        Assert.True(result.Completed);
        Assert.Equal(3, _media.SpeechCalls.Count);
        Assert.All(_media.SpeechCalls, c => Assert.Equal("v1", c.VoiceId));
        Assert.NotEmpty(result.Notes);
    }

    [Fact]
    public async Task Without_a_chat_model_finished_speech_is_not_counted_again()
    {
        await AddDialogueAsync();
        MediaJobService jobs = new(new Capabilities(_media), _media, _index, new(new FakeChatClientProvider(null), new StubSettings(), _f.Log), _persistence, _f.Service, _store, _renderer, _f.Log);
        MediaJobRequest request = new(Title, MediaJobKind.Audiobook, new(Chapters: [1]));
        Assert.True((await jobs.EstimateAsync(request)).SpeechCharacters > 0);
        await jobs.RunAsync(request);
        Assert.Equal(0, (await jobs.EstimateAsync(request)).SpeechCharacters);
    }

    [Fact]
    public async Task An_audiobook_has_one_file_per_chapter_and_none_with_holes()
    {
        var result = await _jobs.RunAsync(new(Title, MediaJobKind.Audiobook, MediaScope.Story));
        Assert.Equal(2, result.OutputIds.Count);
        Assert.Equal([$"{Title} - Chapter 1.m4a", $"{Title} - Chapter 2.m4a"], (await Index()).Outputs.Select(o => o.FileName).Order());
        Assert.All(_renderer.Plans, p => Assert.True(p.AudioOnly));

        _media.OnSpeech = t => t.Contains("raven") ? MediaOutcome<MediaBytes>.Refused() : null;
        await _index.UpdateAsync(Title, i => { foreach (var p in i.Paragraphs) p.Speech = null; });
        result = await _jobs.RunAsync(new(Title, MediaJobKind.Audiobook, MediaScope.Story));
        Assert.Contains("chapter 2 section 1", result.StoppedReason);
        Assert.Empty(result.OutputIds);
    }

    [Fact]
    public async Task A_video_is_narrated_when_speech_is_on_and_silent_when_it_is_off()
    {
        Assert.True((await _jobs.RunAsync(Video(chapters: 1))).Completed);
        Assert.All(_renderer.Plans[0].Items, i => Assert.NotNull(i.AudioUrl));
        _media.Speech = false;
        _media.SpeechCalls.Clear();
        await _jobs.RunAsync(Video(chapters: 2));
        Assert.Empty(_media.SpeechCalls);
        Assert.All(_renderer.Plans[1].Items, i => Assert.Null(i.AudioUrl));
        Assert.Empty(_media.MotionCalls);
    }

    [Fact]
    public async Task Motion_clips_are_made_once_and_a_declined_one_falls_back_to_the_still()
    {
        _media.OnMotion = p => _media.MotionCalls.Count == 1 ? MediaOutcome<MediaBytes>.Refused() : null;
        var estimate = await _jobs.EstimateAsync(Video(VideoMode.MotionClips, 1));
        Assert.Equal(3, estimate.MotionClips);
        var result = await _jobs.RunAsync(Video(VideoMode.MotionClips, 1));
        Assert.True(result.Completed, result.StoppedReason);
        Assert.Equal(1, _renderer.Plans[0].Items.Count(i => i.Clips is null));
        Assert.All(_renderer.Plans[0].Items, i => Assert.NotNull(i.ImageUrl));
        Assert.All(_media.MotionCalls, c => Assert.InRange(c.Seconds, 3, 10));
        await _jobs.RunAsync(Video(VideoMode.MotionClips, 1));
        Assert.Equal(3, _media.MotionCalls.Count);
    }

    /// <summary>One section of 196 words, and a voice that takes this many seconds for all of it.</summary>
    async Task<MediaJobRequest> LongSectionAsync(double seconds, bool knowsSpeaker = true)
    {
        var p = _f.Service.GetParagraphs(_f.Chapter(1))[2];
        p.ParagraphContent = string.Join(' ', Enumerable.Repeat("He walked on in the rain.", 32)) + " “Stop there,” said Balt.";
        await _f.Service.UpdateParagraph(_f.Chapter(1), p);
        if (knowsSpeaker) await _index.UpdateAsync(Title, i =>
        {
            foreach (var (who, id) in new (string?, string)[] { (null, "v1"), ("Balt", "v2"), ("Freya", "v3") }) i.SetVoice(who, "Test", new("Test", id, id, MediaOrigin.User));
            MediaJobService.EntryFor(i, 1, 3, p.ParagraphContent).Script = new() { TextHash = MediaHash.OfText(p.ParagraphContent), Speakers = { [1] = "Balt" } };
        });
        var length = p.ParagraphContent.Length;
        _media.SpeechSeconds = t => seconds * t.Length / length;
        return new(Title, MediaJobKind.Video, new([(1, 3)]), VideoMode.MotionClips);
    }

    [Fact]
    public async Task A_long_section_is_estimated_at_its_real_length_and_covered_by_clips()
    {
        var request = await LongSectionAsync(88);
        var estimate = await _jobs.EstimateAsync(request);
        Assert.InRange(estimate.MotionSecondsMax, 88, 120);
        var result = await _jobs.RunAsync(request with { MotionSecondsLimit = estimate.MotionSecondsMax });
        Assert.True(result.Completed, result.StoppedReason);
        Assert.InRange(_media.MotionCalls.Sum(c => c.Seconds), 88, estimate.MotionSecondsMax);
        var item = _renderer.Plans[0].Items[0];
        Assert.Equal(item.Seconds, item.Clips!.Sum(c => c.Seconds), 3);
        Assert.Equal(_media.MotionCalls.Count - 1, _renderer.LastFrames.Count);
        Assert.All(_media.MotionCalls, c => Assert.DoesNotContain("Stop there", c.Prompt));

        // Everything is up to date now, and the estimate knows it.
        Assert.True((await _jobs.EstimateAsync(request)).IsFree);
        var paid = _media.Paid;
        await _jobs.RunAsync(request);
        Assert.Equal(paid, _media.Paid);
    }

    [Fact]
    public async Task Speech_that_needs_more_clips_than_agreed_stops_before_the_first_one()
    {
        var request = await LongSectionAsync(150);
        var agreed = (await _jobs.EstimateAsync(request)).MotionSecondsMax;
        var result = await _jobs.RunAsync(request with { MotionSecondsLimit = agreed });
        Assert.False(result.Completed);
        Assert.True(result.OverLimit);
        Assert.Contains($"at most {agreed}", result.StoppedReason);
        Assert.Empty(_media.MotionCalls);
        Assert.Empty(_renderer.Plans);
        Assert.NotNull((await Index()).At(1, 3)!.Speech!.AssetId);

        // The second time the numbers are exact, and the speech isn't paid for again.
        var spoken = _media.SpeechCalls.Count;
        var exact = await _jobs.EstimateAsync(request);
        Assert.True(exact.MotionSecondsMax > agreed);
        Assert.True((await _jobs.RunAsync(request with { MotionSecondsLimit = exact.MotionSecondsMax })).Completed);
        Assert.Equal((exact.MotionClips, exact.MotionSecondsMax), (_media.MotionCalls.Count, _media.MotionCalls.Sum(c => c.Seconds)));
        Assert.Equal(spoken, _media.SpeechCalls.Count);
    }

    [Fact]
    public async Task Asking_again_after_the_limit_can_go_on_even_when_the_speakers_stay_unknown()
    {
        var request = await LongSectionAsync(150, knowsSpeaker: false);
        Assert.True((await _jobs.RunAsync(request with { MotionSecondsLimit = (await _jobs.EstimateAsync(request)).MotionSecondsMax })).OverLimit);
        var again = await _jobs.RunAsync(request with { MotionSecondsLimit = (await _jobs.EstimateAsync(request)).MotionSecondsMax });
        Assert.True(again.Completed, again.StoppedReason);
    }

    [Fact]
    public async Task A_quiet_narrator_is_as_loud_as_the_characters_in_the_recording()
    {
        var request = await LongSectionAsync(40);
        // The pieces take turns between a voice that can hardly be heard and a loud one.
        var n = 0;
        _media.OnSpeech = _ => MediaOutcome<MediaBytes>.Ok(new("audio/wav", SpeechLevelTests.Voice(2, n++ % 2 == 0 ? 0.02 : 0.8)));
        await _jobs.RunAsync(request);
        Assert.True(n > 1);

        using var copy = new MemoryStream();
        await using (var file = await _store.OpenReadAsync(Title, (await Index()).At(1, 3)!.Speech!.File!)) await file.CopyToAsync(copy);
        var wav = copy.ToArray();
        Assert.Equal(n * 2 + (n - 1) * SpeechCues.Gap.TotalSeconds, WavFile.Seconds(wav), 2);
        var starts = WavFile.Silences(wav, SpeechCues.Gap).Select(g => g.End).Prepend(0).ToList();
        Assert.Equal(n, starts.Count);
        Assert.All(starts, at => Assert.Equal(SpeechLevel.Target, SpeechLevel.Loudness(WavFile.Only(wav, at, 2, [(at, at + 2)]))!.Value, 0.5));
    }

    [Fact]
    public async Task Only_clips_with_dialogue_get_their_lips_matched_and_only_to_the_dialogue()
    {
        var request = await LongSectionAsync(40);
        await _jobs.RunAsync(request);
        var clips = _media.MotionCalls.Count;
        _media.LipSync = true;
        var estimate = await _jobs.EstimateAsync(request);
        Assert.Equal((0, 1), (estimate.MotionClips, estimate.LipSyncClips));
        Assert.False(estimate.IsFree);
        var result = await _jobs.RunAsync(request.Agreed(estimate));
        Assert.True(result.Completed, result.StoppedReason);

        // The clips stay, and the shot with the line shows the new one.
        Assert.Equal(clips, _media.MotionCalls.Count);
        var call = Assert.Single(_media.LipCalls);
        var entry = (await Index()).At(1, 3)!;
        var (before, after) = (_renderer.Plans[0].Items[0].Clips!, _renderer.Plans[1].Items[0].Clips!);
        var part = after.Index().Single(x => x.Item.Url != before[x.Index].Url).Index;
        Assert.Contains(entry.LipPart(ImageStyle.Sketch, part)!.AssetId!, after[part].Url);

        // Nothing can be heard but the line itself.
        var line = entry.Cues!.Single(c => c.Quote == 1);
        var sound = WavFile.Samples(call.Voice.Data).ToArray();
        Assert.True(WavFile.Seconds(call.Voice.Data) <= after[part].Seconds);
        var heard = Enumerable.Range(0, sound.Length / 2).Where(i => sound[i * 2] != 0).Select(i => after[part].Start + i / (double)WavFile.SampleRate).ToList();
        Assert.Equal(Math.Max(line.Start, after[part].Start), heard[0], 2);
        Assert.Equal(line.End, heard[^1], 2);

        // It isn't paid for twice, and turning it off doesn't take it away.
        Assert.True((await _jobs.EstimateAsync(request)).IsFree);
        _media.LipSync = false;
        await _jobs.RunAsync(request);
        Assert.Single(_media.LipCalls);
        Assert.Equal(after[part].Url, _renderer.Plans[2].Items[0].Clips![part].Url);
    }

    [Fact]
    public async Task A_reply_by_someone_else_is_matched_in_its_own_piece_and_shown_over_the_clip()
    {
        var request = await LongSectionAsync(8);
        await _jobs.RunAsync(request);
        List<SpeechCue> cues = [new("Freya", 1, 0, 4, "Is that all?"), new("Balt", 2, 4.15, 4.6, "No."), new(null, null, 5, 8, "He left.")];
        await _index.UpdateAsync(Title, i => i.At(1, 3)!.Timing = new(i.At(1, 3)!.Speech!.AssetId!, cues));
        _media.LipSync = true;
        var estimate = await _jobs.EstimateAsync(request);
        Assert.Equal((2, 11), (estimate.LipSyncClips, estimate.LipSyncSecondsMax));
        var result = await _jobs.RunAsync(request.Agreed(estimate));
        Assert.True(result.Completed, result.StoppedReason);
        Assert.Equal(2, _media.LipCalls.Count);

        // Cut from the synced clip, from the end of the line before to 0.6 s after the reply.
        var entry = (await Index()).At(1, 3)!;
        var piece = Assert.Single(_renderer.Cuts);
        Assert.Contains(entry.LipPart(ImageStyle.Sketch, 0)!.AssetId!, piece.Url);
        Assert.Equal((4, 1.2), (Math.Round(piece.From, 3), Math.Round(piece.Seconds, 3)));

        var clips = _renderer.Plans[^1].Items[0].Clips!;
        Assert.Equal(3, clips.Count);
        Assert.Contains(entry.LipReply(ImageStyle.Sketch, "0.2")!.AssetId!, clips[1].Url);
        Assert.Equal(clips[0].Url, clips[2].Url);
        Assert.Equal((5.2, 5.2, 0), (Math.Round(clips[2].Start, 3), Math.Round(clips[2].From, 3), clips[1].From));
        Assert.Equal(_renderer.Plans[^1].Items[0].Seconds, clips.Sum(c => c.Seconds), 3);
        Assert.True((await _jobs.EstimateAsync(request)).IsFree);
    }

    [Fact]
    public async Task Lips_that_cannot_be_matched_still_give_a_video()
    {
        var request = await LongSectionAsync(40);
        _media.LipSync = true;
        _media.OnLips = () => MediaOutcome<MediaBytes>.Failed("No face.", true);
        var result = await _jobs.RunAsync(request.Agreed(await _jobs.EstimateAsync(request)));
        Assert.True(result.Completed, result.StoppedReason);
        Assert.Single(_media.LipCalls);
        Assert.Equal(1, result.Failed);
        Assert.Contains(result.Notes, n => n.Contains("lips"));
        Assert.All(_renderer.Plans[0].Items[0].Clips!, c => Assert.NotNull(c.Url));
        Assert.Equal(1, (await _jobs.EstimateAsync(request)).LipSyncClips);
    }

    [Fact]
    public async Task More_seconds_of_lip_sync_than_agreed_stop_before_the_first_one()
    {
        var request = await LongSectionAsync(40);
        _media.LipSync = true;
        var result = await _jobs.RunAsync(request with { LipSyncSecondsLimit = 0 });
        Assert.True(result.OverLimit);
        Assert.False(result.Completed);
        Assert.Empty(_media.LipCalls);
    }

    [Fact]
    public async Task A_declined_clip_leaves_the_others_at_their_times()
    {
        var request = await LongSectionAsync(40);
        _media.OnMotion = _ => _media.MotionCalls.Count == 2 ? MediaOutcome<MediaBytes>.Refused() : null;
        Assert.True((await _jobs.RunAsync(request)).Completed);
        var clips = _renderer.Plans[0].Items[0].Clips!;
        Assert.Null(clips[1].Url);
        Assert.Single(clips, c => c.Url is null);
        foreach (var (a, b) in clips.Zip(clips.Skip(1))) Assert.Equal(a.Start + a.Seconds, b.Start, 6);
        // The clip after it has no frame to continue from, so it starts from the section's own picture.
        Assert.DoesNotContain("previous clip", _media.MotionCalls[2].Prompt);
        Assert.Contains("previous clip", _media.MotionCalls[3].Prompt);
    }

    [Fact]
    public async Task Each_clip_starts_where_the_one_before_ends_in_the_colours_of_the_first_picture()
    {
        Assert.True((await _jobs.RunAsync(await LongSectionAsync(40))).Completed);
        var (calls, frames) = (_media.MotionCalls, _renderer.Frames);
        Assert.True(calls.Count > 3);
        Assert.Equal(calls.Count - 1, frames.Count);
        for (var n = 0; n < frames.Count; n++)
        {
            Assert.Equal(calls[n].FirstFrame.Data, frames[n].Start);
            Assert.Equal(frames[n].Frame, calls[n + 1].FirstFrame.Data);
        }
    }

    [Fact]
    public async Task Clips_from_an_earlier_run_are_followed_back_to_the_first_picture()
    {
        var request = await LongSectionAsync(40);
        _media.OnMotion = _ => _media.MotionCalls.Count == 4 ? MediaOutcome<MediaBytes>.Failed("No connection.") : null;
        await _jobs.RunAsync(request);
        var image = _media.MotionCalls[0].FirstFrame.Data;
        _media.OnMotion = _ => null;
        var made = _media.MotionCalls.Count;
        _renderer.Frames.Clear();
        var again = await _jobs.RunAsync(request);
        Assert.True(again.Completed, again.StoppedReason + string.Concat(again.Notes));
        Assert.Equal(image, _renderer.Frames[0].Start);
        Assert.Equal(_renderer.Frames[0].Frame, _renderer.Frames[1].Start);
        Assert.Equal(_renderer.Frames[1].Frame, _renderer.Frames[2].Start);
        Assert.Equal(_renderer.Frames[2].Frame, _media.MotionCalls[made].FirstFrame.Data);
    }

    [Fact]
    public async Task An_old_clip_is_not_shown_at_a_time_it_was_not_made_for()
    {
        var request = await LongSectionAsync(8);
        await _jobs.RunAsync(request);
        await LongSectionAsync(9.5);
        await _index.UpdateAsync(Title, i => i.At(1, 3)!.Speech = null);
        _media.OnMotion = _ => MediaOutcome<MediaBytes>.Refused();
        await _jobs.RunAsync(request);
        Assert.Null(_renderer.Plans[1].Items[0].Clips);
        Assert.NotNull((await Index()).At(1, 3)!.Clips[ImageStyle.Sketch].AssetId);
    }

    [Fact]
    public async Task A_recording_without_times_gets_them_without_being_made_again()
    {
        var request = await LongSectionAsync(30);
        await _jobs.RunAsync(request);
        var before = (await Index()).At(1, 3)!.Cues!;
        await _index.UpdateAsync(Title, i => i.At(1, 3)!.Timing = null);
        Assert.True((await _jobs.EstimateAsync(request)).IsFree);
        var paid = _media.Paid;
        await _jobs.RunAsync(request);
        Assert.Equal(paid, _media.Paid);
        Assert.Equal(before, (await Index()).At(1, 3)!.Cues!);
    }

    [Fact]
    public async Task A_failed_render_leaves_no_file_and_keeps_the_paid_parts()
    {
        _renderer.Fail = true;
        Assert.False((await _jobs.RunAsync(Video(chapters: 1))).Completed);
        Assert.Empty((await Index()).Outputs);
        Assert.DoesNotContain(Directory.GetFiles(_root.Path, "*", SearchOption.AllDirectories), f => f.Contains("outputs"));
        var paid = _media.Paid;
        _renderer.Fail = false;
        Assert.True((await _jobs.RunAsync(Video(chapters: 1))).Completed);
        Assert.Equal(paid, _media.Paid);
    }

    [Fact]
    public async Task Prompts_and_prose_never_reach_the_log()
    {
        await _jobs.RunAsync(Video());
        await _f.Log.FlushAsync();
        var log = string.Concat(_f.AppData.Files.Values);
        Assert.Contains("Media: Video", log);
        Assert.DoesNotContain("raven", log);
        Assert.DoesNotContain("ridge until dusk", log);
    }

    [Fact]
    public async Task Cancelling_an_assist_stops_after_one_call()
    {
        using var cts = new CancellationTokenSource();
        var calls = 0;
        _chat.Fallback = () => { calls++; cts.Cancel(); return new([_chat.Text("{}")]); };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _jobs.GuessSheetsAsync(Title, null, cts.Token));
        Assert.Equal(1, calls);
    }
}
