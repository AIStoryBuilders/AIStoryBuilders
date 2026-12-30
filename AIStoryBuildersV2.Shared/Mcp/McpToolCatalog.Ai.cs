using System.ComponentModel;
using AIStoryBuildersV2.Shared.AI;
using AIStoryBuildersV2.Shared.Models;
using AIStoryBuildersV2.Shared.Settings;
using AIStoryBuildersV2.Shared.StoryChat;
using AIStoryBuildersV2.Shared.Stories;
using Microsoft.Extensions.DependencyInjection;

namespace AIStoryBuildersV2.Shared.Mcp;

/// <summary>What an AI tool would send (Docs/Contracts.md, MC §6.6a). Tokens are estimates: about four characters each.</summary>
public sealed record AiEstimate(string Model, int InputTokens, int MaxOutputTokens, int Calls, string? Note = null);

public sealed partial class McpToolCatalog
{
    const string EstimateHelp = "Leave out on the first call. Then pass the estimateId the first call returned, with the same other arguments.";
    const int CallOverhead = 1200;   // system prompts and JSON instructions around the story text
    StoryChatService? _chat;

    /// <summary>MCP chat has its own sessions and proposals, so it never mixes with the app's Story Chat (§6.5).</summary>
    StoryChatService Chat => _chat ??= ActivatorUtilities.CreateInstance<StoryChatService>(_services);

    async Task<string> ModelAsync()
    {
        var settings = await Get<IAppSettingsService>().GetAsync();
        var client = await Get<IChatClientProvider>().GetClientAsync(settings.Model);
        return client.Ok ? settings.Model : throw new McpToolException(client.Reason ?? "Add an AI key in Settings.");
    }

    async Task<(object, IReadOnlyDictionary<string, long>)> AiPrice(int inputChars, int maxOutput, int calls, string? note = null)
    {
        var model = (await Get<IAppSettingsService>().GetAsync()).Model;
        var input = TokenEstimator.EstimateTokens(new string(' ', Math.Max(0, inputChars))) + CallOverhead * calls;
        return (new AiEstimate(model, input, maxOutput, calls, note), new Dictionary<string, long> { ["inputTokens"] = input, ["calls"] = calls });
    }

    void AiTools(List<McpTool> list)
    {
        Paid(list, "ai_write_section", "Writes a section with AI from a prompt and saves it, replacing the section's text. Returns the new text.",
            ([Description(TitleHelp)] string title, [Description(ChapterHelp)] int chapter, [Description(SectionHelp)] int section, [Description("What to write")] string prompt,
             [Description("About how many words")] int words = 200, [Description("Also search the story's knowledge base")] bool searchKnowledgeBase = false,
             [Description(EstimateHelp)] string? estimateId = null) => Run("ai_write_section", async () =>
            {
                var story = await FindAsync(title);
                var c = ChapterOf(story, chapter);
                var p = SectionOf(c, section);
                var args = new { title, chapter, section, prompt, words, searchKnowledgeBase };
                return await Priced("ai_write_section", args, estimateId,
                    () => AiPrice(StoryContext(story, c, p) + prompt.Length, Math.Clamp(words, 20, 4000) * 2, searchKnowledgeBase ? 2 : 1),
                    async () =>
                    {
                        var model = await ModelAsync();
                        var warnings = new List<string>();
                        string text;
                        using (await _locks.TakeAsync(story.Title))
                        {
                            // A section file holds only the location's name; the prompt needs its descriptions, as in the app's editor.
                            p.Location = LocationOf(story, p) ?? p.Location;
                            text = await Get<ParagraphAiHelper>().GenerateAsync(story, c, p, _svc.GetCharacters(story), new AIPrompt
                            {
                                AIPromptText = prompt, NumberOfWords = Math.Clamp(words, 20, 4000).ToString(), ModelId = model, SearchKnowledgeBase = searchKnowledgeBase,
                            }, warnings.Add);
                            p.ParagraphContent = text;
                            p.Location ??= new Location { LocationName = "" };
                            p.Timeline ??= new Timeline { TimelineName = "" };
                            await _svc.UpdateParagraph(c, p);
                        }
                        _svc.RaiseStoryChanged(story.Title, StoryChangeKind.Sections);
                        return new { chapter, section, text, warnings };
                    });
            }));

        Paid(list, "ai_detect_characters", "Asks AI which characters appear in a section. Changes nothing.",
            ([Description(TitleHelp)] string title, [Description(ChapterHelp)] int chapter, [Description(SectionHelp)] int section, [Description(EstimateHelp)] string? estimateId = null) =>
            Run("ai_detect_characters", async () =>
            {
                var p = SectionOf(ChapterOf(await FindAsync(title), chapter), section);
                return await Priced("ai_detect_characters", new { title, chapter, section }, estimateId, () => AiPrice((p.ParagraphContent ?? "").Length, 1000, 1), async () =>
                {
                    await ModelAsync();
                    return new { characters = (await Get<OrchestratorMethods>().DetectCharacters(p)).Select(x => x.CharacterName) };
                });
            }));

        Paid(list, "ai_story_beats", "Asks AI for the story beats of a section. Changes nothing.",
            ([Description(TitleHelp)] string title, [Description(ChapterHelp)] int chapter, [Description(SectionHelp)] int section, [Description(EstimateHelp)] string? estimateId = null) =>
            Run("ai_story_beats", async () =>
            {
                var p = SectionOf(ChapterOf(await FindAsync(title), chapter), section);
                return await Priced("ai_story_beats", new { title, chapter, section }, estimateId, () => AiPrice((p.ParagraphContent ?? "").Length, 1000, 1), async () =>
                {
                    await ModelAsync();
                    return new { beats = await Get<OrchestratorMethods>().GetStoryBeats(p.ParagraphContent ?? "") };
                });
            }));

        Paid(list, "ai_create_story", "Creates a story with AI from a synopsis, as New Story in the app does: characters, places, timelines and chapters with a first section each.",
            ([Description("New title")] string title, string synopsis, [Description("How many chapters, 1 to 50")] int chapters = 10, string? style = null, string? theme = null,
             [Description(EstimateHelp)] string? estimateId = null) => Run("ai_create_story", async () =>
            {
                var name = Clean(title);
                if (StoryTitle.Validate(name) is { } bad) throw new McpToolException(bad);
                if (await _svc.StoryExistsAsync(name)) throw new McpToolException($"A story called \"{name}\" already exists.");
                var count = Math.Clamp(chapters, 1, 50);
                return await Priced("ai_create_story", new { title = name, synopsis, chapters = count, style, theme }, estimateId,
                    () => AiPrice(synopsis.Length * 2, 4000 + 500 * count, 2),
                    async () =>
                    {
                        var model = await ModelAsync();
                        var story = new Story { Title = name, Synopsis = synopsis, Style = Clean(style), Theme = Clean(theme), ChapterCount = count.ToString(), ModelId = model };
                        using (await _locks.TakeAsync(name))
                        {
                            await _svc.AddStory(story, model);
                            await _svc.EnsureGraphExistsAsync(name);
                        }
                        _svc.RaiseStoryChanged(name, StoryChangeKind.Created);
                        return new { title = name, chapters = _svc.CountChapters(story) };
                    });
            }));
    }

