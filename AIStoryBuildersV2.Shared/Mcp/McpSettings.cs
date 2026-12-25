using System.Text.Json;
using System.Text.Json.Serialization;

namespace AIStoryBuildersV2.Shared.Mcp;

/// <summary>What kind of work a tool does. The user picks the groups agents may use (WM §5.3).</summary>
[Flags]
public enum AgentToolGroups
{
    None = 0,
    Read = 1,
    Edit = 2,
    AiWriting = 4,
    Media = 8,
    Knowledge = 16,
    Settings = 32,
    Files = 64,
    Delete = 128,
    All = 255,
}

/// <summary>
/// How AI agents may use the app, in both apps: the MCP server (Windows) and WebMCP (browser). Off by default (MC-D3).
/// <see cref="Port"/> is used by the MCP server only.
/// </summary>
public sealed record McpSettings(bool Enabled = false, int Port = McpSettings.DefaultPort, AgentToolGroups Groups = AgentToolGroups.All,
    bool ConfirmPaid = true, bool ConfirmDestructive = true)
{
    public const int DefaultPort = 47321;
    public const int MinPort = 1024, MaxPort = 65535;

    public string ToJson() => JsonSerializer.Serialize(this, McpSettingsJson.Default.McpSettings);

    /// <summary>Settings saved before groups and confirmations existed get their defaults. Unreadable text gives the defaults too.</summary>
    public static McpSettings FromJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try { return JsonSerializer.Deserialize(json, McpSettingsJson.Default.McpSettings) ?? new(); }
        catch (JsonException) { return new(); }
    }
}

[JsonSerializable(typeof(McpSettings))]
sealed partial class McpSettingsJson : JsonSerializerContext;

/// <summary>Where the host keeps <see cref="McpSettings"/>. The Windows app uses Preferences, the browser app localStorage.</summary>
public interface IMcpSettingsStore
{
    Task<McpSettings> LoadAsync();
    Task SaveAsync(McpSettings settings);
}

/// <summary>For hosts without agent access: nothing is kept.</summary>
public sealed class NoMcpSettingsStore : IMcpSettingsStore
{
    public Task<McpSettings> LoadAsync() => Task.FromResult(new McpSettings());
    public Task SaveAsync(McpSettings settings) => Task.CompletedTask;
}

public sealed class McpSettingsService(IMcpSettingsStore store)
{
    McpSettings? _current;
    readonly SemaphoreSlim _update = new(1, 1);

    public event Action? Changed;

    /// <summary>
    /// Applies <paramref name="change"/> to the latest stored settings, one update at a time, then saves (AS-D10).
    /// Reading first means a change saved meanwhile, for example in another tab, isn't overwritten.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The changed port is outside 1024–65535.</exception>
    public async Task<McpSettings> UpdateAsync(Func<McpSettings, McpSettings> change)
    {
        await _update.WaitAsync();
        try
        {
            var changed = change(Valid(await store.LoadAsync()));
            await SaveAsync(changed);
            return changed;
        }
        finally { _update.Release(); }
    }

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

    /// <summary>Another browser tab changed the settings.</summary>
    public async Task ReloadAsync()
    {
        _current = Valid(await store.LoadAsync());
        Changed?.Invoke();
    }

    static McpSettings Valid(McpSettings s) => s.Port is < McpSettings.MinPort or > McpSettings.MaxPort ? s with { Port = McpSettings.DefaultPort } : s;
}

public enum McpServerState { Off, Starting, Running, Failed, Unsupported }

/// <summary>How the host offers the tools to agents. Both hosts implement it; the Settings panel shows it.</summary>
public interface IMcpServerStatus
{
    McpServerState State { get; }

    /// <summary>The MCP server's address, for example "http://127.0.0.1:47321/mcp". Null in the browser app.</summary>
    string? Url { get; }

    /// <summary>For example "Port 47321 is in use."</summary>
    string? Error { get; }

    /// <summary>How many tools agents can use now.</summary>
    int ToolCount { get; }
    event Action? Changed;

    /// <summary>Reaches the tools the way an agent does. Returns what is wrong, or null when it works.</summary>
    Task<string?> CheckAsync();
}

public sealed class NoMcpServerStatus : IMcpServerStatus
{
    public McpServerState State => McpServerState.Off;
    public string? Url => null;
    public string? Error => null;
    public int ToolCount => 0;
    public event Action? Changed { add { } remove { } }
    public Task<string?> CheckAsync() => Task.FromResult<string?>("This app can't be used by AI agents.");
}
