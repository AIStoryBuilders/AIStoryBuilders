using AIStoryBuildersV2.Shared.Media;
using AIStoryBuildersV2.Shared.Models;

namespace AIStoryBuildersV2.Tests.Media;

public sealed class MediaIndexServiceTests : IDisposable
{
    readonly ServiceFixture _f = new();
    readonly TempDir _root = new();
    readonly FlakyStore _store;
    readonly MediaIndexService _index;
    string Title => FixtureFactory.Title;

    public MediaIndexServiceTests()
    {
        _store = new(new DiskMediaStore(_root.Path, new NoExport()));
        _index = new(_store, _f.Service, _f.Log);
    }

    public void Dispose() { _index.Dispose(); _f.Dispose(); _root.Dispose(); }

    static ParagraphMedia First(MediaIndex i) => i.At(1, 1)!;

    async Task<string> AddImageAsync(MediaIndexService index, string hash = "h")
    {
        await index.UpdateAsync(Title, i =>
        {
            if (i.At(1, 1) is null) i.Paragraphs.Add(MediaSamples.Entry(1, 1, _f.Service.GetParagraphs(_f.Chapter(1))[0].ParagraphContent, withImage: false));
            First(i).Prompt ??= new() { Text = "p", Origin = MediaOrigin.User, TextHash = First(i).TextHash };
        });
        var key = First(await index.ReconcileAsync(_f.Story)).Key;
        await index.AddAssetAsync(Title, MediaIndex.Owners.Image(key, ImageStyle.Sketch), new("image/jpeg", MediaSamples.Jpeg), hash, null,
            i => First(i).Images.TryGetValue(ImageStyle.Sketch, out var s) ? s : First(i).Images[ImageStyle.Sketch] = new());
        return key;
    }

