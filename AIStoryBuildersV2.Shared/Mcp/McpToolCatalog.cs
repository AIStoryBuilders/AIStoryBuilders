using System.Diagnostics;
using System.Text.Json;
using AIStoryBuildersV2.Shared.Hosting;
using AIStoryBuildersV2.Shared.Knowledge;
using AIStoryBuildersV2.Shared.Knowledge.Persistence;
using AIStoryBuildersV2.Shared.Models;
using AIStoryBuildersV2.Shared.Stories;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace AIStoryBuildersV2.Shared.Mcp;

/// <summary>One MCP tool: the function plus the hints a client shows (MCP tool annotations).</summary>
public sealed record McpTool(AIFunction Function, bool ReadOnly, bool Destructive, bool Paid, AgentToolGroups Group);

/// <summary>
/// Every MCP tool (Docs/Contracts.md, MC §6.5). Tools live here, in Shared, as <see cref="AIFunction"/>s; only the
/// Windows host knows MCP (MC-D5). A tool returns JSON. A failure returns <c>{ "error": "…" }</c>, which the host marks as
/// an error result. No tool reads or returns an API key (MC-D7).
/// </summary>
public sealed partial class McpToolCatalog
{
    public const string ErrorProperty = "error";
    readonly IServiceProvider _services;
    readonly AIStoryBuildersService _svc;
    readonly TitleLocks _locks;
    readonly EstimateLedger _ledger;
    readonly UiScope _ui;
    readonly LogService _log;
    readonly IHostCapabilities _host;
    readonly Lazy<IReadOnlyList<McpTool>> _tools;

    public McpToolCatalog(IServiceProvider services, AIStoryBuildersService svc, TitleLocks locks, EstimateLedger ledger, UiScope ui, LogService log, IHostCapabilities host)
    {
        (_services, _svc, _locks, _ledger, _ui, _log, _host) = (services, svc, locks, ledger, ui, log, host);
        _tools = new(Build);
    }

    public IReadOnlyList<McpTool> Tools => _tools.Value;

    /// <summary>The tools a host should offer. The others refuse to run anyway (<see cref="AgentGate"/>).</summary>
    public IEnumerable<McpTool> ToolsIn(AgentToolGroups groups) => Tools.Where(t => groups.HasFlag(t.Group));

