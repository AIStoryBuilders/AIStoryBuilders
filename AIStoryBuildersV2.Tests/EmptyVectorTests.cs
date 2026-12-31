using System.IO.Compression;
using AIStoryBuildersV2.Shared.Models;
using AIStoryBuildersV2.Shared.Models.JSON;
using AIStoryBuildersV2.Shared.Stories;
using Character = AIStoryBuildersV2.Shared.Models.Character;

namespace AIStoryBuildersV2.Tests;

/// <summary>
/// Docs/Vector-Removal-Plan.md §6.4 and §10 (VR-T4): every writer leaves the vector field empty and keeps its "|", without
/// an embedding model. Old vectors stay until V2 writes their file.
/// </summary>
public class EmptyVectorTests : IDisposable
{
    const string Ch1P1 = "Chapters/Chapter1/Paragraph1.txt";
    readonly CultureScope _culture = new("en-US");
    readonly ServiceFixture _f = new();

    public EmptyVectorTests() => _f.Embeddings.Fail = true;

    public void Dispose()
    {
        _f.Dispose();
        _culture.Dispose();
    }

    static Dictionary<string, string> Tree(string dir) =>
        Directory.GetFiles(dir, "*", SearchOption.AllDirectories)
            .ToDictionary(f => Path.GetRelativePath(dir, f).Replace('\\', '/'), File.ReadAllText);

    /// <summary>Every record of a story file that has a vector field ends in "|", with the right number of fields.</summary>
    static void AssertEmptyVector(string path, string text)
    {
        var fields = path.StartsWith("Characters/") ? 4 : path.StartsWith("Locations/") ? 3 : path.Contains("/Paragraph") ? 5 : 2;
        var records = path.StartsWith("Chapters/") ? [text.TrimEnd('\r', '\n')] : text.Split("\r\n").Where(l => l.Length > 0).ToArray();
        Assert.All(records, r =>
        {
            Assert.EndsWith("|", r);
            Assert.Equal(fields, r.Split('|').Length);
        });
    }

    static bool HasVectorField(string path) => path.StartsWith("Characters/") || path.StartsWith("Locations/") || path.StartsWith("Chapters/");

    Timeline PresentDay()
    {
        var t = _f.Service.GetTimelines(_f.Story).Single(x => x.TimelineName == "Present Day");
        t.Story = _f.Story;
        return t;
    }

    static readonly Dictionary<string, Func<EmptyVectorTests, Task>> Writers = new()
    {
        ["AddChapterAsync"] = t => t._f.Service.AddChapterAsync(new Chapter { Synopsis = "New", Story = t._f.Story }, "Chapter3"),
        ["InsertChapterAsync"] = t => t._f.Service.InsertChapterAsync(new Chapter { ChapterName = "Chapter 3", Sequence = 3, Synopsis = "New", Story = t._f.Story }),
        ["UpdateChapterAsync"] = t => t._f.Service.UpdateChapterAsync(new Chapter { ChapterName = "Chapter 1", Sequence = 1, Synopsis = "New", Story = t._f.Story }),
        ["AddParagraph"] = t => { t._f.Service.AddParagraph(t._f.Chapter(1), new Paragraph { Sequence = 4 }); return Task.CompletedTask; },
        ["UpdateParagraph"] = t => t._f.Service.UpdateParagraph(t._f.Chapter(1), new Paragraph { Sequence = 1, ParagraphContent = "New\ntext." }),
        ["AddLocationAsync"] = t => t._f.Service.AddLocationAsync(new Location { Story = t._f.Story, LocationName = "Fjord", LocationDescription = [new() { Description = "Cold." }] }),
        ["UpdateLocationDescriptions"] = t => t._f.Service.UpdateLocationDescriptions(new Location { Story = t._f.Story, LocationName = "Ridge", LocationDescription = [new() { Description = "High." }] }),
        ["UpdateLocationName"] = t => { t._f.Service.UpdateLocationName(new Location { Story = t._f.Story, LocationName = "High Ridge" }, "Ridge"); return Task.CompletedTask; },
        ["DeleteLocation"] = t => { t._f.Service.DeleteLocation(new Location { Story = t._f.Story, LocationName = "Ridge" }); return Task.CompletedTask; },
        ["AddUpdateCharacterAsync"] = t => t._f.Service.AddUpdateCharacterAsync(new Character { Story = t._f.Story, CharacterBackground = [new() { Type = "Facts", Description = "Old." }] }, "Balt"),
        ["UpdateCharacterNameAsync"] = t => t._f.Service.UpdateCharacterNameAsync(new Character { Story = t._f.Story, CharacterName = "Freyja" }, "Freya"),
        ["DeleteCharacter"] = t => { t._f.Service.DeleteCharacter(new Character { Story = t._f.Story, CharacterName = "Father" }, "Father"); return Task.CompletedTask; },
        ["UpdateTimelineAndTimelineNameAsync"] = t => { var tl = t.PresentDay(); tl.TimelineName = "Now"; return t._f.Service.UpdateTimelineAndTimelineNameAsync(tl, "Present Day"); },
        ["DeleteTimelineAndTimelineNameAsync"] = t => t._f.Service.DeleteTimelineAndTimelineNameAsync(t.PresentDay(), "Present Day"),
    };