    [Fact]
    public async Task Media_leaves_the_story_folder_and_stybld_unchanged()
    {
        var before = Directory.GetFiles(_f.StoryDir, "*", SearchOption.AllDirectories).ToDictionary(f => f, File.ReadAllBytes);
        await AddImageAsync(_index);
        var after = Directory.GetFiles(_f.StoryDir, "*", SearchOption.AllDirectories);
        Assert.Equal(before.Keys.Order(), after.Order());
        Assert.All(after, f => Assert.Equal(before[f], File.ReadAllBytes(f)));
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(_f.Service.ExportProject(_f.Story)));
        Assert.DoesNotContain(zip.Entries, e => e.FullName.Contains("media", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task The_index_survives_a_restart()
    {
        var key = await AddImageAsync(_index);
        using var second = new MediaIndexService(_store, _f.Service, _f.Log);
        var slot = First(await second.ReconcileAsync(_f.Story)).Images[ImageStyle.Sketch];
        Assert.Equal("h", slot.InputHash);
        Assert.Equal(key, First(await second.ReconcileAsync(_f.Story)).Key);
        Assert.NotNull(slot.AssetId);
    }

    [Fact]
    public async Task A_paid_file_whose_index_save_failed_is_adopted_after_a_restart()
    {
        await _index.UpdateAsync(Title, i => i.Paragraphs.Add(MediaSamples.Entry(1, 1, _f.Service.GetParagraphs(_f.Chapter(1))[0].ParagraphContent, withImage: false)));
        await _index.UpdateAsync(Title, i => First(i).Prompt = new() { Text = "p", Origin = MediaOrigin.User });
        var key = First(await _index.ReconcileAsync(_f.Story)).Key;
        _store.FailIndexWrites = true;
        await Assert.ThrowsAsync<IOException>(() => _index.AddAssetAsync(Title, MediaIndex.Owners.Image(key, ImageStyle.Cartoon), new("image/jpeg", MediaSamples.Jpeg), "h2", null,
            i => First(i).Images[ImageStyle.Cartoon] = new()));
        _store.FailIndexWrites = false;

        using var second = new MediaIndexService(_store, _f.Service, _f.Log);
        Assert.Equal("h2", First(await second.ReconcileAsync(_f.Story)).Images[ImageStyle.Cartoon].InputHash);
        Assert.DoesNotContain(await second.FindUnusedAsync(Title), f => f.File.Ext == "jpg");
    }

    [Fact]
    public async Task A_failed_save_is_kept_and_saved_with_the_next_change()
    {
        _store.FailIndexWrites = true;
        await Assert.ThrowsAsync<IOException>(() => _index.UpdateAsync(Title, i => i.ActiveStyle = ImageStyle.Realistic));
        _store.FailIndexWrites = false;
        await _index.ReconcileAsync(_f.Story);
        using var second = new MediaIndexService(_store, _f.Service, _f.Log);
        Assert.Equal(ImageStyle.Realistic, (await second.ReconcileAsync(_f.Story)).ActiveStyle);
    }

    [Fact]
    public async Task Two_tabs_keep_both_changes()
    {
        using var other = new MediaIndexService(_store, _f.Service, _f.Log);
        await _index.UpdateAsync(Title, i => i.ActiveStyle = ImageStyle.Cartoon);
        await other.ReconcileAsync(_f.Story);
        await _index.UpdateAsync(Title, i => i.Sheets.Add(new() { Name = "Balt", Description = "d" }));
        await other.UpdateAsync(Title, i => i.NarratorVoice = new("Fake", "v", "V", MediaOrigin.User));

        using var third = new MediaIndexService(_store, _f.Service, _f.Log);
        var index = await third.ReconcileAsync(_f.Story);
        Assert.Single(index.Sheets);
        Assert.Equal("v", index.NarratorVoice?.VoiceId);
    }

    [Fact]
    public async Task Renaming_a_character_keeps_images_current_and_moves_sheets_voices_and_speakers()
    {
        await AddImageAsync(_index);
        await _index.UpdateAsync(Title, i =>
        {
            i.Sheets.Add(new() { Kind = MediaEntityKind.Character, Name = "Balt", Description = "Tall." });
            i.Voices.Add(new() { Character = "Balt", Voice = new("Fake", "low", "Adrian", MediaOrigin.User) });
            First(i).Script = new() { TextHash = First(i).TextHash, Speakers = { [1] = "Balt" } };
        });

        await _f.Service.UpdateCharacterNameAsync(new Character { Story = _f.Story, CharacterName = "Bjorn" }, "Balt");
        var index = await _index.ReconcileAsync(_f.Story);

        Assert.Contains("Bjorn", First(index).SourceText);
        Assert.False(First(index).TextChanged);
        Assert.Equal("Bjorn", index.Sheets.Single().Name);
        Assert.Equal("Bjorn", index.Voices.Single().Character);
        Assert.Equal("Bjorn", First(index).Script!.Speakers[1]);
        Assert.Equal(First(index).TextHash, First(index).Script!.TextHash);
    }

    [Fact]
    public async Task Renaming_places_and_times_moves_their_sheets()
    {
        await _index.UpdateAsync(Title, i =>
        {
            i.Sheets.Add(new() { Kind = MediaEntityKind.Location, Name = "Ridge" });
            i.Sheets.Add(new() { Kind = MediaEntityKind.Timeline, Name = "Present Day" });
            i.Sheets.Add(new() { Kind = MediaEntityKind.Character, Name = "Freya", Timeline = "Present Day" });
        });
        _f.Service.UpdateLocationName(new Location { Story = _f.Story, LocationName = "Peak" }, "Ridge");
        var timeline = _f.Service.GetTimelines(_f.Story).Single(t => t.TimelineName == "Present Day");
        timeline.TimelineName = "Now";
        timeline.Story = _f.Story;
        await _f.Service.UpdateTimelineAndTimelineNameAsync(timeline, "Present Day");

        var index = await _index.ReconcileAsync(_f.Story);
        Assert.NotNull(index.Sheet(new(MediaEntityKind.Location, "Peak")));
        Assert.NotNull(index.Sheet(new(MediaEntityKind.Timeline, "Now")));
        Assert.NotNull(index.Sheet(new(MediaEntityKind.Character, "Freya", "Now")));
    }

    [Fact]
    public async Task A_locked_section_file_never_detaches_media()
    {
        await AddImageAsync(_index);
        var file = Path.Combine(_f.StoryDir, "Chapters", "Chapter1", "Paragraph1.txt");
        using (File.Open(file, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            Assert.NotNull((await _index.ReconcileAsync(_f.Story)).At(1, 1));
            await Assert.ThrowsAsync<SectionsUnreadableException>(() => _index.ReconcileStrictAsync(_f.Story));
        }
        Assert.NotNull((await _index.ReconcileAsync(_f.Story)).At(1, 1));
    }

    [Fact]
    public async Task Replaced_files_are_unused_and_current_ones_are_not()
    {
        await AddImageAsync(_index, "one");
        await AddImageAsync(_index, "two");
        var unused = await _index.FindUnusedAsync(Title);
        Assert.Equal(2, unused.Count); // the first image and its note
    }

    [Fact]
    public async Task Reattach_swaps_with_what_the_section_had()
    {
        await AddImageAsync(_index);
        await _index.UpdateAsync(Title, i =>
        {
            var lost = MediaSamples.Entry(1, 9, "gone");
            lost.Placed = false;
            lost.Images[ImageStyle.Cartoon] = new() { AssetId = Guid.NewGuid().ToString("N"), Ext = "jpg" };
            i.Paragraphs.Add(lost);
        });
        var index = await _index.ReconcileAsync(_f.Story);
        var lost = index.Paragraphs.Single(p => !p.Placed);
        var target = _index.ReadParagraphs(_f.Story, out _)[0];
        await _index.ReattachAsync(Title, lost.Key, target);
        Assert.Equal("x", First(index).Images[ImageStyle.Sketch].InputHash);
        Assert.True(First(index).Images.ContainsKey(ImageStyle.Cartoon));
        Assert.Equal("h", index.Paragraphs.Single(p => !p.Placed).Images[ImageStyle.Sketch].InputHash); // the replaced sketch isn't lost
    }

    [Fact]
    public async Task A_file_that_is_not_what_it_claims_is_refused() =>
        await Assert.ThrowsAsync<InvalidDataException>(() => _index.AddAssetAsync(Title, "x", new("image/jpeg", "<svg/>"u8.ToArray()), "h", null, _ => new()));

    /// <summary>A store whose index writes can be made to fail.</summary>
    sealed class FlakyStore(IMediaStore inner) : IMediaStore
    {
        public bool FailIndexWrites { get; set; }
        public Task WriteIndexAsync(string title, string json, CancellationToken ct = default) =>
            FailIndexWrites ? Task.FromException(new IOException("disk full")) : inner.WriteIndexAsync(title, json, ct);
        public Task<string?> ReadIndexAsync(string title, CancellationToken ct = default) => inner.ReadIndexAsync(title, ct);
        public Task<Stream> OpenReadAsync(string title, MediaFile file, CancellationToken ct = default) => inner.OpenReadAsync(title, file, ct);
        public Task WriteAsync(string title, MediaFile file, Stream content, CancellationToken ct = default) => inner.WriteAsync(title, file, content, ct);
        public Task DeleteAsync(string title, MediaFile file, CancellationToken ct = default) => inner.DeleteAsync(title, file, ct);
        public Task<IReadOnlyList<MediaFileInfo>> ListAsync(string title, CancellationToken ct = default) => inner.ListAsync(title, ct);
        public Task DeleteStoryAsync(string title, CancellationToken ct = default) => inner.DeleteStoryAsync(title, ct);
        public Task<string> GetUrlAsync(string title, MediaFile file, CancellationToken ct = default) => inner.GetUrlAsync(title, file, ct);
        public void ReleaseUrl(string url) => inner.ReleaseUrl(url);
        public Task<IMediaWriteSink> CreateSinkAsync(string title, MediaFile file, CancellationToken ct = default) => inner.CreateSinkAsync(title, file, ct);
        public Task<bool> SaveCopyAsync(string title, MediaFile file, string suggestedName, CancellationToken ct = default) => inner.SaveCopyAsync(title, file, suggestedName, ct);
    }
}
