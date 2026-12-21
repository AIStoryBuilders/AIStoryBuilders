namespace AIStoryBuildersV2.Shared.Mcp;

/// <summary>The local MCP server's settings. Off by default (MC-D3).</summary>
public sealed record McpSettings(bool Enabled = false, int Port = McpSettings.DefaultPort)
{
    public const int DefaultPort = 47321;
    public const int MinPort = 1024, MaxPort = 65535;
}

/// <summary>Where the host keeps <see cref="McpSettings"/>. The Windows app uses Preferences.</summary>
public interface IMcpSettingsStore
{
    Task<McpSettings> LoadAsync();
    Task SaveAsync(McpSettings settings);
}

/// <summary>For hosts without an MCP server: nothing is kept.</summary>
public sealed class NoMcpSettingsStore : IMcpSettingsStore
{
    public Task<McpSettings> LoadAsync() => Task.FromResult(new McpSettings());
    public Task SaveAsync(McpSettings settings) => Task.CompletedTask;
}

public sealed class McpSettingsService(IMcpSettingsStore store)
{
    McpSettings? _current;

    public event Action? Changed;

    public async Task<McpSettings> GetAsync() => _current ??= Valid(await store.LoadAsync());

    /// <exception cref="ArgumentOutOfRangeException">The port is outside 1024–65535.</exception>
    public async Task SaveAsync(McpSettings settings)
    {
        if (settings.Port is < McpSettings.MinPort or > McpSettings.MaxPort)
            throw new ArgumentOutOfRangeException(nameof(settings), $"The port must be between {McpSettings.MinPort} and {McpSettings.MaxPort}.");
        await store.SaveAsync(settings);
        _current = settings;
        Changed?.Invoke();
    }

    static McpSettings Valid(McpSettings s) => s.Port is < McpSettings.MinPort or > McpSettings.MaxPort ? s with { Port = McpSettings.DefaultPort } : s;
}

public enum McpServerState { Off, Starting, Running, Failed }

/// <summary>The Windows host implements it; the Settings panel shows it.</summary>
public interface IMcpServerStatus
{
    McpServerState State { get; }

    /// <summary>For example "http://127.0.0.1:47321/mcp".</summary>
    string? Url { get; }

    /// <summary>For example "Port 47321 is in use."</summary>
    string? Error { get; }
    event Action? Changed;
}

public sealed class NoMcpServerStatus : IMcpServerStatus
{
    public McpServerState State => McpServerState.Off;
    public string? Url => null;
    public string? Error => null;
    public event Action? Changed { add { } remove { } }
}
