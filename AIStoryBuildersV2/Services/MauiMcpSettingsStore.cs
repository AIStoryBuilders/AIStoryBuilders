using System.Text.Json;
using AIStoryBuildersV2.Shared.Mcp;

namespace AIStoryBuildersV2.Services;

/// <summary>The MCP server's switch and port, in Preferences (Batch-Media-And-MCP-Plan §6.4).</summary>
public sealed class MauiMcpSettingsStore : IMcpSettingsStore
{
    const string Key = "asb.mcp.settings";

    public Task<McpSettings> LoadAsync()
    {
        try
        {
            return Task.FromResult(Preferences.Default.Get<string?>(Key, null) is { Length: > 0 } json
                ? JsonSerializer.Deserialize<McpSettings>(json) ?? new() : new McpSettings());
        }
        catch (JsonException) { return Task.FromResult(new McpSettings()); }
    }

    public Task SaveAsync(McpSettings settings)
    {
        Preferences.Default.Set(Key, JsonSerializer.Serialize(settings));
        return Task.CompletedTask;
    }
}
