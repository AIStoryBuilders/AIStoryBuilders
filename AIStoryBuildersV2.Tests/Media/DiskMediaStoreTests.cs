using AIStoryBuildersV2.Shared.Media;

namespace AIStoryBuildersV2.Tests.Media;

public sealed class DiskMediaStoreTests : IDisposable
{
    readonly TempDir _root = new();
    readonly DiskMediaStore _store;
    public DiskMediaStoreTests() => _store = new(_root.Path, new NoExport());
    public void Dispose() => _root.Dispose();

    [Fact]
    public async Task A_sink_writes_at_offsets_and_commits_or_leaves_nothing()
    {
        var file = MediaFile.New(MediaFolder.Outputs, "mp4");
        await using (var sink = await _store.CreateSinkAsync("S", file))
        {
            await sink.WriteAtAsync(4, [5, 6]);
            await sink.WriteAtAsync(0, [1, 2, 3, 4]);
            Assert.Equal(6, await sink.CommitAsync());
        }
        await using (var read = await _store.OpenReadAsync("S", file))
        {
            var data = new byte[6];
            await read.ReadExactlyAsync(data);
            Assert.Equal([1, 2, 3, 4, 5, 6], data);
        }
        await using (var sink = await _store.CreateSinkAsync("S", MediaFile.New(MediaFolder.Outputs, "mp4"))) await sink.WriteAtAsync(0, [1]);
        Assert.Single(Directory.GetFiles(_root.Path, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Urls_resolve_only_to_real_files_with_safe_names()
    {
        var file = MediaFile.New(MediaFolder.Assets, "jpg");
        await _store.WriteAsync("My Story", file, new MemoryStream(MediaSamples.Jpeg));
        File.WriteAllText(_root.Combine("secret.txt"), "x");
        var url = await _store.GetUrlAsync("My Story", file);
        Assert.Equal(file, _store.Resolve(url)!.Value.File);
        Assert.All((string[])
        [
            "/_asb-media/My%20Story/assets/../../secret.txt", "/_asb-media/..%2F..%2Fx/assets/" + file.FileName, "/_asb-media/My%20Story/assets/secret.txt",
            "/_asb-media/My%20Story/assets/" + new string('a', 32) + ".exe", "/_asb-media/My%20Story/assets/" + new string('a', 32) + ".jpg", "/other", "/_asb-media/",
        ], u => Assert.Null(_store.Resolve(u)));
    }

    [Fact]
    public async Task Unsafe_titles_and_files_are_refused()
    {
        await Assert.ThrowsAsync<ArgumentException>(() => _store.ReadIndexAsync("..\\x"));
        await Assert.ThrowsAsync<ArgumentException>(() => _store.OpenReadAsync("S", new(MediaFolder.Assets, "../../x", "jpg")));
    }

    [Fact]
    public async Task Deleting_a_story_removes_its_media()
    {
        await _store.WriteIndexAsync("S", "{}");
        await _store.DeleteStoryAsync("S");
        Assert.Empty(Directory.GetDirectories(_root.Path));
        Assert.Empty(await _store.ListAsync("S"));
    }
}
