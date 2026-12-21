using AIStoryBuildersV2.Shared.Media;
using AIStoryBuildersV2.Shared.Models;
using AIStoryBuildersV2.Shared.Stories;

namespace AIStoryBuildersV2.Tests.Media;

/// <summary>Records every paid call, and can be told how to answer.</summary>
public sealed class ScriptedMedia : IImageClient, ISpeechClient, IMotionClient, IMediaClientProvider
{
    public bool Images = true, Speech = true, Motion = true;
    public Func<string, MediaOutcome<MediaBytes>?> OnImage = _ => null, OnSpeech = _ => null, OnMotion = _ => null;
    public Action<int>? AfterImage;
    public List<ImageRequest> ImageCalls { get; } = [];
    public List<SpeechRequest> SpeechCalls { get; } = [];
    public List<MotionRequest> MotionCalls { get; } = [];
    public int Paid => ImageCalls.Count + SpeechCalls.Count + MotionCalls.Count;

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

    public Task<MediaOutcome<MediaBytes>> SpeakAsync(SpeechRequest request, CancellationToken ct)
    {
        lock (SpeechCalls) SpeechCalls.Add(request);
        return Task.FromResult(OnSpeech(request.Text) ?? MediaOutcome<MediaBytes>.Ok(new("audio/wav", MediaSamples.Wav(1))));
    }

    public Task<MediaOutcome<MediaBytes>> AnimateAsync(MotionRequest request, CancellationToken ct)
    {
        lock (MotionCalls) MotionCalls.Add(request);
        return Task.FromResult(OnMotion(request.Prompt) ?? MediaOutcome<MediaBytes>.Ok(new("video/mp4", [0, 0, 0, 24, .. "ftypmp42"u8])));
    }

    public Task<IReadOnlyList<VoiceInfo>> ListVoicesAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<VoiceInfo>>([new("v1", "Clara", "female", null, null, null), new("v2", "Adrian", "male", null, null, null), new("v3", "Elin", "female", null, null, null)]);

    public Task<IImageClient?> GetImageAsync() => Task.FromResult<IImageClient?>(Images ? this : null);
    public Task<ISpeechClient?> GetSpeechAsync() => Task.FromResult<ISpeechClient?>(Speech ? this : null);
    public Task<IMotionClient?> GetMotionAsync() => Task.FromResult<IMotionClient?>(Motion ? this : null);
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
    public List<string> LastFrames { get; } = [];
    public Task<MediaBytes?> LastFrameAsync(string clipUrl, CancellationToken ct)
    {
        LastFrames.Add(clipUrl);
        return Task.FromResult<MediaBytes?>(new("image/jpeg", [0xFF, 0xD8, 0xFF, 1]));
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
        Assert.Equal((3, 30), (estimate.MotionClips, estimate.MotionSecondsMax));
        var result = await _jobs.RunAsync(Video(VideoMode.MotionClips, 1));
        Assert.True(result.Completed, result.StoppedReason);
        Assert.Equal(1, _renderer.Plans[0].Items.Count(i => i.ClipUrls is null));
        Assert.All(_renderer.Plans[0].Items, i => Assert.NotNull(i.ImageUrl));
        Assert.All(_media.MotionCalls, c => Assert.InRange(c.Seconds, 3, 10));
        await _jobs.RunAsync(Video(VideoMode.MotionClips, 1));
        Assert.Equal(3, _media.MotionCalls.Count);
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
