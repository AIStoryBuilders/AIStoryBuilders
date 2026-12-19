using System.Text.RegularExpressions;

namespace AIStoryBuildersV2.Shared.Media;

public enum MediaFolder { Assets, Outputs }

/// <summary>A media file. IDs are 32 hex digits and extensions come from a short list, so a path can't be forged (§9).</summary>
public sealed partial record MediaFile(MediaFolder Folder, string Id, string Ext)
{
    [GeneratedRegex("^[0-9a-f]{32}\\z")] private static partial Regex IdPattern();
    static readonly string[] Extensions = ["jpg", "png", "webp", "wav", "mp4", "m4a", "webm", "json"];

    public bool IsValid => IdPattern().IsMatch(Id) && Extensions.Contains(Ext) && Enum.IsDefined(Folder);
    public string FileName => Id + "." + Ext;
    public string FolderName => Folder == MediaFolder.Assets ? "assets" : "outputs";
    public static MediaFile New(MediaFolder folder, string ext) => new(folder, Guid.NewGuid().ToString("N"), ext);

    public static MediaFile? Parse(string folder, string fileName)
    {
        var dot = fileName.IndexOf('.');
        if (dot <= 0 || folder is not ("assets" or "outputs")) return null;
        var file = new MediaFile(folder == "assets" ? MediaFolder.Assets : MediaFolder.Outputs, fileName[..dot], fileName[(dot + 1)..]);
        return file.IsValid ? file : null;
    }

    public string ContentType => Ext switch
    {
        "jpg" => "image/jpeg",
        "png" => "image/png",
        "webp" => "image/webp",
        "wav" => "audio/wav",
        "mp4" => "video/mp4",
        "m4a" => "audio/mp4",
        "webm" => "video/webm",
        _ => "application/json",
    };

    public static string? ExtensionFor(string mimeType) => mimeType.Split(';')[0].Trim().ToLowerInvariant() switch
    {
        "image/jpeg" or "image/jpg" => "jpg",
        "image/png" => "png",
        "image/webp" => "webp",
        "audio/wav" or "audio/x-wav" or "audio/wave" => "wav",
        "video/mp4" => "mp4",
        _ => null,
    };

    /// <summary>Whether a file starts the way its extension says. Imported packages and provider replies are untrusted.</summary>
    public static bool MatchesContent(string ext, ReadOnlySpan<byte> head) => ext switch
    {
        "jpg" => head.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]),
        "png" => head.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]),
        "webp" => head.Length >= 12 && head.StartsWith("RIFF"u8) && head[8..].StartsWith("WEBP"u8),
        "wav" => head.Length >= 12 && head.StartsWith("RIFF"u8) && head[8..].StartsWith("WAVE"u8),
        "mp4" or "m4a" => head.Length >= 8 && head[4..].StartsWith("ftyp"u8),
        "webm" => head.StartsWith((ReadOnlySpan<byte>)[0x1A, 0x45, 0xDF, 0xA3]),
        _ => false,
    };
}

public sealed record MediaFileInfo(MediaFile File, long Bytes);
public sealed record MediaBytes(string MimeType, byte[] Data);

/// <summary>A file being written at offsets, as the MP4 writer needs. Disposed without a commit, it leaves nothing behind.</summary>
public interface IMediaWriteSink : IAsyncDisposable
{
    Task WriteAtAsync(long position, byte[] data);

    /// <returns>The size of the finished file.</returns>
    Task<long> CommitAsync();
}

/// <summary>Media files and the index of each story, outside the story folder (SM2). Desktop: disk. Browser: OPFS.</summary>
public interface IMediaStore
{
    Task<string?> ReadIndexAsync(string title, CancellationToken ct = default);

    /// <summary>Replaces the index in one step: a failed write leaves the old one.</summary>
    Task WriteIndexAsync(string title, string json, CancellationToken ct = default);
    Task<Stream> OpenReadAsync(string title, MediaFile file, CancellationToken ct = default);
    Task WriteAsync(string title, MediaFile file, Stream content, CancellationToken ct = default);
    Task DeleteAsync(string title, MediaFile file, CancellationToken ct = default);
    Task<IReadOnlyList<MediaFileInfo>> ListAsync(string title, CancellationToken ct = default);
    Task DeleteStoryAsync(string title, CancellationToken ct = default);

    /// <summary>An address for img, audio, video and fetch. Give it back to <see cref="ReleaseUrl"/>.</summary>
    Task<string> GetUrlAsync(string title, MediaFile file, CancellationToken ct = default);
    void ReleaseUrl(string url);
    Task<IMediaWriteSink> CreateSinkAsync(string title, MediaFile file, CancellationToken ct = default);

    /// <summary>Lets the user keep a copy. false when they cancelled.</summary>
    Task<bool> SaveCopyAsync(string title, MediaFile file, string suggestedName, CancellationToken ct = default);
}
