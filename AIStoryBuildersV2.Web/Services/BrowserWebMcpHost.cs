using AIStoryBuildersV2.Shared.Knowledge.Persistence;
using AIStoryBuildersV2.Shared.Mcp;
using AIStoryBuildersV2.Shared.Services;
using AIStoryBuildersV2.Shared.Stories;
using Microsoft.Extensions.Configuration;
using Microsoft.JSInterop;

namespace AIStoryBuildersV2.Web.Services;

/// <summary>The AI agent settings in localStorage (Docs/Contracts.md, WM §6).</summary>
public sealed class LocalStorageMcpSettingsStore(IKeyValueStore store) : IMcpSettingsStore
{
    public const string Key = StoryStorageConstants.KeyPrefix + "agents";

    public async Task<McpSettings> LoadAsync() => McpSettings.FromJson(await store.GetAsync(Key));
    public Task SaveAsync(McpSettings settings) => store.SetAsync(Key, settings.ToJson());
}

/// <summary>
/// Offers the tools to AI agents in this browser through WebMCP (Docs/Architecture.md, WM §5). <c>js/webmcp-bridge.js</c>
/// registers them and passes each call to <see cref="InvokeToolAsync"/>; the rules all run in Shared.
/// </summary>
public sealed class BrowserWebMcpHost(IJSRuntime js, McpSettingsService settings, AgentToolBridge tools, LogService log, IConfiguration config) : IMcpServerStatus
{
    readonly SemaphoreSlim _gate = new(1, 1);
    DotNetObjectReference<BrowserWebMcpHost>? _self;
    IJSObjectReference? _bridge;
    AgentToolGroups _registered;

    public McpServerState State { get; private set; } = McpServerState.Off;
    public string? Url => null;
    public string? Error { get; private set; }
    public int ToolCount { get; private set; }
    public event Action? Changed;

    public async Task StartAsync()
    {
        settings.Changed += () => _ = ApplyAsync();
        await ApplyAsync();
    }

    async Task ApplyAsync()
    {
        await _gate.WaitAsync();
        try
        {
            var s = await settings.GetAsync();
            if (_bridge is null)
            {
                _bridge = await js.InvokeAsync<IJSObjectReference>("import", "./js/webmcp-bridge.js");
                // Origin trial tokens are public and belong to one site, so the site's own appsettings.json holds them.
                await _bridge.InvokeVoidAsync("useTrialTokens", (object)new[] { config["WebMcp:ChromeOriginTrialToken"], config["WebMcp:EdgeOriginTrialToken"] });
            }
            if (!await _bridge.InvokeAsync<bool>("isSupported")) { Set(McpServerState.Unsupported, 0, null); return; }
            if (!s.Enabled)
            {
                await _bridge.InvokeVoidAsync("unregisterAll");
                Set(McpServerState.Off, 0, null);
                return;
            }
            // Only the groups change what is registered; the other settings are read at each call.
            if (State == McpServerState.Running && _registered == s.Groups) return;
            var list = await tools.ListAsync();
            _self ??= DotNetObjectReference.Create(this);
            if (await _bridge.InvokeAsync<string?>("register", list, _self) is { } error)
            {
                Set(McpServerState.Failed, 0, error);
                log.WriteToLog("WebMCP: tools weren't registered: " + error);
                return;
            }
            _registered = s.Groups;
            Set(McpServerState.Running, list.Count, null);
            log.WriteToLog($"WebMCP: {list.Count} tools registered.");
        }
        catch (Exception ex)
        {
            Set(McpServerState.Failed, 0, ex.Message);
            log.WriteToLog($"WebMCP: {ex.GetType().Name}: {ex.Message}");
        }
        finally { _gate.Release(); }
    }

    void Set(McpServerState state, int count, string? error)
    {
        (State, ToolCount, Error) = (state, count, error);
        Changed?.Invoke();
    }

    [JSInvokable]
    public Task<string> InvokeToolAsync(string name, string inputJson) => tools.InvokeAsync(name, inputJson);

    public async Task<string?> CheckAsync() =>
        _bridge is null || State != McpServerState.Running ? "The tools aren't registered." : await _bridge.InvokeAsync<string?>("check", ToolCount);
}
