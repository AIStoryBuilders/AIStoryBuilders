using AIStoryBuildersV2.Shared.Media;
using AIStoryBuildersV2.Shared.Models;
using AIStoryBuildersV2.Shared.Stories;

namespace AIStoryBuildersV2.Tests.Media;

/// <summary>Create all media (Docs/Development-And-Testing.md, MC §10).</summary>
public sealed class CreateAllMediaTests : IDisposable
{
    readonly ServiceFixture _f = new();
    readonly TempDir _root = new();
    readonly ScriptedChatClient _chat = new();
    readonly ScriptedMedia _media = new();
    readonly FakeRenderer _renderer = new();
    readonly DiskMediaStore _store;
    readonly MediaIndexService _index;
    readonly MediaJobService _jobs;
    static string Title => FixtureFactory.Title;

    public CreateAllMediaTests()
    {
        _chat.Fallback = () => new([_chat.Text("{}")]);
        _store = new(_root.Path, new NoExport());
        _index = new(_store, _f.Service, _f.Log);
        _jobs = new(new Capabilities(_media), _media, _index, new(new FakeChatClientProvider(_chat), new StubSettings(), _f.Log), new RecordingPersistence(), _f.Service, _store, _renderer, _f.Log);
    }

    public void Dispose() { _index.Dispose(); _f.Dispose(); _root.Dispose(); }

    static MediaJobRequest All(ImageStyle? style = null, bool recreate = false, params int[] chapters) =>
        new(Title, MediaJobKind.Everything, chapters.Length == 0 ? MediaScope.Story : new(Chapters: chapters), Recreate: recreate, Style: style);

    Task<MediaIndex> Index() => _index.ReconcileAsync(_f.Story);

    [Fact]
    public async Task A_style_for_the_run_leaves_the_active_style_alone()
    {
        var result = await _jobs.RunAsync(All(ImageStyle.Cartoon));
        Assert.True(result.Completed, result.StoppedReason);
        var index = await Index();
        Assert.Equal(ImageStyle.Sketch, index.ActiveStyle);
        Assert.All(index.Paragraphs, p => Assert.Null(p.Images.GetValueOrDefault(ImageStyle.Sketch)?.AssetId));
        Assert.All(index.Paragraphs, p => Assert.NotNull(p.Images.GetValueOrDefault(ImageStyle.Cartoon)?.AssetId));
        Assert.All(_media.ImageCalls, c => Assert.StartsWith(MediaWork.StyleLine(ImageStyle.Cartoon), c.Prompt));
    }

    [Fact]
    public async Task It_makes_everything_and_the_estimate_matches()
    {
        var estimate = await _jobs.EstimateAsync(All());
        var result = await _jobs.RunAsync(All());
        Assert.True(result.Completed, result.StoppedReason);
        Assert.Equal(estimate.SheetImages + estimate.ParagraphImages, _media.ImageCalls.Count);
        Assert.Equal(estimate.MotionClips, _media.MotionCalls.Count);
        Assert.Equal(5, estimate.MotionClips);
        var outputs = (await Index()).Outputs;
        Assert.Equal(estimate.AudiobookFiles, outputs.Count(o => o.Kind == MediaOutputKind.Audiobook));
        Assert.Equal(1, outputs.Count(o => o.Kind == MediaOutputKind.Video));
        Assert.Contains(outputs, o => o.FileName.Contains("motion"));
    }

    [Fact]
    public async Task Missing_only_twice_makes_nothing_new_but_still_writes_the_files()
    {
        await _jobs.RunAsync(All());
        var paid = _media.Paid;
        var estimate = await _jobs.EstimateAsync(All());
        Assert.True(estimate.IsFree);
        var result = await _jobs.RunAsync(All());
        Assert.True(result.Completed, result.StoppedReason);
        Assert.Equal(paid, _media.Paid);
        Assert.Equal(0, result.Made);
    }