    public static TheoryData<string> WriterNames => new(Writers.Keys);

    [Theory]
    [MemberData(nameof(WriterNames))]
    public async Task Every_file_a_writer_writes_has_empty_vectors(string writer)
    {
        var before = Tree(_f.StoryDir);
        await Writers[writer](this);

        var written = Tree(_f.StoryDir).Where(f => HasVectorField(f.Key) && !before.ContainsValue(f.Value)).ToList();
        Assert.NotEmpty(written);
        Assert.All(written, f => AssertEmptyVector(f.Key, f.Value));
        Assert.Empty(_f.Embeddings.Inputs);
        Assert.DoesNotContain(_f.Log.Lines, l => l.Contains("The model didn't load"));
    }

    [Fact]
    public async Task A_new_story_and_an_imported_story_have_empty_vectors()
    {
        await _f.Service.WriteNewStoryAsync(new Story { Title = "New" }, new JSONStory
        {
            characters = [new() { name = "Ada", descriptions = [new() { description_type = "History", description = "Lost.", timeline_name = "Storm" }] }],
            locations = [new() { name = "Light", descriptions = ["Tall."] }],
            timelines = [new() { name = "Storm", description = "Wind." }],
        }, new JSONChapters { chapter = [new() { chapter_synopsis = "The storm.", paragraphs = [new() { contents = "Ada\nclimbed.", character_names = ["Ada"] }] }] });

        await _f.Service.PersistImportedStoryAsync(new Story
        {
            Title = "Imported",
            Character = [new() { CharacterName = "Ada", CharacterBackground = [new() { Type = "Facts", Description = "Old." }] }],
            Location = [new() { LocationName = "Light", LocationDescription = [new() { Description = "Tall." }] }],
            Chapter = [new() { Synopsis = "The storm.", Paragraph = [new() { ParagraphContent = "Ada\n\nclimbed." }] }],
        });

        foreach (var title in new[] { "New", "Imported" })
        {
            var files = Tree(_f.Dir.Combine(title)).Where(f => HasVectorField(f.Key)).ToList();
            Assert.Equal(4, files.Count);
            Assert.All(files, f => AssertEmptyVector(f.Key, f.Value));

            // What was written reads back.
            var chapter = Assert.Single(_f.Service.GetChapters(new Story { Title = title }));
            Assert.Equal("The storm.", chapter.Synopsis);
            Assert.StartsWith("Ada\n", Assert.Single(_f.Service.GetParagraphs(chapter)).ParagraphContent);
            Assert.Single(Assert.Single(_f.Service.GetCharacters(new Story { Title = title })).CharacterBackground);
            Assert.Equal("Tall.", Assert.Single(Assert.Single(_f.Service.GetLocations(new Story { Title = title })).LocationDescription).Description);
        }
    }

    [Fact]
    public async Task Opening_and_exporting_an_old_story_changes_no_byte()
    {
        var before = Tree(_f.StoryDir);
        var story = (await _f.Service.GetStorysAsync()).Single();
        await _f.Service.LoadFullStoryAsync(story);
        var bytes = _f.Service.ExportProject(story);

        Assert.Equal(before, Tree(_f.StoryDir));
        using var zip = new ZipArchive(new MemoryStream(bytes));
        foreach (var (path, text) in before.Where(f => HasVectorField(f.Key)))
        {
            using var reader = new StreamReader(zip.GetEntry(path)!.Open());
            Assert.Equal(text, reader.ReadToEnd());
        }
    }

    [Fact]
    public async Task Reload_empties_every_vector_and_keeps_the_text()
    {
        void Write(string relative, string text) => File.WriteAllText(Path.Combine(_f.StoryDir, relative), text);
        Write(Ch1P1, "Ridge|Years Before|[Balt]|Line one.\r\n\r\nLine two.|" + FixtureVectors.Format("x"));
        Write("Chapters/Chapter1/Paragraph2.txt", "Ridge|Years Before|[Balt]| |" + FixtureVectors.Format(" "));
        var before = Tree(_f.StoryDir).Where(f => HasVectorField(f.Key)).ToDictionary();

        await _f.Service.ReloadStoryAsync((await _f.Service.GetStorysAsync()).Single(), new Progress<string>(_ => { }));

        var after = Tree(_f.StoryDir).Where(f => HasVectorField(f.Key)).ToDictionary();
        Assert.Equal(before.Keys.Order(), after.Keys.Order());
        Assert.All(after, f => AssertEmptyVector(f.Key, f.Value));
        Assert.All(after, f => Assert.Equal(V1TreeComparer.VectorRegex().Replace(before[f.Key], ""), f.Value));
        Assert.Equal("Line one.\n\nLine two.", _f.Service.GetParagraphs(_f.Chapter(1))[0].ParagraphContent);
    }
}
