using System.Text.Json;
using AIStoryBuildersV2.Shared.Hosting;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace AIStoryBuildersV2.Shared.Mcp;

/// <summary>A question for the user about something an agent wants to do.</summary>
/// <param name="Facts">What the tool was given or what it will cost, as label and value.</param>
public sealed record AgentQuestion(string Tool, bool CostsMoney, IReadOnlyList<KeyValuePair<string, string>> Facts);

public enum AgentAnswer { No, Yes, TimedOut }

public sealed record AgentFile(string Name, byte[] Bytes);

/// <summary>Asks the user in the app's window. Scoped, like the dialogs it opens.</summary>
public interface IAgentPrompt
{
    Task<AgentAnswer> ConfirmAsync(AgentQuestion question);

    /// <summary>The browser has no file paths, so the user picks the file. Null when they didn't.</summary>
    Task<AgentFile?> PickFileAsync(string tool, IReadOnlyList<string> extensions, long maxBytes);
}

/// <summary>
/// The user's limits on agents (WM §7): which tool groups they may use, and asking first before spending or deleting.
/// The catalog applies it to every call, so neither host can go around it.
/// </summary>
public sealed class AgentGate(McpSettingsService settings, UiScope ui, IHostCapabilities host)
{
    public const string Declined = "The user declined.";
    public const string NoAnswer = "The user didn't answer in time. Ask them, then call again.";
    public const string NeedsWindow = "Open the AI StoryBuilders window first, so the user can answer.";
    readonly SemaphoreSlim _one = new(1, 1);

    /// <exception cref="McpToolException">The tool's group is off, or the user said no.</exception>
    public async Task CheckAsync(McpTool tool, AIFunctionArguments args)
    {
        var s = await settings.GetAsync();
        if (!s.Groups.HasFlag(tool.Group)) throw new McpToolException($"The user turned off \"{Label(tool.Group)}\" for AI agents in Settings.");
        if (tool.Destructive && s.ConfirmDestructive)
            await AskAsync(new(tool.Function.Name, false, [.. args.Where(a => a.Value is not null).Select(a => new KeyValuePair<string, string>(Words(a.Key), Text(a.Value)))]));
    }

    /// <summary>Called between a paid tool's estimate and its run.</summary>
    /// <exception cref="McpToolException">The user said no.</exception>
    public async Task ConfirmPaidAsync(string tool, JsonElement args, JsonElement estimate)
    {
        if ((await settings.GetAsync()).ConfirmPaid) await AskAsync(new(tool, true, [.. Facts(args), .. Facts(estimate)]));
    }

    public async Task<AgentFile> PickFileAsync(string tool, IReadOnlyList<string> extensions, long maxBytes) =>
        await InWindow(p => p.PickFileAsync(tool, extensions, maxBytes)) ?? throw new McpToolException("The user didn't choose a file.");

    async Task AskAsync(AgentQuestion question)
    {
        switch (await InWindow(p => p.ConfirmAsync(question)))
        {
            case AgentAnswer.No: throw new McpToolException(Declined);
            case AgentAnswer.TimedOut: throw new McpToolException(NoAnswer);
        }
    }

    /// <summary>One question at a time, so two dialogs never cover each other.</summary>
    async Task<T> InWindow<T>(Func<IAgentPrompt, Task<T>> ask)
    {
        if (!ui.IsOpen) throw new McpToolException(NeedsWindow);
        await _one.WaitAsync();
        try
        {
            host.RequestAttention();
            return await ui.RunAsync(sp => ask(sp.GetRequiredService<IAgentPrompt>()));
        }
        finally { _one.Release(); }
    }

    public static string Label(AgentToolGroups group) => group switch
    {
        AgentToolGroups.Read => "Read stories",
        AgentToolGroups.Edit => "Edit stories",
        AgentToolGroups.AiWriting => "AI writing",
        AgentToolGroups.Media => "Media",
        AgentToolGroups.Knowledge => "Knowledge base",
        AgentToolGroups.Settings => "Settings",
        AgentToolGroups.Files => "Import and export",
        AgentToolGroups.Delete => "Delete",
        _ => group.ToString(),
    };

    static IEnumerable<KeyValuePair<string, string>> Facts(JsonElement e) => e.ValueKind != JsonValueKind.Object ? [] :
        e.EnumerateObject().Where(p => p.Value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)
                                       && !(p.Value.ValueKind == JsonValueKind.Number && p.Value.GetDouble() == 0))
            .Select(p => new KeyValuePair<string, string>(Words(p.Name), Text(p.Value)));

    static string Text(object? value)
    {
        var text = value is JsonElement { ValueKind: JsonValueKind.String } s ? s.GetString() ?? "" : value?.ToString() ?? "";
        text = text switch { "True" or "true" => "Yes", "False" or "false" => "No", _ => text };
        return text.Length > 200 ? text[..200] + "…" : text;
    }

    /// <summary>"speechCharacters" becomes "Speech characters".</summary>
    public static string Words(string name)
    {
        var words = string.Concat(name.Select((c, i) => char.IsUpper(c) ? (i > 0 ? " " : "") + char.ToLowerInvariant(c) : c == '_' ? " " : c.ToString()));
        if (words.StartsWith("ai ", StringComparison.Ordinal) || words.StartsWith("kb ", StringComparison.Ordinal)) return words[..2].ToUpperInvariant() + words[2..];
        return words.Length == 0 ? words : char.ToUpperInvariant(words[0]) + words[1..];
    }
}
