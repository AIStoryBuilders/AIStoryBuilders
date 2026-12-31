#nullable disable
using AIStoryBuildersV2.Shared.Models;
using AIStoryBuildersV2.Shared.Models.JSON;
using AIStoryBuildersV2.Shared.Graph;
using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AIStoryBuildersV2.Shared.Stories;

public partial class AIStoryBuildersService
{
    #region public async Task<JSONMasterStory> CreateMasterStory(Chapter objChapter, Paragraph objParagraph, List<Models.Character> colCharacter, List<Paragraph> colParagraphs, AIPrompt AIPromptResult)
    public async Task<JSONMasterStory> CreateMasterStory(Chapter objChapter, Paragraph objParagraph, List<Models.Character> colCharacter, List<Paragraph> colParagraphs, AIPrompt AIPromptResult)
    {
        JSONMasterStory objMasterStory = new JSONMasterStory();

        objMasterStory.StoryTitle = objChapter.Story.Title ?? "";
        objMasterStory.StorySynopsis = objChapter.Story.Synopsis ?? "";
        objMasterStory.StoryStyle = objChapter.Story.Style ?? "";
        objMasterStory.SystemMessage = objChapter.Story.Theme ?? "";
        // LF7: the style card, or null when the story has no usable fingerprint.
        objMasterStory.WritingStyleFingerprint = await GetFingerprintPromptAsync(objChapter.Story.Title ?? "");

        objMasterStory.CurrentLocation = ConvertToJSONLocation(objParagraph.Location, objParagraph);
        objMasterStory.CharacterList = ConvertToJSONCharacter(colCharacter, objParagraph);
        objMasterStory.CurrentParagraph = ConvertToJSONParagraph(objParagraph);
        objMasterStory.CurrentChapter = ConvertToJSONChapter(objChapter);

        // C1 — LINQ projections with recency scoring (§4.3.5)
        int totalPrev = colParagraphs.Count;
        objMasterStory.PreviousParagraphs = colParagraphs.Select((p, idx) =>
        {
            var json = ConvertToJSONParagraph(p);
            json.relevance_score = totalPrev > 0 ? (float)(idx + 1) / totalPrev : 0f;
            return json;
        }).ToList();

        // RelatedParagraphs with their real labels, so the model can tell another timeline apart (VR-D1, VR-D9)
        var related = await PickRelatedParagraphsAsync(objChapter, objParagraph, AIPromptResult);
        objMasterStory.RelatedParagraphs = related.Select(r =>
        {
            var json = ConvertToJSONParagraph(r.Paragraph);
            json.chapter = r.ChapterSequence;
            json.relevance_score = r.Score;
            return json;
        }).ToList();

        // --- Timeline-aware graph retrieval ---
        // Ensure the knowledge graph reflects the latest story state before
        // extracting a timeline-scoped summary, then bound the query to the
        // paragraph the author is currently writing so nothing from later in
        // the story leaks into the prompt.
        objMasterStory.TimelineSummary = await BuildTimelineSummaryAsync(objChapter, objParagraph);

        // §4.3.3 — World Facts
        objMasterStory.WorldFacts = (objChapter.Story.WorldFacts ?? "")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .ToList();

        return objMasterStory;
    }
    #endregion

    #region private async Task<string> BuildTimelineSummaryAsync(Chapter objChapter, Paragraph objParagraph)
    /// <summary>
    /// A timeline-scoped summary from the story graph, bounded to the paragraph being written so nothing later leaks in.
    /// The graph comes from <see cref="StoryGraphCache"/> and is rebuilt when a mutation marked it dirty (D17, D26).
    /// </summary>
    private async Task<string> BuildTimelineSummaryAsync(Chapter objChapter, Paragraph objParagraph)
    {
        try
        {
            var currentTimeline = objParagraph.Timeline?.TimelineName ?? "";
            var storyTitle = objChapter.Story?.Title ?? "";
            if (string.IsNullOrWhiteSpace(currentTimeline) || string.IsNullOrWhiteSpace(storyTitle))
                return "";

            await EnsureGraphExistsAsync(storyTitle);
            using var _ = StoryGraphContext.Use(storyTitle);
            var context = new GraphQueryService(_graphCache).GetTimelineContext(currentTimeline, objChapter.Sequence, objParagraph.Sequence);
            return new TimelineSummaryGenerator().GenerateSummary(context);
        }
        catch (Exception ex)
        {
            LogService.WriteToLog($"BuildTimelineSummaryAsync failed: {ex.Message}");
            return "";
        }
    }
    #endregion

    #region public async Task<IReadOnlyList<RelatedPick>> PickRelatedParagraphsAsync(...)
    /// <summary>
    /// Up to 10 sections from earlier chapters that fit the section being written (VR-D1). A failure is logged and
    /// gives no passages, so Generate goes on.
    /// </summary>
    public async Task<IReadOnlyList<RelatedPick>> PickRelatedParagraphsAsync(Chapter chapter, Paragraph paragraph, AIPrompt prompt)
    {
        try
        {
            // Copied here, because the editor can change the section while the files are read.
            var story = chapter.Story;
            var query = new RelatedQuery(
                chapter.Sequence,
                paragraph.Timeline?.TimelineName ?? "",
                (paragraph.Characters ?? []).Select(c => c?.CharacterName ?? "").ToList(),
                paragraph.Location?.LocationName ?? "",
                paragraph.ParagraphContent ?? "",
                prompt?.AIPromptText ?? "",
                [], []);

            // The editor calls this from the UI thread, and a file held by OneDrive can be slow.
            return await Task.Run(() =>
            {
                var candidates = GetChapters(story)
                    .Where(c => c.Sequence < query.ChapterSequence)
                    .SelectMany(c => GetParagraphs(c).Select(p => (c.Sequence, p)))
                    .ToList();
                if (candidates.Count == 0) return [];

                return RelatedParagraphPicker.Pick(query with
                {
                    KnownCharacters = GetCharacters(story).Select(c => c.CharacterName).ToList(),
                    KnownLocations = GetLocations(story).Select(l => l.LocationName).ToList(),
                }, candidates);
            });
        }
        catch (Exception ex)
        {
            LogService.WriteToLog($"PickRelatedParagraphsAsync failed: {ex.Message}");
            return [];
        }
    }
    #endregion
}
