using System.Text.Json;
using Microsoft.Extensions.AI;

namespace AIStoryBuildersV2.Shared.Mcp;

/// <summary>One tool as a script can register it.</summary>
public sealed record AgentToolInfo(string Name, string Title, string Description, JsonElement InputSchema, bool ReadOnly, bool Consequential);

/// <summary>The catalog for hosts without an MCP library (WM §5.1): the browser app lists the tools and calls them by name with JSON.</summary>
public sealed class AgentToolBridge(McpToolCatalog catalog, McpSettingsService settings)
{
    /// <summary>The tools in the groups the user allows.</summary>
    public async Task<IReadOnlyList<AgentToolInfo>> ListAsync()
    {
        var groups = (await settings.GetAsync()).Groups;
        return [.. catalog.ToolsIn(groups).Select(t => new AgentToolInfo(t.Function.Name, AgentGate.Words(t.Function.Name), t.Function.Description,
            t.Function.JsonSchema, t.ReadOnly, t.Paid || t.Destructive))];
    }

    /// <summary>Runs a tool and returns its JSON: the same text the MCP server sends. Failures are <c>{ "error": "…" }</c>.</summary>
    public async Task<string> InvokeAsync(string name, string? inputJson)
    {
        if (!(await settings.GetAsync()).Enabled) return Error("The user turned off AI agent access in Settings.");
        if (catalog.Tools.FirstOrDefault(t => t.Function.Name == name) is not { } tool) return Error($"There is no tool called \"{name}\".");
        try
        {
            using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(inputJson) ? "{}" : inputJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return Error("The input must be a JSON object.");
            var args = new AIFunctionArguments(doc.RootElement.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value.Clone()));
            return await tool.Function.InvokeAsync(args) is JsonElement e ? e.GetRawText() : Error("The tool returned nothing.");
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException) { return Error("The input doesn't match the tool: " + ex.Message); }
    }

    static string Error(string message) => McpToolCatalog.Failure(message).GetRawText();
}
