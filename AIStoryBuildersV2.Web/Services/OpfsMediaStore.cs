using System.Text;
using AIStoryBuildersV2.Shared.Knowledge;
using AIStoryBuildersV2.Shared.Media;
using AIStoryBuildersV2.Shared.Stories;
using Microsoft.JSInterop;

namespace AIStoryBuildersV2.Web.Services;

/// <summary>
/// Browser storage for media: the origin private file system, under media/{Title}/ (SM23). Story text stays in localStorage.
/// The JavaScript side is asb-opfs.js.
/// </summary>
public sealed class OpfsMediaStore(IJSRuntime js) : IMediaStore
{
    Task<IJSObjectReference>? _module;

    Task<IJSObjectReference> ModuleAsync() =>
        _module is { IsFaulted: false } ? _module : _module = js.InvokeAsync<IJSObjectReference>("import", "./_content/AIStoryBuildersV2.Shared/media/asb-opfs.js").AsTask();

    static string[] Folder(string title, MediaFile file) =>
        StoryTitle.IsSafeExistingName(title) && file.IsValid ? ["media", title, file.FolderName] : throw new ArgumentException("Unsafe story title or media file.");
    static string[] Folder(string title) =>
        StoryTitle.IsSafeExistingName(title) ? ["media", title] : throw new ArgumentException("Unsafe story title.", nameof(title));

    async Task<T> CallAsync<T>(string name, CancellationToken ct, params object?[] args)
    {
        try { return await (await ModuleAsync()).InvokeAsync<T>(name, ct, args); }
        catch (JSException ex) when (ex.Message.Contains("Quota", StringComparison.OrdinalIgnoreCase)) { throw new StorageQuotaExceededException(0); }
        catch (JSException ex) { throw new IOException("Browser storage: " + ex.Message.Split('\n')[0], ex); }
    }

    public async Task<string?> ReadIndexAsync(string title, CancellationToken ct = default) => await CallAsync<string?>("readText", ct, Folder(title), "media.json");

    public async Task WriteIndexAsync(string title, string json, CancellationToken ct = default) =>
        await CallAsync<bool>("writeBytes", ct, Folder(title), "media.json", Encoding.UTF8.GetBytes(json));

    public async Task<Stream> OpenReadAsync(string title, MediaFile file, CancellationToken ct = default) =>
        new MemoryStream(await CallAsync<byte[]>("readBytes", ct, Folder(title, file), file.FileName));

    public async Task WriteAsync(string title, MediaFile file, Stream content, CancellationToken ct = default)
    {
        using var copy = new MemoryStream();
        await content.CopyToAsync(copy, ct);
        await CallAsync<bool>("writeBytes", ct, Folder(title, file), file.FileName, copy.ToArray());
    }

    public async Task DeleteAsync(string title, MediaFile file, CancellationToken ct = default) => await CallAsync<bool>("remove", ct, Folder(title, file), file.FileName);

    sealed record Listed(string Folder, string Name, long Size);

    public async Task<IReadOnlyList<MediaFileInfo>> ListAsync(string title, CancellationToken ct = default) =>
        [.. (await CallAsync<Listed[]>("list", ct, (object)Folder(title))).Select(l => (File: MediaFile.Parse(l.Folder, l.Name), l.Size)).Where(x => x.File is not null).Select(x => new MediaFileInfo(x.File!, x.Size))];

    public async Task DeleteStoryAsync(string title, CancellationToken ct = default) => await CallAsync<bool>("remove", ct, (object)new[] { "media" }, Folder(title)[1]);

    public async Task<string> GetUrlAsync(string title, MediaFile file, CancellationToken ct = default) =>
        await CallAsync<string>("url", ct, Folder(title, file), file.FileName, file.ContentType);

    public void ReleaseUrl(string url) => _ = js.InvokeVoidAsync("URL.revokeObjectURL", url).AsTask();

    public async Task<IMediaWriteSink> CreateSinkAsync(string title, MediaFile file, CancellationToken ct = default)
    {
        try { return new Sink(await (await ModuleAsync()).InvokeAsync<IJSObjectReference>("openSink", ct, Folder(title, file), file.FileName)); }
        catch (JSException ex) { throw new IOException("Browser storage: " + ex.Message.Split('\n')[0], ex); }
    }

    /// <summary>The download is made in the browser, so a long video never passes through .NET memory.</summary>
    public async Task<bool> SaveCopyAsync(string title, MediaFile file, string suggestedName, CancellationToken ct = default) =>
        await CallAsync<bool>("download", ct, Folder(title, file), file.FileName, file.ContentType, suggestedName);

    sealed class Sink(IJSObjectReference js) : IMediaWriteSink
    {
        bool _done;

        public async Task WriteAtAsync(long position, byte[] data) => await js.InvokeVoidAsync("writeAt", position, data);

        public async Task<long> CommitAsync()
        {
            var size = await js.InvokeAsync<long>("commit", Timeout.InfiniteTimeSpan);
            _done = true;
            return size;
        }

        public async ValueTask DisposeAsync()
        {
            if (!_done) await js.InvokeVoidAsync("abort");
            await js.DisposeAsync();
        }
    }
}
