using System.IO.Compression;
using System.Text.Json;
using AIStoryBuildersV2.Shared.Stories;
using AIStoryBuildersV2.Shared.Stories.Storage;

namespace AIStoryBuildersV2.Shared.Media;

/// <param name="Dropped">Files that were missing or not what they claimed to be.</param>
public sealed record MediaImportResult(bool Imported, string Title, string Message, int Dropped = 0);

/// <summary>
/// .stybldmedia: an ordinary .stybld plus its media (Docs/File-Formats.md, SM §6.7). Its Manifest.config carries a version above the
/// gate in V1 and 4.0, so they refuse the file whatever its extension says (SM1).
/// </summary>
public sealed class MediaPackageService(AIStoryBuildersService stories, MediaIndexService index, IMediaStore store, IStoryPersistence persistence,
                                        IHostCapabilities host, LogService log)
{
    const string ManifestName = "Manifest.config", StoryName = "story.stybld", IndexName = "media/media.json";
    const long GB = 1024L * 1024 * 1024, MB = 1024 * 1024;

    public const string NewerFormatMessage = "This file was made by a newer version of AI Story Builders. Please update.";

    public static ZipLimits Limits(bool isBrowser) => isBrowser
        ? new(MaxEntries: 10_000, MaxEntryBytes: 200 * MB, MaxTotalBytes: 250 * MB)
        : new(MaxEntries: 50_000, MaxEntryBytes: 2 * GB, MaxTotalBytes: 8 * GB);

    sealed record Manifest(string Version, string Title, string Style, string Theme, string Synopsis, string ExportedDate, string WorldFacts,
                           string? Format, int FormatVersion, int AssetCount, long AssetBytes);

    // Export

    /// <summary>How big a package would be, before it is made.</summary>
    public async Task<(int Images, int Recordings, int Clips, long Bytes, long OutputBytes)> MeasureAsync(Story story, CancellationToken ct = default)
    {
        var current = await index.ReconcileAsync(story, ct);
        var sizes = (await store.ListAsync(story.Title, ct)).ToDictionary(f => f.File, f => f.Bytes);
        var files = Referenced(current).ToList();
        return (files.Count(f => f.Ext is "jpg" or "png" or "webp"), files.Count(f => f.Ext == "wav"), files.Count(f => f.Ext is "mp4" or "webm"),
            files.Sum(f => sizes.GetValueOrDefault(f)), current.Outputs.Sum(o => sizes.GetValueOrDefault(o.File)));
    }

    public async Task ExportAsync(Story story, bool includeOutputs, Stream target, IProgress<int>? percent = null, CancellationToken ct = default)
    {
        await persistence.FlushAsync(story.Title, ct);
        var current = await index.ReconcileStrictAsync(story, ct);
        var have = (await store.ListAsync(story.Title, ct)).ToDictionary(f => f.File, f => f.Bytes);
        var copy = JsonSerializer.Deserialize<MediaIndex>(JsonSerializer.Serialize(current, MediaJson.Options), MediaJson.Options)!;
        copy.Outputs.RemoveAll(o => !includeOutputs || !have.ContainsKey(o.File));
        var files = Referenced(copy).Where(have.ContainsKey).Distinct().ToList();
        files.AddRange(copy.Outputs.Select(o => o.File));
        var full = (await stories.GetStorysAsync()).FirstOrDefault(s => StoryTitle.SameTitle(s.Title, story.Title)) ?? story;
        var total = files.Sum(f => have[f]);

        using var zip = new ZipArchive(target, ZipArchiveMode.Create, leaveOpen: true);
        // First entry, so a reader finds the version before anything else.
        Write(zip, ManifestName, JsonSerializer.SerializeToUtf8Bytes(new Manifest(MediaConstants.PackageManifestVersion, story.Title, "", "", "",
            DateTimeOffset.UtcNow.ToString("O"), "", MediaConstants.PackageFormat, MediaConstants.PackageFormatVersion, files.Count, total)));
        Write(zip, StoryName, stories.ExportProject(full));
        Write(zip, IndexName, JsonSerializer.SerializeToUtf8Bytes(copy, MediaJson.Options));
        long done = 0;
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            // Images, sound and video are already compressed.
            await using var entry = zip.CreateEntry(PathOf(file), CompressionLevel.NoCompression).Open();
            await using var source = await store.OpenReadAsync(story.Title, file, ct);
            await source.CopyToAsync(entry, ct);
            done += have[file];
            percent?.Report(total == 0 ? 100 : (int)(100 * done / total));
        }
    }

    static IEnumerable<MediaFile> Referenced(MediaIndex i) => i.Slots().Select(s => s.Slot.File).OfType<MediaFile>();
    static string PathOf(MediaFile file) => $"media/{file.FolderName}/{file.FileName}";

    static void Write(ZipArchive zip, string name, byte[] data)
    {
        using var entry = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
        entry.Write(data);
    }

    // Import

    /// <summary>Whether a file is a media package. Anything else, even a damaged file, answers false and takes the ordinary import.</summary>
    public static bool IsMediaPackage(Stream source)
    {
        var start = source.Position;
        try
        {
            using var zip = new ZipArchive(source, ZipArchiveMode.Read, leaveOpen: true);
            return ReadManifest(zip)?.Format == MediaConstants.PackageFormat;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException) { return false; }
        finally { source.Position = start; }
    }

    static Manifest? ReadManifest(ZipArchive zip)
    {
        if (zip.GetEntry(ManifestName) is not { Length: < 1_000_000 } entry) return null;
        try
        {
            using var stream = entry.Open();
            return JsonSerializer.Deserialize<Manifest>(stream);
        }
        catch (JsonException) { return null; }
    }

    public async Task<MediaImportResult> ImportAsync(Stream source, IProgress<int>? percent = null, CancellationToken ct = default)
    {
        string? title = null;
        try
        {
            var limits = Limits(host.IsBrowser);
            using var zip = new ZipArchive(source, ZipArchiveMode.Read, leaveOpen: true);
            var entries = SafeZip.ValidatedEntries(zip, limits);
            if (ReadManifest(zip) is not { Format: MediaConstants.PackageFormat } manifest) return new(false, "", AIStoryBuildersService.ImportMessages.Incompatible);
            if (manifest.FormatVersion > MediaConstants.PackageFormatVersion) return new(false, "", NewerFormatMessage);
            var byPath = entries.GroupBy(e => e.Path).ToDictionary(g => g.Key, g => g.First().Entry);
            if (!byPath.TryGetValue(StoryName, out var story)) return new(false, "", AIStoryBuildersService.ImportMessages.Incompatible);

            var stybld = Read(story, StoryStorageConstants.MaxStybldImportBytes);
            // The title that counts is the inner story's, because that is what gets imported.
            var inner = InnerTitle(stybld);
            var message = await stories.ImportProjectAsync(stybld);
            if (inner is null || message != AIStoryBuildersService.ImportMessages.Success(inner)) return new(false, inner ?? "", message);
            title = inner;

            // The package is complete, so leftovers of an earlier story with this title go.
            await store.DeleteStoryAsync(title, ct);
            index.Forget();
            var imported = byPath.TryGetValue(IndexName, out var json) ? JsonSerializer.Deserialize<MediaIndex>(Read(json, 50 * MB), MediaJson.Options) ?? new() : new();
            imported.Title = title;
            Clean(imported);

            var dropped = 0;
            long done = 0, total = Math.Max(1, manifest.AssetBytes);
            foreach (var (_, slot) in imported.Slots().ToList())
            {
                if (slot.AssetId is null) continue;
                if (slot.File is { IsValid: true, Ext: not "json" } file && await CopyAsync(title, file, byPath, limits, ct)) done += byPath[PathOf(file)].Length;
                else
                {
                    (slot.AssetId, slot.Ext, slot.InputHash, slot.Seconds) = (null, null, null, null);
                    dropped++;
                }
                percent?.Report((int)Math.Min(100, 100 * done / total));
            }
            foreach (var output in imported.Outputs.ToList())
            {
                if (output.File.IsValid && await CopyAsync(title, output.File, byPath, limits, ct)) continue;
                imported.Outputs.Remove(output);
                dropped++;
            }
            await store.WriteIndexAsync(title, JsonSerializer.Serialize(imported, MediaJson.Options), ct);
            log.WriteToLog($"Media imported {title}" + (dropped > 0 ? $" ({dropped} files dropped)" : ""));
            return new(true, title, dropped == 0 ? message : $"{message} {dropped} media files were missing or damaged and were left out.", dropped);
        }
        catch (Exception ex)
        {
            if (title is not null)
            {
                // No half import: the story goes again if its media can't be stored.
                index.Forget();
                try { await store.DeleteStoryAsync(title, CancellationToken.None); } catch (Exception) { /* best effort */ }
                try { await stories.DeleteStoryAsync(title); } catch (Exception) { /* best effort */ }
            }
            if (ex is OperationCanceledException) throw;
            log.WriteToLog($"Media import failed ({ex.GetType().Name}): {ex.Message}");
            return new(false, title ?? "", ex.Message);
        }
    }

    static string? InnerTitle(byte[] stybld)
    {
        using var zip = new ZipArchive(new MemoryStream(stybld), ZipArchiveMode.Read);
        return ReadManifest(zip)?.Title;
    }

    static byte[] Read(ZipArchiveEntry entry, long max)
    {
        using var source = entry.Open();
        using var copy = new MemoryStream();
        SafeZip.CopyBounded(source, copy, max, max);
        return copy.ToArray();
    }

    /// <summary>Copies one file when it is there and starts the way its type should.</summary>
    async Task<bool> CopyAsync(string title, MediaFile file, Dictionary<string, ZipArchiveEntry> entries, ZipLimits limits, CancellationToken ct)
    {
        if (!entries.TryGetValue(PathOf(file), out var entry)) return false;
        await using (var head = entry.Open())
        {
            var start = new byte[16];
            var read = await head.ReadAtLeastAsync(start, start.Length, throwOnEndOfStream: false, ct);
            if (!MediaFile.MatchesContent(file.Ext, start.AsSpan(0, read))) return false;
        }
        await using var source = entry.Open();
        await store.WriteAsync(title, file, new BoundedStream(source, limits.MaxEntryBytes), ct);
        return true;
    }

    /// <summary>An imported index is untrusted: text is cut to its limits and repeated or empty keys are repaired.</summary>
    static void Clean(MediaIndex i)
    {
        static string Cut(string? s, int max) => s is null ? "" : s.Length <= max ? s : s[..max];
        foreach (var s in i.Sheets) s.Description = Cut(s.Description, MediaConstants.MaxSheetDescriptionChars);
        var keys = new HashSet<string>();
        foreach (var p in i.Paragraphs)
        {
            if (string.IsNullOrEmpty(p.Key) || !keys.Add(p.Key)) keys.Add(p.Key = Guid.NewGuid().ToString("N"));
            if (p.Prompt is { } prompt) prompt.Text = Cut(prompt.Text, MediaConstants.MaxPromptChars);
        }
        foreach (var o in i.Outputs) o.FileName = StoryFormat.SanitizeFileName(Cut(o.FileName, 180));
    }

    /// <summary>Stops a file that inflates past its limit, whatever its header says.</summary>
    sealed class BoundedStream(Stream inner, long max) : Stream
    {
        long _read;
        int Count(int n) => (_read += n) > max ? throw new SafeZip.ZipLimitExceededException(SafeZip.TooLargeMessage) : n;
        public override int Read(byte[] buffer, int offset, int count) => Count(inner.Read(buffer, offset, count));
        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) => Count(await inner.ReadAsync(buffer, ct));
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _read; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }
}
