namespace AIStoryBuildersV2.Shared.Media;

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
