using System.ComponentModel;
using System.Text.Json;
using AIStoryBuildersV2.Shared.Graph;
using AIStoryBuildersV2.Shared.Knowledge;
using AIStoryBuildersV2.Shared.KnowledgeAssist;
using AIStoryBuildersV2.Shared.Models;
using AIStoryBuildersV2.Shared.Stories;

namespace AIStoryBuildersV2.Shared.Mcp;

public sealed partial class McpToolCatalog
{
    const string PageHelp = "Page path inside the knowledge base, for example \"Lore/Necklace.md\"";

    void GraphTools(List<McpTool> list)
    {
        Read(list, "graph_summary", "Counts and an overview of the story's graph: characters, locations, timelines, chapters and links.",
            ([Description(TitleHelp)] string title) => Graph("graph_summary", title, q => q.GetGraphSummary()));
        Read(list, "character_arc", "How a character changes across the story, chapter by chapter.",
            ([Description(TitleHelp)] string title, string character) => Graph("character_arc", title, q => q.GetCharacterArc(character)));
        Read(list, "character_relationships", "Who a character is linked to, and how.",
            ([Description(TitleHelp)] string title, string character) => Graph("character_relationships", title, q => q.GetCharacterRelationships(character)));
        Read(list, "timeline_context", "What is known up to a point in a timeline: events, characters and places.",
            ([Description(TitleHelp)] string title, string timeline, [Description("Only up to this chapter; leave out for all")] int? chapter = null) =>
            Graph("timeline_context", title, q => q.GetTimelineContext(timeline, chapter ?? int.MaxValue)));
    }

    Task<JsonElement> Graph(string tool, string title, Func<IGraphQueryService, object> query) => Run(tool, async () =>
    {
        var story = await FindAsync(title);
        await _svc.EnsureGraphExistsAsync(story.Title);
        using var _ = StoryGraphContext.Use(story.Title);
        return query(Get<IGraphQueryService>());
    });

    void KnowledgeTools(List<McpTool> list)
    {
        Read(list, "kb_search", "Searches the story's knowledge base: page titles, aliases, tags, paths and text.",
            ([Description(TitleHelp)] string title, string query, [Description("Most results, 1 to 20")] int top = 8) =>
            Kb("kb_search", title, (t, ct) => t.SearchPagesAsync(query, top, ct)));
        Read(list, "kb_read_page", "Reads a knowledge base page's Markdown.", ([Description(TitleHelp)] string title, [Description(PageHelp)] string path) =>
            Kb("kb_read_page", title, (t, ct) => t.ReadPageAsync(path, ct)));
        Read(list, "kb_list_folder", "Lists a knowledge base folder's pages and folders. \"\" is the root.", ([Description(TitleHelp)] string title, string path = "") =>
            Kb("kb_list_folder", title, (t, ct) => t.ListFolderAsync(path, ct)));

        Write(list, "kb_create_page", "Creates a knowledge base page.", ([Description(TitleHelp)] string title, [Description(PageHelp)] string path, string markdown) =>
            KbPage("kb_create_page", title, KbEditKind.Create, path, markdown));
        Write(list, "kb_update_page", "Replaces a knowledge base page's Markdown.", ([Description(TitleHelp)] string title, [Description(PageHelp)] string path, string markdown) =>
            KbPage("kb_update_page", title, KbEditKind.Update, path, markdown));
        Write(list, "kb_delete_page", "Deletes a knowledge base page.", ([Description(TitleHelp)] string title, [Description(PageHelp)] string path) =>
            KbPage("kb_delete_page", title, KbEditKind.Delete, path, null), destructive: true);

        Write(list, "kb_create_folder", "Creates a knowledge base folder.", ([Description(TitleHelp)] string title, string path) =>
            KbFolder("kb_create_folder", title, KbFolderEditKind.Create, path, null));
        Write(list, "kb_rename_folder", "Renames a knowledge base folder.", ([Description(TitleHelp)] string title, string path, string newName) =>
            KbFolder("kb_rename_folder", title, KbFolderEditKind.Rename, path, newName));
        Write(list, "kb_delete_folder", "Deletes a knowledge base folder and everything in it.", ([Description(TitleHelp)] string title, string path) =>
            KbFolder("kb_delete_folder", title, KbFolderEditKind.Delete, path, null), destructive: true);
    }

    async Task<KnowledgeBaseTools> KbOf(Story story) => new(await Get<IStoryKnowledgeBaseProvider>().OpenAsync(story.Title));

    Task<JsonElement> Kb(string tool, string title, Func<KnowledgeBaseTools, CancellationToken, Task<string>> read) => Run(tool, async () =>
    {
        var text = await read(await KbOf(await FindAsync(title)), CancellationToken.None);
        try { return JsonDocument.Parse(text).RootElement.Clone(); }
        catch (JsonException) { return new { text }; }
    });

    Task<JsonElement> KbPage(string tool, string title, KbEditKind kind, string path, string? markdown) =>
        Edit(tool, title, StoryChangeKind.KnowledgeBase, async story =>
        {
            var tools = await KbOf(story);
            var plan = await tools.PlanAsync(kind, path, markdown);
            if (!string.IsNullOrEmpty(plan.Preview.Error)) throw new McpToolException(plan.Preview.Error);
            return Done(await tools.ApplyAsync(kind, plan, markdown));
        });

    Task<JsonElement> KbFolder(string tool, string title, KbFolderEditKind kind, string path, string? argument) =>
        Edit(tool, title, StoryChangeKind.KnowledgeBase, async story =>
        {
            var tools = await KbOf(story);
            var plan = await tools.PlanFolderAsync(kind, path, argument);
            if (!string.IsNullOrEmpty(plan.Preview.Error)) throw new McpToolException(plan.Preview.Error);
            return Done(await tools.ApplyFolderAsync(kind, plan, argument));
        });

    static object Done(MutationResult r) => !string.IsNullOrEmpty(r.Error) ? throw new McpToolException(r.Error) : new { done = r.Summary, files = r.AffectedFiles };
}
