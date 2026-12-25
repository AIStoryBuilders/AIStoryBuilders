using System.Text.Json;
using AIStoryBuildersV2.Shared.Hosting;
using AIStoryBuildersV2.Shared.StoryChat;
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

    /// <summary>Tells the user an agent's paid call is running without asking (AS-D4). Doesn't wait for the user.</summary>
    Task NotifySpendAsync(AgentQuestion question);
}

/// <summary>
/// The user's limits on agents (WM §7): which tool groups they may use, and asking first before spending or deleting.
/// The catalog applies it to every call, so neither host can go around it.
/// </summary>
public sealed class AgentGate(McpSettingsService settings, UiScope ui, IHostCapabilities host, LogService log)
{
    public const string Declined = "The user declined.";
    public const string NoAnswer = "The user didn't answer in time. Ask them, then call again.";
    public const string NeedsWindow = "Open the AI StoryBuilders window first, so the user can answer.";
    public const string ConfirmWithUser = "The app won't ask the user. Show them this estimate and call again only if they agree.";
    readonly SemaphoreSlim _one = new(1, 1);

    /// <exception cref="McpToolException">The tool's group is off, or the user said no.</exception>
    public async Task CheckAsync(McpTool tool, AIFunctionArguments args)
    {
        var s = await settings.GetAsync();
        if (!s.Groups.HasFlag(tool.Group)) throw Off(tool.Group);
        if (tool.Destructive && s.ConfirmDestructive)
        {
            // Only what the tool takes: an agent could add an argument of its own to reassure the user (SEC-030).
            var known = tool.Function.JsonSchema.TryGetProperty("properties", out var p) ? p.EnumerateObject().Select(x => x.Name).ToHashSet(StringComparer.Ordinal) : [];
            await AskAsync(new(tool.Function.Name, false, [.. args.Where(a => a.Value is not null && known.Contains(a.Key)).Select(a => new KeyValuePair<string, string>(Words(a.Key), Text(a.Value)))]));
        }
    }

    /// <summary>
    /// The same limits for a change that Story Chat proposed and an agent applies (SEC-029): what counts is what the
    /// proposal does, not the tool that applies it.
    /// </summary>
    /// <exception cref="McpToolException">The change's group is off, or the user said no.</exception>
    public async Task CheckProposalAsync(PendingMutation proposal)
    {
        var s = await settings.GetAsync();
        var deletes = proposal.ToolName.Contains("delete", StringComparison.OrdinalIgnoreCase);
        var group = deletes ? AgentToolGroups.Delete
            : proposal.ToolName.StartsWith("kb_", StringComparison.OrdinalIgnoreCase) ? AgentToolGroups.Knowledge : AgentToolGroups.Edit;
        if (!s.Groups.HasFlag(group)) throw Off(group);
        if (deletes && s.ConfirmDestructive)
            await AskAsync(new(proposal.ToolName, false, [new("Title", Text(proposal.StoryTitle)), new("Change", Text(proposal.Preview.Summary))]));
    }

    static McpToolException Off(AgentToolGroups group) => new($"The user turned off \"{Label(group)}\" for AI agents in Settings.");

    /// <summary>True when the app asks the user before paid calls (<see cref="McpSettings.ConfirmPaid"/>).</summary>
    public async Task<bool> AsksBeforeSpendingAsync() => (await settings.GetAsync()).ConfirmPaid;

    /// <summary>
    /// Called between a paid tool's estimate and its run. When the user lets agents spend without asking, the call goes
    /// ahead at once and the user is told without being asked (AS-D4, AS-D9).
    /// </summary>
    /// <exception cref="McpToolException">The user said no.</exception>
    public async Task ConfirmPaidAsync(string tool, JsonElement args, JsonElement estimate)
    {
        AgentQuestion question = new(tool, true, [.. Facts(args), .. Facts(estimate)]);
        if (await AsksBeforeSpendingAsync()) await AskAsync(question);
        else _ = TellAsync(question);
    }

    /// <summary>
    /// Not awaited: a busy or closed window, or a failing log subscriber, never delays or stops the call. It doesn't take
    /// the one-question lock either, so an open delete question doesn't hold it up.
    /// </summary>
    async Task TellAsync(AgentQuestion question)
    {
        try
        {
            log.WriteToLog($"MCP|{question.Tool}|auto-approved");
            if (!ui.IsOpen) return;
            await ui.RunAsync(async sp => { await sp.GetRequiredService<IAgentPrompt>().NotifySpendAsync(question); return true; });
        }
        catch (McpToolException) { }   // the window closed meanwhile
        catch (Exception ex)
        {
            try { log.WriteToLog($"MCP|{question.Tool}|notice failed: {ex.GetType().Name}"); }
            catch (Exception) { }
        }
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
        // The file's hash ties an estimate to its content; it means nothing to the user.
        e.EnumerateObject().Where(p => p.Name != "sha256" && p.Value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined)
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