    /// <summary>The section's location with its descriptions, or null when the story has no such location.</summary>
    Location? LocationOf(Story story, Paragraph section) =>
        _svc.GetLocations(story).FirstOrDefault(l => l.LocationName == section.Location?.LocationName);

    /// <summary>The story text a section prompt is built from: synopsis, the chapter so far, the location and the characters' facts.</summary>
    int StoryContext(Story story, Chapter chapter, Paragraph section) =>
        (story.Synopsis ?? "").Length + (chapter.Synopsis ?? "").Length
        + _svc.GetParagraphs(chapter).Where(p => p.Sequence < section.Sequence).Sum(p => (p.ParagraphContent ?? "").Length)
        + (LocationOf(story, section)?.LocationDescription ?? []).Sum(d => (d.Description ?? "").Length)
        + _svc.GetCharacters(story).Sum(c => (c.CharacterBackground ?? []).Sum(b => (b.Description ?? "").Length));

    void ChatTools(List<McpTool> list)
    {
        Paid(list, "chat_send", "Sends a message to Story Chat about a story. Changes it suggests wait as proposals: apply one with chat_apply. These chats are separate from the app's Story Chat.",
            ([Description(TitleHelp)] string title, string message, [Description("Let the chat read and edit the knowledge base")] bool searchKnowledgeBase = false,
             [Description(EstimateHelp)] string? estimateId = null) => Run("chat_send", async () =>
            {
                var story = await FindAsync(title);
                return await Priced("chat_send", new { title, message, searchKnowledgeBase }, estimateId,
                    () => AiPrice(message.Length + 8000, 2000, 1, "Tool calls inside the turn are not counted, and the chat history grows each turn."),
                    async () =>
                    {
                        var model = await ModelAsync();
                        var reply = new System.Text.StringBuilder();
                        await foreach (var part in Chat.SendMessageAsync(new StoryChatRequest(story.Title, message, model, searchKnowledgeBase))) reply.Append(part);
                        return new { reply = reply.ToString(), proposals = Proposals(story.Title) };
                    });
            }));

        Read(list, "chat_proposals", "Lists the changes MCP Story Chat proposed for a story that wait to be applied.", ([Description(TitleHelp)] string title) =>
            Run("chat_proposals", async () => Proposals((await FindAsync(title)).Title)));

        Write(list, "chat_apply", "Applies one change that MCP Story Chat proposed.", ([Description(TitleHelp)] string title, [Description("The id from chat_send or chat_proposals")] string proposalId) =>
            Run("chat_apply", async () =>
            {
                const string none = "There is no such proposal. Call chat_proposals.";
                var story = await FindAsync(title);
                var proposal = Chat.PendingChanges(story.Title).FirstOrDefault(p => p.Id == proposalId) ?? throw new McpToolException(none);
                // Before the lock: an unanswered question mustn't keep the story busy.
                await Get<AgentGate>().CheckProposalAsync(proposal);
                MutationResult result;
                using (await _locks.TakeAsync(story.Title))
                    result = await Chat.ApplyPendingAsync(story.Title, proposalId) ?? throw new McpToolException(none);
                _svc.RaiseStoryChanged(story.Title, StoryChangeKind.Story);
                return Done(result);
            }));

        Write(list, "chat_discard", "Drops a proposed change without applying it.", ([Description(TitleHelp)] string title, string proposalId) => Run("chat_discard", async () =>
            Chat.DiscardPending((await FindAsync(title)).Title, proposalId) ? new { discarded = proposalId } : throw new McpToolException("There is no such proposal. Call chat_proposals.")));

        Write(list, "chat_clear", "Starts the story's MCP chat again and drops its proposals.", ([Description(TitleHelp)] string title) => Run("chat_clear", async () =>
        {
            Chat.ClearSession((await FindAsync(title)).Title);
            return new { cleared = true };
        }));
    }

    object Proposals(string title) => Chat.PendingChanges(title).Select(p => new { proposalId = p.Id, tool = p.ToolName, summary = p.Preview.Summary, entity = p.Preview.Entity });
}
