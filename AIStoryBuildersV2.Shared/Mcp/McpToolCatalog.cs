using System.Diagnostics;
using System.Text.Json;
using AIStoryBuildersV2.Shared.Hosting;
using AIStoryBuildersV2.Shared.Models;
using AIStoryBuildersV2.Shared.Stories;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace AIStoryBuildersV2.Shared.Mcp;

/// <summary>One MCP tool: the function plus the hints a client shows (MCP tool annotations).</summary>
public sealed record McpTool(AIFunction Function, bool ReadOnly, bool Destructive, bool Paid);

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

    /// <summary>Where exported files go: a fixed folder beside the stories root (§6.7).</summary>
    public string ExportsFolder => Path.Combine(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(_host.RootPath)) ?? _host.RootPath, "AIStoryBuildersExports");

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

    static void Add(List<McpTool> list, string name, string description, Delegate method, bool readOnly = false, bool destructive = false, bool paid = false)
    {
        var text = paid ? description + " Costs money: the first call returns an estimate and an estimateId; call again with the same arguments plus estimateId to run it." : description;
        list.Add(new(AIFunctionFactory.Create(method, name, text, Json), readOnly, destructive, paid));
    }

    /// <summary>Runs a tool body: logs the call without its arguments (§9), and turns failures into an error result.</summary>
    async Task<JsonElement> Run(string tool, Func<Task<object?>> body)
    {
        var watch = Stopwatch.StartNew();
        string outcome = "ok";
        try
        {
            return JsonSerializer.SerializeToElement(await body() ?? new { ok = true }, Json);
        }
        catch (Exception ex)
        {
            outcome = "error";
            var message = ex switch
            {
                McpToolException or ArgumentException or InvalidOperationException or FileNotFoundException or InvalidDataException => ex.Message,
                OperationCanceledException => "Cancelled.",
                _ => $"It didn't work ({ex.GetType().Name}). See the app's log.",
            };
            if (ex is not McpToolException) _log.WriteToLog($"MCP|{tool}|{ex.GetType().Name}: {ex.Message}");
            return JsonSerializer.SerializeToElement(new Dictionary<string, string> { [ErrorProperty] = message }, Json);
        }
        finally
        {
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
            return new { estimateId = id, expiresInSeconds = (int)EstimateLedger.Lifetime.TotalSeconds, estimate = shown };
        }
        if (!_ledger.TryRedeem(tool, element, estimateId, out var before)) throw new McpToolException(EstimateLedger.RedeemError(tool));
        var (_, now) = await estimate();
        if (EstimateLedger.Rose(before, now)) throw new McpToolException(EstimateLedger.CostsChanged);
        return await run();
    }

    // Finding things

    async Task<Story> FindAsync(string title)
    {
        if (string.IsNullOrWhiteSpace(title)) throw new McpToolException("Give the story's title.");
        var found = (await _svc.GetStorysAsync()).FirstOrDefault(s => StoryTitle.SameTitle(s.Title, title.Trim()))
                    ?? throw new McpToolException($"There is no story called \"{title}\". Call list_stories for the titles.");
        return found;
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
