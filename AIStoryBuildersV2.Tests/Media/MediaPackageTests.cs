using System.IO.Compression;
using System.Text;
using AIStoryBuildersV2.Shared.Media;
using AIStoryBuildersV2.Shared.Stories;

namespace AIStoryBuildersV2.Tests.Media;

public sealed class MediaPackageTests : IDisposable
{
    readonly ServiceFixture _from = new(), _to = new(writeBefore: false);
    readonly TempDir _rootA = new(), _rootB = new();
    readonly DiskMediaStore _storeA, _storeB;
    readonly MediaIndexService _indexA, _indexB;
    readonly MediaPackageService _export, _import;
    static string Title => FixtureFactory.Title;

    public MediaPackageTests()
    {
        (_storeA, _storeB) = (new(_rootA.Path, new NoExport()), new(_rootB.Path, new NoExport()));
        (_indexA, _indexB) = (new(_storeA, _from.Service, _from.Log), new(_storeB, _to.Service, _to.Log));
        _export = new(_from.Service, _indexA, _storeA, _from.Persistence, new TestHost(_from.Dir.Path), _from.Log);
        _import = new(_to.Service, _indexB, _storeB, _to.Persistence, new TestHost(_to.Dir.Path), _to.Log);
    }

    public void Dispose() { _indexA.Dispose(); _indexB.Dispose(); _from.Dispose(); _to.Dispose(); _rootA.Dispose(); _rootB.Dispose(); }

    async Task<MemoryStream> PackageAsync(bool outputs = false)
    {
        var text = _from.Service.GetParagraphs(_from.Chapter(1))[0].ParagraphContent;
        await _indexA.UpdateAsync(Title, i =>
        {
            var entry = MediaJobService.EntryFor(i, 1, 1, text);
            entry.Prompt = new() { Text = "p", Origin = MediaOrigin.User, TextHash = entry.TextHash };
        });
        await _indexA.AddAssetAsync(Title, "x", new("image/jpeg", MediaSamples.Jpeg), "h", null, i => i.At(1, 1)!.Images[ImageStyle.Sketch] = new());
        var output = MediaFile.New(MediaFolder.Outputs, "mp4");
        await _storeA.WriteAsync(Title, output, new MemoryStream([0, 0, 0, 24, .. "ftypmp42"u8]));
        await _indexA.UpdateAsync(Title, i => i.Outputs.Add(new() { Id = output.Id, Ext = "mp4", FileName = "v.mp4", Kind = MediaOutputKind.Video }));
        var stream = new MemoryStream();
        await _export.ExportAsync(_from.Story, outputs, stream);
        stream.Position = 0;
        return stream;
    }

    static MemoryStream Change(MemoryStream package, Action<ZipArchive> change)
    {
        var copy = new MemoryStream();
        package.Position = 0;
        package.CopyTo(copy);
        using (var zip = new ZipArchive(copy, ZipArchiveMode.Update, leaveOpen: true)) change(zip);
        copy.Position = 0;
        return copy;
    }

    static void Replace(ZipArchive zip, string name, byte[] data)
    {
        zip.GetEntry(name)?.Delete();
        using var s = zip.CreateEntry(name).Open();
        s.Write(data);
    }

