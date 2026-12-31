#nullable disable
namespace AIStoryBuildersV2.Shared.Models.JSON;

public class JSONChapters
{
    public JSONChapter[] chapter { get; set; }
}
public class JSONChapter
{
    public string chapter_name { get; set; }
    public string chapter_synopsis { get; set; }
    public JSONParagraphs[] paragraphs { get; set; }
}

public class JSONParagraphs
{
    /// <summary>The chapter's number. Set only on related passages, which come from other chapters.</summary>
    public int chapter { get; set; }
    public int sequence { get; set; }
    public string contents { get; set; }
    public string location_name { get; set; }
    public string timeline_name { get; set; }
    public string[] character_names { get; set; }
    public float relevance_score { get; set; }
}
