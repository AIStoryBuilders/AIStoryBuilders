using AIStoryBuildersV2.Shared.Mcp;

namespace AIStoryBuildersV2.Services;

/// <summary>The AI agent settings, in Preferences (Docs/Contracts.md, MC §6.4).</summary>
public sealed class MauiMcpSettingsStore : IMcpSettingsStore
{
    const string Key = "asb.mcp.settings";

    public Task<McpSettings> LoadAsync() => Task.FromResult(McpSettings.FromJson(Preferences.Default.Get<string?>(Key, null)));

    public Task SaveAsync(McpSettings settings)
    {
        Preferences.Default.Set(Key, settings.ToJson());
        return Task.CompletedTask;
    }
}