    static string Text(ZipArchive zip, string name)
    {
        using var r = new StreamReader(zip.GetEntry(name)!.Open());
        return r.ReadToEnd();
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 1)]
    public async Task Export_then_import_gives_the_same_story_and_media(bool outputs, int files)
    {
        var package = await PackageAsync(outputs);
        Assert.True(MediaPackageService.IsMediaPackage(package));
        var result = await _import.ImportAsync(package);
        Assert.True(result.Imported, result.Message);
        Assert.Equal(0, result.Dropped);
        var index = await _indexB.ReconcileAsync(_to.Story);
        var slot = index.At(1, 1)!.Images[ImageStyle.Sketch];
        await using var image = await _storeB.OpenReadAsync(Title, slot.File!);
        Assert.Equal(MediaSamples.Jpeg.Length, image.Length);
        Assert.Equal("p", index.At(1, 1)!.Prompt!.Text);
        Assert.Equal(files, index.Outputs.Count);
        Assert.Equal(_from.Service.GetParagraphs(_from.Chapter(1)).Select(p => p.ParagraphContent), _to.Service.GetParagraphs(_to.Chapter(1)).Select(p => p.ParagraphContent));
    }

    [Fact]
    public async Task Earlier_versions_refuse_the_file_and_write_nothing()
    {
        Assert.False(AIStoryBuildersService.IsSupportedVersion(MediaConstants.PackageManifestVersion));
        // The .stybld importer is 4.0's, unchanged, so this is what 4.0 does with a renamed file.
        Assert.Equal(AIStoryBuildersService.ImportMessages.Incompatible, await _to.Service.ImportProjectAsync((await PackageAsync()).ToArray()));
        Assert.Empty(await _to.Service.GetStorysAsync());
    }

    [Fact]
    public async Task The_manifest_comes_first_and_the_inner_stybld_is_an_ordinary_one()
    {
        using var zip = new ZipArchive(await PackageAsync());
        Assert.Equal("Manifest.config", zip.Entries[0].FullName);
        using var inner = new MemoryStream();
        using (var s = zip.GetEntry("story.stybld")!.Open()) s.CopyTo(inner);
        Assert.False(MediaPackageService.IsMediaPackage(inner));
        Assert.Equal(AIStoryBuildersService.ImportMessages.Success(Title), await _to.Service.ImportProjectAsync(inner.ToArray()));
    }

    [Fact]
    public async Task A_newer_format_is_refused()
    {
        var package = Change(await PackageAsync(), zip => Replace(zip, "Manifest.config", Encoding.UTF8.GetBytes(Text(zip, "Manifest.config").Replace("\"FormatVersion\":1", "\"FormatVersion\":2"))));
        var result = await _import.ImportAsync(package);
        Assert.Equal(MediaPackageService.NewerFormatMessage, result.Message);
        Assert.Empty(await _to.Service.GetStorysAsync());
    }

    [Fact]
    public async Task An_existing_story_and_its_media_are_not_touched()
    {
        Assert.True((await _import.ImportAsync(await PackageAsync())).Imported);
        var before = Directory.GetFiles(_rootB.Path, "*", SearchOption.AllDirectories);
        var again = await _import.ImportAsync(await PackageAsync());
        Assert.Equal(AIStoryBuildersService.ImportMessages.Exists(Title), again.Message);
        Assert.Equal(before, Directory.GetFiles(_rootB.Path, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public async Task Damaged_or_disguised_files_are_dropped_and_the_story_still_arrives()
    {
        var package = Change(await PackageAsync(), zip => Replace(zip, zip.Entries.Single(e => e.FullName.EndsWith(".jpg")).FullName, "<svg onload=alert(1)>"u8.ToArray()));
        var result = await _import.ImportAsync(package);
        Assert.True(result.Imported);
        Assert.Equal(1, result.Dropped);
        Assert.Null((await _indexB.ReconcileAsync(_to.Story)).At(1, 1)!.Images[ImageStyle.Sketch].AssetId);
    }

    [Fact]
    public async Task Forged_names_and_unsafe_paths_write_nothing_outside()
    {
        var forged = Change(await PackageAsync(), zip =>
        {
            var json = Text(zip, "media/media.json");
            var id = System.Text.RegularExpressions.Regex.Match(json, "\"assetId\": \"([0-9a-f]{32})\"").Groups[1].Value;
            Replace(zip, "media/media.json", Encoding.UTF8.GetBytes(json.Replace(id, "..\\\\..\\\\evil")));
        });
        Assert.Equal(1, (await _import.ImportAsync(forged)).Dropped);
        await _to.Service.DeleteStoryAsync(Title);

        var unsafePath = Change(await PackageAsync(), zip => Replace(zip, "../evil.txt", [1]));
        Assert.False((await _import.ImportAsync(unsafePath)).Imported);
        Assert.Empty(await _to.Service.GetStorysAsync());
    }

    [Fact]
    public async Task A_damaged_index_leaves_no_half_import()
    {
        var package = Change(await PackageAsync(), zip => Replace(zip, "media/media.json", "{nope"u8.ToArray()));
        Assert.False((await _import.ImportAsync(package)).Imported);
        Assert.Empty(await _to.Service.GetStorysAsync());
        Assert.Empty(await _storeB.ListAsync(Title));
    }

    [Theory]
    [InlineData("not a zip")]
    [InlineData("")]
    public void Other_files_are_not_media_packages(string content)
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(content));
        Assert.False(MediaPackageService.IsMediaPackage(stream));
        Assert.Equal(0, stream.Position);
    }
}