    [Fact]
    public async Task Recreate_all_makes_every_kind_again()
    {
        await _jobs.RunAsync(All());
        var (images, speech, clips) = (_media.ImageCalls.Count, _media.SpeechCalls.Count, _media.MotionCalls.Count);
        var result = await _jobs.RunAsync(All(recreate: true));
        Assert.True(result.Completed, result.StoppedReason);
        Assert.Equal(images * 2, _media.ImageCalls.Count);
        Assert.Equal(speech * 2, _media.SpeechCalls.Count);
        Assert.Equal(clips * 2, _media.MotionCalls.Count);
    }

    [Fact]
    public async Task A_failed_recreate_keeps_the_old_image()
    {
        await _jobs.RunAsync(All());
        var before = (await Index()).Paragraphs.Select(p => p.Images[ImageStyle.Sketch].AssetId).ToList();
        _media.OnImage = _ => MediaOutcome<MediaBytes>.Failed("Down for maintenance.");
        await _jobs.RunAsync(All(recreate: true));
        Assert.Equal(before, (await Index()).Paragraphs.Select(p => p.Images[ImageStyle.Sketch].AssetId).ToList());
    }

    [Fact]
    public async Task A_chapter_run_touches_only_that_chapter()
    {
        var result = await _jobs.RunAsync(All(chapters: 2));
        Assert.True(result.Completed, result.StoppedReason);
        var index = await Index();
        Assert.All(index.Paragraphs.Where(p => p.Images.Count > 0), p => Assert.Equal(2, p.Chapter));
        Assert.Single(index.Outputs, o => o.Kind == MediaOutputKind.Audiobook);
    }

    [Fact]
    public async Task One_silent_section_skips_the_audiobook_but_makes_the_video()
    {
        var first = true;
        _media.OnSpeech = _ => { if (!first) return null; first = false; return MediaOutcome<MediaBytes>.Failed("No."); };
        var result = await _jobs.RunAsync(All());
        Assert.True(result.Completed, result.StoppedReason);
        var outputs = (await Index()).Outputs;
        Assert.DoesNotContain(outputs, o => o.Kind == MediaOutputKind.Audiobook);
        Assert.Single(outputs, o => o.Kind == MediaOutputKind.Video);
        Assert.Contains(result.Notes, n => n.StartsWith("The audiobook wasn't made"));
    }

    [Fact]
    public async Task Without_speech_the_video_is_silent()
    {
        _media.Speech = false;
        var result = await _jobs.RunAsync(All());
        Assert.True(result.Completed, result.StoppedReason);
        Assert.Empty(_media.SpeechCalls);
        Assert.DoesNotContain((await Index()).Outputs, o => o.Kind == MediaOutputKind.Audiobook);
        Assert.Contains(result.Notes, n => n.StartsWith("Speech is off"));
    }

    [Fact]
    public async Task Without_motion_the_video_uses_stills()
    {
        _media.Motion = false;
        var result = await _jobs.RunAsync(All());
        Assert.True(result.Completed, result.StoppedReason);
        Assert.Empty(_media.MotionCalls);
        Assert.DoesNotContain((await Index()).Outputs, o => o.FileName.Contains("motion"));
    }

    [Fact]
    public async Task Motion_turned_off_makes_no_clips_even_with_a_motion_key()
    {
        var request = All() with { Motion = false };
        Assert.Equal(0, (await _jobs.EstimateAsync(request)).MotionClips);
        var result = await _jobs.RunAsync(request);
        Assert.True(result.Completed, result.StoppedReason);
        Assert.Empty(_media.MotionCalls);
        Assert.DoesNotContain((await Index()).Outputs, o => o.FileName.Contains("motion"));
    }

    [Fact]
    public async Task No_video_encoder_refuses_before_anything_is_paid()
    {
        _renderer.Support = new(false, false, false, false);
        var result = await _jobs.RunAsync(All());
        Assert.False(result.Completed);
        Assert.Equal(0, _media.Paid);
    }

    [Fact]
    public async Task A_second_run_replaces_its_own_files()
    {
        await _jobs.RunAsync(All());
        var first = (await Index()).Outputs.Count;
        await _jobs.RunAsync(All());
        var outputs = (await Index()).Outputs;
        Assert.Equal(first, outputs.Count);
        Assert.Single(outputs, o => o.Kind == MediaOutputKind.Video);
        Assert.Empty(await _index.FindUnusedAsync(Title));
    }
}
