namespace AIStoryBuildersV2.Shared.Mcp;

/// <summary>
/// The open window's services and dispatcher, for MCP tools that need them (MC-D6): media jobs use the web view's
/// <c>IJSRuntime</c>. <c>UiScopeRegistrar</c>, rendered once in the layout, registers itself.
/// </summary>
public sealed class UiScope
{
    public const string NoWindow = "Open the AI StoryBuilders window first.";
    public const string WindowClosed = "Window closed; call again.";
    readonly object _gate = new();
    Registration? _current;

    sealed record Registration(IServiceProvider Services, Func<Func<Task>, Task> Dispatch);

    public bool IsOpen { get { lock (_gate) return _current is not null; } }

    public object Register(IServiceProvider services, Func<Func<Task>, Task> dispatch)
    {
        var r = new Registration(services, dispatch);
        lock (_gate) _current = r;
        return r;
    }

    public void Unregister(object token)
    {
        lock (_gate) if (ReferenceEquals(_current, token)) _current = null;
    }

    /// <summary>Runs <paramref name="work"/> on the window's dispatcher with the window's services.</summary>
    /// <exception cref="McpToolException">No window is open, or it closed during the call.</exception>
    public async Task<T> RunAsync<T>(Func<IServiceProvider, Task<T>> work)
    {
        Registration r;
        lock (_gate) r = _current ?? throw new McpToolException(NoWindow);
        T result = default!;
        try { await r.Dispatch(async () => result = await work(r.Services)); }
        catch (ObjectDisposedException) { throw new McpToolException(WindowClosed); }
        return result;
    }

    /// <summary>The window's services without the dispatcher, for reads that don't render, or null.</summary>
    public IServiceProvider? Services { get { lock (_gate) return _current?.Services; } }
}