    /// <summary>Where exported files go: a fixed folder beside the stories root (§6.7).</summary>
    public string ExportsFolder => Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(_host.RootPath)) ?? _host.RootPath, "AIStoryBuildersExports");

    /// <summary>Where the user puts files for agents to import (SEC-012).</summary>
    public string ImportsFolder => Path.Combine(Path.GetDirectoryName(ExportsFolder)!, "AIStoryBuildersImports");

    IReadOnlyList<McpTool> Build()
    {
        var list = new List<McpTool>();
        AppTools(list);
        StoryTools(list);
        EntityTools(list);
        GraphTools(list);
        KnowledgeTools(list);
        AiTools(list);
        ChatTools(list);
        FileTools(list);
        MediaTools(list);
        MoreStoryTools(list);
        MoreGraphTools(list);
        MoreKnowledgeTools(list);
        SettingsTools(list);
        MoreMediaTools(list);
        return list;
    }

    static readonly JsonSerializerOptions Json = new(AIJsonUtilities.DefaultOptions) { WriteIndented = false };

    T Get<T>() where T : notnull => _services.GetRequiredService<T>();

    void Read(List<McpTool> list, string name, string description, Delegate method) => Add(list, name, description, method, readOnly: true);
    void Write(List<McpTool> list, string name, string description, Delegate method, bool destructive = false) => Add(list, name, description, method, destructive: destructive);
    void Paid(List<McpTool> list, string name, string description, Delegate method) => Add(list, name, description, method, paid: true);

    const string DeleteConfirm = "Confirm with the user before calling.";
    // The app's own spend prompt can be turned off in Settings, so the agent must ask in its chat instead (AS-D5).
    const string PaidConfirm = " Show the estimate to the user and call again only if they agree.";

    void Add(List<McpTool> list, string name, string description, Delegate method, bool readOnly = false, bool destructive = false, bool paid = false)
    {
        var text = paid ? description + " Costs money: the first call returns an estimate and an estimateId; call again with the same arguments plus estimateId to run it." + PaidConfirm : description;
        // The app's own delete prompt can be turned off in Settings, so the agent must ask in its chat instead.
        if (destructive && !text.Contains(DeleteConfirm, StringComparison.Ordinal)) text += " " + DeleteConfirm;
        var tool = new McpTool(AIFunctionFactory.Create(method, name, text, Json), readOnly, destructive, paid, GroupOf(name, readOnly, destructive));
        list.Add(tool with { Function = new GatedFunction(this, tool) });
    }

    static AgentToolGroups GroupOf(string name, bool readOnly, bool destructive) => name switch
    {
        _ when destructive => AgentToolGroups.Delete,
        "export_project" or "export_word" or "import_project" or "import_manuscript" or "media_export_package" or "media_import_package" => AgentToolGroups.Files,
        "app_log" or "media_settings" or "media_settings_set" => AgentToolGroups.Settings,
        "reload_story" => AgentToolGroups.AiWriting,
        _ when name.StartsWith("settings_", StringComparison.Ordinal) => AgentToolGroups.Settings,
        _ when name.StartsWith("media_", StringComparison.Ordinal) => AgentToolGroups.Media,
        _ when name.StartsWith("kb_", StringComparison.Ordinal) => AgentToolGroups.Knowledge,
        _ when name.StartsWith("ai_", StringComparison.Ordinal) || name.StartsWith("chat_", StringComparison.Ordinal) => AgentToolGroups.AiWriting,
        _ => readOnly ? AgentToolGroups.Read : AgentToolGroups.Edit,
    };

    /// <summary>Applies the user's limits (<see cref="AgentGate"/>) before every call, whichever host makes it.</summary>
    sealed class GatedFunction(McpToolCatalog catalog, McpTool tool) : DelegatingAIFunction(tool.Function)
    {
        protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken ct)
        {
            try { await catalog.Get<AgentGate>().CheckAsync(tool, arguments); }
            catch (McpToolException ex)
            {
                catalog._log.WriteToLog($"MCP|{tool.Function.Name}|refused");
                return Failure(ex.Message);
            }
            return await base.InvokeCoreAsync(arguments, ct);
        }
    }

    internal static JsonElement Failure(string message) => JsonSerializer.SerializeToElement(new Dictionary<string, string> { [ErrorProperty] = message }, Json);

    /// <summary>Runs a tool body: logs the call without its arguments (§9), and turns failures into an error result.</summary>
    async Task<JsonElement> Run(string tool, Func<Task<object?>> body)
    {
        var watch = Stopwatch.StartNew();
        string outcome = "ok";
        var kbs = _openKbs.Value = [];
        try
        {
            var result = JsonSerializer.SerializeToElement(await body() ?? new { ok = true }, Json);
            // The browser saves a moment after each change; save now, so the agent hears about full storage.
            if (_host.IsBrowser) await Get<IStoryPersistence>().FlushAsync();
            return result;
        }
        catch (Exception ex)
        {
            outcome = "error";
            var message = ex switch
            {
                McpToolException or ArgumentException or InvalidOperationException or FileNotFoundException or InvalidDataException => ex.Message,
                OperationCanceledException => "Cancelled.",
                StorageQuotaExceededException => "Browser storage is full. The change is kept in the open tab but isn't saved. Ask the user to free some space.",
                Stories.Storage.StoryDataMissingException => ex.Message + ".",
                _ => $"It didn't work ({ex.GetType().Name}). See the app's log.",
            };
            if (ex is not McpToolException) _log.WriteToLog($"MCP|{tool}|{ex.GetType().Name}: {ex.Message}");
            return Failure(message);
        }
        finally
        {
            foreach (var title in kbs) await Get<IStoryKnowledgeBaseProvider>().CloseAsync(title);
            _log.WriteToLog($"MCP|{tool}|{outcome}|{watch.ElapsedMilliseconds}ms");
        }
    }

    /// <summary>A story edit: one at a time per story (MC-D9), and the open view hears about it (MC-D8).</summary>
    Task<JsonElement> Edit(string tool, string title, StoryChangeKind kind, Func<Story, Task<object?>> body) => Run(tool, async () =>
    {
        var story = await FindAsync(title);
        object? result;
        using (await _locks.TakeAsync(story.Title))
            result = await body(story);
        _svc.RaiseStoryChanged(story.Title, kind);
        return result;
    });

    /// <summary>A paid tool's two calls (§6.6, Flow 7.4).</summary>
    async Task<object?> Priced(string tool, object args, string? estimateId, Func<Task<(object Estimate, IReadOnlyDictionary<string, long> Counts)>> estimate, Func<Task<object?>> run)
    {
        var element = JsonSerializer.SerializeToElement(args, Json);
        if (string.IsNullOrEmpty(estimateId))
        {
            var (shown, counts) = await estimate();
            var id = _ledger.Issue(tool, element, counts);
            // Null is left out of the JSON, so the field only appears when the app won't ask (AS-D5).
            var confirm = await Get<AgentGate>().AsksBeforeSpendingAsync() ? null : AgentGate.ConfirmWithUser;
            return new { estimateId = id, expiresInSeconds = (int)EstimateLedger.Lifetime.TotalSeconds, estimate = shown, confirmWithUser = confirm };
        }
        if (!_ledger.TryRedeem(tool, element, estimateId, out var before)) throw new McpToolException(EstimateLedger.RedeemError(tool));
        var (price, now) = await estimate();
        if (EstimateLedger.Rose(before, now)) throw new McpToolException(EstimateLedger.CostsChanged);
        await Get<AgentGate>().ConfirmPaidAsync(tool, element, JsonSerializer.SerializeToElement(price, Json));
        return await run();
    }

    // Finding things

    async Task<Story> FindAsync(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) throw new McpToolException("Give the story's title.");
        var found = (await _svc.GetStorysAsync()).FirstOrDefault(s => StoryTitle.SameTitle(s.Title, title.Trim()))
                    ?? throw new McpToolException($"There is no story called \"{title}\". Call list_stories for the titles.");
        await UnpackAsync(found.Title);
        return found;
    }

    /// <summary>The browser keeps stories zipped; this unpacks one beside the story that is open in the page.</summary>
    async Task UnpackAsync(string title)
    {
        if (_host.IsBrowser && await Get<IStoryPersistence>().OpenForAgentAsync(title)) _svc.MarkGraphDirty(title);
    }

    /// <summary>The knowledge bases this tool call opened. <see cref="Run"/> closes them.</summary>
    readonly AsyncLocal<List<string>?> _openKbs = new();

    async Task<IStoryKnowledgeBase> OpenKbAsync(string title)
    {
        _openKbs.Value?.Add(title);
        return await Get<IStoryKnowledgeBaseProvider>().OpenAsync(title);
    }

    Chapter ChapterOf(Story story, int chapter)
    {
        var found = _svc.GetChapters(story).FirstOrDefault(c => c.Sequence == chapter)
                    ?? throw new McpToolException($"\"{story.Title}\" has no chapter {chapter}. Call list_chapters.");
        found.Story = story;
        return found;
    }

    Paragraph SectionOf(Chapter chapter, int section)
    {
        var found = _svc.GetParagraphs(chapter).FirstOrDefault(p => p.Sequence == section)
                    ?? throw new McpToolException($"Chapter {chapter.Sequence} has no section {section}. Call list_sections.");
        found.Chapter = chapter;
        return found;
    }

    static string Clean(string? s) => (s ?? "").Trim();
}
