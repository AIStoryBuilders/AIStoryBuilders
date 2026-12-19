using AIStoryBuildersV2.Shared.Stories;

namespace AIStoryBuildersV2.Shared.Media;

/// <summary>Desktop storage: Documents\AIStoryBuildersMedia\{Title}\ (SM3). In Shared so tests reach it (D27).</summary>
public sealed class DiskMediaStore(string root, IFileExportService export) : IMediaStore
{
    string StoryFolder(string title) =>
        StoryTitle.IsSafeExistingName(title) ? Path.Combine(root, title) : throw new ArgumentException("Unsafe story title.", nameof(title));
    string IndexPath(string title) => Path.Combine(StoryFolder(title), "media.json");
    string PathOf(string title, MediaFile file) =>
        file.IsValid ? Path.Combine(StoryFolder(title), file.FolderName, file.FileName) : throw new ArgumentException("Unsafe media file.", nameof(file));

    public async Task<string?> ReadIndexAsync(string title, CancellationToken ct = default) =>
        File.Exists(IndexPath(title)) ? await File.ReadAllTextAsync(IndexPath(title), ct) : null;

    public async Task WriteIndexAsync(string title, string json, CancellationToken ct = default)
    {
        Directory.CreateDirectory(StoryFolder(title));
        var temp = IndexPath(title) + ".tmp";
        await File.WriteAllTextAsync(temp, json, StoryFormat.Utf8NoBom, ct);
        await RetryAsync(() => File.Move(temp, IndexPath(title), overwrite: true));
    }

    public Task<Stream> OpenReadAsync(string title, MediaFile file, CancellationToken ct = default) =>
        Task.FromResult<Stream>(new FileStream(PathOf(title, file), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 81920, useAsync: true));

    public async Task WriteAsync(string title, MediaFile file, Stream content, CancellationToken ct = default)
    {
        var path = PathOf(title, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        try
        {
            await using (var target = File.Create(temp)) await content.CopyToAsync(target, ct);
            await RetryAsync(() => File.Move(temp, path, overwrite: true));
        }
        catch
        {
            File.Delete(temp);
            throw;
        }
    }

    public Task DeleteAsync(string title, MediaFile file, CancellationToken ct = default) =>
        File.Exists(PathOf(title, file)) ? RetryAsync(() => File.Delete(PathOf(title, file))) : Task.CompletedTask;

    public Task<IReadOnlyList<MediaFileInfo>> ListAsync(string title, CancellationToken ct = default)
    {
        var result = new List<MediaFileInfo>();
        foreach (var folder in (string[])["assets", "outputs"])
        {
            var path = Path.Combine(StoryFolder(title), folder);
            if (!Directory.Exists(path)) continue;
            foreach (var info in new DirectoryInfo(path).EnumerateFiles())
                if (MediaFile.Parse(folder, info.Name) is { } file) result.Add(new(file, info.Length));
        }
        return Task.FromResult<IReadOnlyList<MediaFileInfo>>(result);
    }

    public Task DeleteStoryAsync(string title, CancellationToken ct = default) =>
        Directory.Exists(StoryFolder(title)) ? RetryAsync(() => Directory.Delete(StoryFolder(title), recursive: true)) : Task.CompletedTask;

    /// <summary>Served by the desktop app's MainPage.</summary>
    public Task<string> GetUrlAsync(string title, MediaFile file, CancellationToken ct = default) =>
        Task.FromResult($"{MediaConstants.UrlPrefix}{Uri.EscapeDataString(title)}/{file.FolderName}/{file.FileName}");

    /// <summary>The file behind an address made by <see cref="GetUrlAsync"/>, or null. Each part is checked; the raw path is never used.</summary>
    public (string Path, MediaFile File)? Resolve(string absolutePath)
    {
        if (!absolutePath.StartsWith(MediaConstants.UrlPrefix, StringComparison.Ordinal)) return null;
        var parts = absolutePath[MediaConstants.UrlPrefix.Length..].Split('/');
        if (parts.Length != 3) return null;
        var title = Uri.UnescapeDataString(parts[0]);
        if (MediaFile.Parse(parts[1], parts[2]) is not { } file || !StoryTitle.IsSafeExistingName(title)) return null;
        var path = PathOf(title, file);
        return File.Exists(path) ? (path, file) : null;
    }

    public void ReleaseUrl(string url) { }

    public Task<IMediaWriteSink> CreateSinkAsync(string title, MediaFile file, CancellationToken ct = default)
    {
        var path = PathOf(title, file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return Task.FromResult<IMediaWriteSink>(new FileSink(path));
    }

    public async Task<bool> SaveCopyAsync(string title, MediaFile file, string suggestedName, CancellationToken ct = default)
    {
        await using var source = await OpenReadAsync(title, file, ct);
        return await export.SaveAsync(suggestedName, source, file.ContentType, ct);
    }

    /// <summary>OneDrive and virus scanners hold new files for a moment (R9).</summary>
    static async Task RetryAsync(Action action)
    {
        for (var attempt = 0; ; attempt++)
        {
            try { action(); return; }
            catch (Exception ex) when (attempt < 5 && ex is IOException or UnauthorizedAccessException) { await Task.Delay(100 * (attempt + 1)); }
        }
    }

    sealed class FileSink(string path) : IMediaWriteSink
    {
        readonly FileStream _stream = new(path + ".tmp", FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
        readonly SemaphoreSlim _gate = new(1, 1);
        bool _committed;

        public async Task WriteAtAsync(long position, byte[] data)
        {
            await _gate.WaitAsync();
            try
            {
                _stream.Position = position;
                await _stream.WriteAsync(data);
            }
            finally { _gate.Release(); }
        }

        public async Task<long> CommitAsync()
        {
            await _stream.FlushAsync();
            var length = _stream.Length;
            await _stream.DisposeAsync();
            await RetryAsync(() => File.Move(path + ".tmp", path, overwrite: true));
            _committed = true;
            return length;
        }

        public async ValueTask DisposeAsync()
        {
            await _stream.DisposeAsync();
            if (!_committed) File.Delete(path + ".tmp");
        }
    }
}
