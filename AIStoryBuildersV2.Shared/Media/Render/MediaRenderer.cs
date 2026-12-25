using Microsoft.JSInterop;

namespace AIStoryBuildersV2.Shared.Media;

/// <summary>Encodes in the web view with WebCodecs, in both hosts (SM19). Scoped, because IJSRuntime is.</summary>
public sealed class MediaRenderer(IJSRuntime js) : IMediaRenderer, IAsyncDisposable
{
    Task<IJSObjectReference>? _module;
    RenderSupport? _support;

    Task<IJSObjectReference> ModuleAsync() =>
        _module is { IsFaulted: false } ? _module : _module = js.InvokeAsync<IJSObjectReference>("import", "./_content/AIStoryBuildersV2.Shared/media/asb-media.js").AsTask();

    public async Task<RenderSupport> GetSupportAsync()
    {
        try { return _support ??= await (await ModuleAsync()).InvokeAsync<RenderSupport>("support"); }
        catch (JSException) { return new(false, false, false, false); }
    }

    public async Task<double> RenderAsync(RenderPlan plan, IMediaWriteSink sink, IProgress<double>? progress, CancellationToken ct)
    {
        var module = await ModuleAsync();
        var id = Guid.NewGuid().ToString("N");
        var bridge = new Bridge(sink, progress);
        using var target = DotNetObjectReference.Create(bridge);
        await using var stop = ct.Register(() => _ = module.InvokeVoidAsync("cancel", id).AsTask());
        try
        {
            // Encoding a long story takes a while, so the default JS timeout must not apply.
            var seconds = await module.InvokeAsync<double>("render", Timeout.InfiniteTimeSpan, plan, target, id);
            ct.ThrowIfCancellationRequested();
            return seconds;
        }
        catch (JSException ex)
        {
            ct.ThrowIfCancellationRequested();
            if (bridge.Failure is { } failure) throw new IOException("The file could not be written: " + failure.Message, failure);
            throw new InvalidOperationException("The file could not be encoded. " + ex.Message.Split('\n')[0], ex);
        }
    }

    public async Task<MediaBytes?> LastFrameAsync(string clipUrl, double atSeconds, MediaBytes? start, CancellationToken ct)
    {
        var module = await ModuleAsync();
        var bytes = await module.InvokeAsync<byte[]?>("lastFrame", ct, clipUrl, atSeconds, start?.Data);
        return bytes is { Length: > 0 } ? new("image/jpeg", bytes) : null;
    }

    public async Task<MediaBytes?> CutAsync(string clipUrl, double from, double seconds, CancellationToken ct)
    {
        var bytes = await (await ModuleAsync()).InvokeAsync<byte[]?>("cut", ct, clipUrl, from, seconds);
        return bytes is { Length: > 0 } ? new("video/mp4", bytes) : null;
    }

    public async ValueTask DisposeAsync()
    {
        if (_module is not { IsCompletedSuccessfully: true }) return;
        try { await (await _module).DisposeAsync(); }
        catch (JSDisconnectedException) { }
    }

    public sealed class Bridge(IMediaWriteSink sink, IProgress<double>? progress)
    {
        public Exception? Failure { get; private set; }

        [JSInvokable]
        public async Task WriteAt(long position, byte[] data)
        {
            try { await sink.WriteAtAsync(position, data); }
            catch (Exception ex) { Failure = ex; throw; }
        }

        [JSInvokable]
        public void Progress(double fraction) => progress?.Report(fraction);
    }
}
