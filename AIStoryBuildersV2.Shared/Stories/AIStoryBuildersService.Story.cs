#nullable disable
using AIStoryBuildersV2.Shared.Models.JSON;
using Character = AIStoryBuildersV2.Shared.Models.Character;
using Location = AIStoryBuildersV2.Shared.Models.Location;
using Timeline = AIStoryBuildersV2.Shared.Models.Timeline;

namespace AIStoryBuildersV2.Shared.Stories;

// Readers. Unlike V1, a bad record is skipped (and logged) instead of emptying the whole collection (D32).
public partial class AIStoryBuildersService
{
    #region *** Story ***
    /// <summary>V1's GetStorys, now async over <see cref="IStoryLibraryStore"/> (D25). Rows keep file order.</summary>
    public async Task<List<Story>> GetStorysAsync()
    {
        try
        {
            var entries = await _library.ListAsync();
            return entries.Select((e, i) => new Story
            {
                Id = int.TryParse(e.Id, out var id) ? id : i + 1,
                Title = e.Title,
                Style = e.Style,
                Theme = e.Theme,
                Synopsis = e.Synopsis,
                WorldFacts = e.WorldFacts ?? "",
            }).ToList();
        }
        catch (Exception ex)
        {
            LogService.WriteToLog("GetStorys: " + ex.Message);
            return [];
        }
    }

    /// <summary>Whether a story with this title exists (case-insensitive). Never Directory.Exists (D5, D25).</summary>
    public async Task<bool> StoryExistsAsync(string title) =>
        (await _library.ListAsync()).Any(e => StoryTitle.SameTitle(e.Title, title));
    #endregion

    #region *** Timelines ***
    public List<Timeline> GetTimelines(Story story) => Reader.GetTimelines(StoryPath(story.Title));
    #endregion

    #region *** Locations ***
    public List<Location> GetLocations(Story story) => Reader.GetLocations(StoryPath(story.Title));

    /// <summary>Case-insensitive match against the location file names (V1).</summary>
    public bool LocationExists(Location objLocation)
    {
        try
        {
            var folder = Path.Combine(StoryPath(objLocation.Story.Title), "Locations");
            if (!Directory.Exists(folder)) return false;
            return EnumerateEntityFiles(folder)
                .Any(f => string.Equals(Path.GetFileNameWithoutExtension(f), objLocation.LocationName, StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception ex)
        {
            LogService.WriteToLog("LocationExists: " + ex.Message);
            return true;
        }
    }
    #endregion

    #region *** Characters ***
    public List<Character> GetCharacters(Story story) => Reader.GetCharacters(StoryPath(story.Title));
    #endregion

    #region *** Chapter ***
    public List<Chapter> GetChapters(Story story) => Reader.GetChapters(StoryPath(story.Title), story);

    public int CountChapters(Story story)
    {
        var folder = Path.Combine(StoryPath(story.Title), "Chapters");
        return Directory.Exists(folder) ? Directory.GetDirectories(folder).Length : 0;
    }
    #endregion

    #region *** Paragraph ***
    public List<Paragraph> GetParagraphs(Chapter chapter)
    {
        var paragraphs = new List<Paragraph>();
        foreach (var (number, record) in ReadParagraphRecords(chapter))
        {
            paragraphs.Add(new Paragraph
            {
                Sequence = number,
                Location = new Location { LocationName = record.Location },
                Timeline = new Timeline { TimelineName = record.Timeline },
                Characters = record.Characters.Select(n => new Character { CharacterName = n }).ToList(),
                ParagraphContent = record.Content,
                Chapter = chapter,
            });
        }
        return paragraphs;
    }

    public List<AIParagraph> GetParagraphVectors(Chapter chapter, string TimelineName) => GetParagraphVectorsInternal(chapter, TimelineName);

    public List<AIParagraph> GetAllParagraphVectors(Chapter chapter) => GetParagraphVectorsInternal(chapter, null);

    /// <summary>The paragraphs of a chapter that have a valid 384-number vector (multi-line paragraphs included, unlike V1).</summary>
    public List<ParagraphVectorEntry> GetAllParagraphVectorsForChapter(Chapter chapter)
    {
        var entries = new List<ParagraphVectorEntry>();
        foreach (var (number, record) in ReadParagraphRecords(chapter))
        {
            if (StoryFormat.ParseVector(record.Vector) is { } vector)
            {
                entries.Add(new ParagraphVectorEntry($"Ch{chapter.Sequence}_P{number}", record.Content, vector, record.Timeline));
            }
        }
        return entries;
    }

    private List<AIParagraph> GetParagraphVectorsInternal(Chapter chapter, string TimelineName) =>
        ReadParagraphRecords(chapter)
            .Where(p => TimelineName == null || TimelineName == p.Record.Timeline)
            .Select(p => new AIParagraph
            {
                sequence = p.Number,
                location_name = p.Record.Location,
                timeline_name = p.Record.Timeline,
                character_names = [.. p.Record.Characters],
                contents = p.Record.Content,
                vectors = p.Record.Vector,
            })
            .ToList();

    /// <summary>Whether a paragraph file exists but can't be opened right now, for example while OneDrive holds it.</summary>
    public bool HasUnreadableParagraphs(Chapter chapter)
    {
        foreach (var file in ParagraphFiles(chapter).Values)
        {
            try { using var stream = File.OpenRead(file); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return true; }
        }
        return false;
    }

    public int CountParagraphs(Chapter chapter) => ParagraphFiles(chapter).Count;

    private SortedDictionary<int, string> ParagraphFiles(Chapter chapter) => Reader.ParagraphFiles(ChapterPath(chapter));

    private List<(int Number, StoryFormat.ParagraphRecord Record)> ReadParagraphRecords(Chapter chapter) => Reader.ReadParagraphRecords(ChapterPath(chapter));
    #endregion

    private static IEnumerable<string> EnumerateEntityFiles(string folder) => StoryFolderReader.EnumerateEntityFiles(folder);

    /// <summary>The reading code itself is in AIStoryBuildersV2.StoryFiles, which Worlds uses too.</summary>
    private StoryFolderReader Reader => new(LogService.WriteToLog);
}
