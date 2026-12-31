using AIStoryBuildersV2.Shared.Models;
using AIStoryBuildersV2.Shared.Stories;

namespace AIStoryBuildersV2.Tests;

/// <summary>Docs/Vector-Removal-Plan.md §6.1 and §10: picking related sections without vectors (VR-T1).</summary>
public class RelatedParagraphPickerTests : IDisposable
{
    readonly CultureScope _culture = new("en-US");
    readonly ServiceFixture _f = new();

    public void Dispose()
    {
        _f.Dispose();
        _culture.Dispose();
    }

    static RelatedQuery Query(string prompt = "", string text = "", string[]? characters = null, string location = "", string timeline = "",
        int chapter = 4, string[]? knownCharacters = null, string[]? knownLocations = null) =>
        new(chapter, timeline, characters ?? [], location, text, prompt, knownCharacters ?? [], knownLocations ?? []);

    static (int ChapterSequence, Paragraph Paragraph) Section(int chapter, string text, string[]? characters = null, string location = "",
        string timeline = "", int sequence = 1) =>
        (chapter, new Paragraph
        {
            Sequence = sequence,
            ParagraphContent = text,
            Characters = (characters ?? []).Select(n => new Character { CharacterName = n }).ToList(),
            Location = new Location { LocationName = location },
            Timeline = new Timeline { TimelineName = timeline },
        });

    static string[] Texts(IReadOnlyList<RelatedPick> picks) => [.. picks.Select(p => p.Paragraph.ParagraphContent)];

    // ---- scores ----

    [Theory]
    [InlineData(0.60f, 0.50f, 1f, 0.50f, true, 0.645f)]
    [InlineData(0.20f, 1f, 0f, 1f, false, 0.308f)]
    public void Combine_gives_the_scores_of_the_worked_example(float words, float characters, float location, float nearness, bool sameTimeline, float expected) =>
        Assert.Equal(expected, RelatedParagraphPicker.Combine(words, characters, location, nearness, sameTimeline), 0.001f);

    [Theory]
    [InlineData(1f, null, null)]
    [InlineData(null, 1f, null)]
    [InlineData(null, null, 1f)]
    [InlineData(1f, 1f, 1f)]
    public void Missing_signals_leave_the_scale_at_0_to_1(float? words, float? characters, float? location)
    {
        Assert.Equal(1f, RelatedParagraphPicker.Combine(words, characters, location, 1f, true), 0.0001f);
        Assert.Equal(0.7f, RelatedParagraphPicker.Combine(words, characters, location, 1f, false), 0.0001f);
    }

    [Fact]
    public void The_worked_example_comes_back_in_order_with_its_own_objects_and_labels()
    {
        var lighthouse = Section(2, "Ada hid the brass key in the wall.", ["Ada"], "Lighthouse", "Morning", 5);
        var harbor = Section(3, "Tom and Ada watched the ferry.", ["Ada", "Tom"], "Harbor", "Evening");
        var picks = RelatedParagraphPicker.Pick(
            Query("Ada looks for the brass key", characters: ["Ada", "Tom"], location: "Lighthouse", timeline: "Morning"),
            [Section(1, "Mara mended the nets.", ["Mara"], "Harbor", "Morning"), harbor, lighthouse]);

        Assert.Equal([2, 3], picks.Select(p => p.ChapterSequence));
        Assert.Same(lighthouse.Paragraph, picks[0].Paragraph);
        Assert.Same(harbor.Paragraph, picks[1].Paragraph);
        Assert.Equal(5, picks[0].Paragraph.Sequence);
        Assert.All(picks, p => Assert.InRange(p.Score, 0f, 1f));
    }

    [Fact]
    public void Each_signal_finds_a_section_alone()
    {
        (int, Paragraph)[] sections = [Section(3, "The necklace sank.", ["Ada"], "Harbor"), Section(3, "Rain fell all night.", ["Tom"], "Mill")];

        Assert.Equal(["The necklace sank."], Texts(RelatedParagraphPicker.Pick(Query("a lost necklace"), sections)));
        Assert.Equal(["The necklace sank."], Texts(RelatedParagraphPicker.Pick(Query(text: "Her necklace."), sections)));
        Assert.Equal(["The necklace sank."], Texts(RelatedParagraphPicker.Pick(Query(characters: ["Ada"]), sections)));
        Assert.Equal(["The necklace sank."], Texts(RelatedParagraphPicker.Pick(Query(location: "Harbor"), sections)));
    }

    [Fact]
    public void Another_timeline_counts_0_7()
    {
        var picks = RelatedParagraphPicker.Pick(Query(characters: ["Ada"], timeline: "Morning"),
            [Section(3, "Later.", ["Ada"], timeline: "Evening"), Section(3, "Now.", ["Ada"], timeline: " morning ")]);

        Assert.Equal(["Now.", "Later."], Texts(picks));
        Assert.Equal(0.7f, picks[1].Score / picks[0].Score, 0.0001f);
    }

    [Fact]
    public void Two_blank_timelines_are_the_same()
    {
        var pick = Assert.Single(RelatedParagraphPicker.Pick(Query(characters: ["Ada"], timeline: ""), [Section(3, "x y z", ["Ada"], timeline: " ")]));
        Assert.Equal(1f, pick.Score, 0.0001f);
    }

    [Fact]
    public void Nearer_chapters_win_when_the_rest_is_equal()
    {
        var picks = RelatedParagraphPicker.Pick(Query(characters: ["Ada"]), [Section(1, "One.", ["Ada"]), Section(3, "Three.", ["Ada"]), Section(2, "Two.", ["Ada"])]);
        Assert.Equal(["Three.", "Two.", "One."], Texts(picks));
    }

    [Fact]
    public void Rare_words_count_for_more_than_common_ones()
    {
        var picks = RelatedParagraphPicker.Pick(Query("the necklace"),
            [Section(3, "Under the bridge."), Section(3, "Over the hill."), Section(3, "By the mill."), Section(3, "A necklace glittered.")]);
        Assert.Equal("A necklace glittered.", picks[0].Paragraph.ParagraphContent);
    }

    [Fact]
    public void A_section_with_almost_no_matching_words_is_not_kept()
    {
        // One of twenty query words, and that one is in every section: about 0.05 or less.
        var prompt = "the " + string.Join(' ', Enumerable.Range(0, 19).Select(i => "word" + i));
        Assert.Empty(RelatedParagraphPicker.Pick(Query(prompt, timeline: "Morning"), [Section(3, "Under the bridge.", timeline: "Morning")]));
    }

    [Fact]
    public void Nearness_and_timeline_alone_are_not_enough() =>
        Assert.Empty(RelatedParagraphPicker.Pick(Query("dragon", characters: ["Ada"], location: "Mill", timeline: "Morning"),
            [Section(3, "Rain fell.", ["Tom"], "Harbor", "Morning")]));

    // ---- names ----

    [Fact]
    public void Names_match_trimmed_and_in_any_case()
    {
        var picks = RelatedParagraphPicker.Pick(Query(characters: [" ADA "], location: "old mill"), [Section(3, "Rain.", ["Ada"], "Old Mill ")]);
        Assert.Equal(1f, Assert.Single(picks).Score, 0.0001f);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("Unknown")]
    [InlineData("unknown")]
    public void Blank_and_Unknown_names_are_ignored(string name)
    {
        Assert.Empty(RelatedParagraphPicker.Pick(Query(characters: [name], location: name, knownCharacters: [name], knownLocations: [name]),
            [Section(3, "Rain.", [name], name)]));

        // They don't lower the score of the names that do count, either.
        var picks = RelatedParagraphPicker.Pick(Query(characters: ["Ada", name], location: name), [Section(3, "Rain.", ["Ada"], "Mill")]);
        Assert.Equal(1f, Assert.Single(picks).Score, 0.0001f);
    }

    [Theory]
    [InlineData("Bring Ann back.", "Ann", true)]
    [InlineData("Ann", "Ann", true)]
    [InlineData("Is it (Ann)?", "Ann", true)]
    [InlineData("They reach the Annex.", "Ann", false)]
    [InlineData("They reach the Annex with Ann.", "Ann", true)]
    [InlineData("Then Jean-Luc speaks.", "Jean-Luc", true)]
    [InlineData("What she will do.", "Will", false)]
    [InlineData("What Will does.", "Will", true)]
    public void A_known_character_counts_when_the_prompt_or_the_text_names_them(string text, string name, bool found)
    {
        // The section shares no word with the text, so only the character can match.
        (int, Paragraph)[] sections = [Section(3, "Rain fell.", [name])];
        Assert.Equal(found, RelatedParagraphPicker.Pick(Query(prompt: text, knownCharacters: [name]), sections).Count == 1);
        Assert.Equal(found, RelatedParagraphPicker.Pick(Query(text: text, knownCharacters: [name]), sections).Count == 1);
    }

    [Fact]
    public void A_known_location_counts_when_the_prompt_names_it() =>
        Assert.Single(RelatedParagraphPicker.Pick(Query("Return to Raven Hill.", knownLocations: ["Raven Hill"]), [Section(3, "Rain fell.", location: "Raven Hill")]));

    [Fact]
    public void Words_are_lower_case_and_split_at_anything_but_letters_and_digits()
    {
        Assert.Equal(["1893", "jean", "key", "luc", "été"],
            RelatedParagraphPicker.Words("Jean-Luc: a KEY, a key; 1893… Été x").Order(StringComparer.Ordinal));
        Assert.Empty(RelatedParagraphPicker.Words(null));
        Assert.Empty(RelatedParagraphPicker.Words(" a - b "));
    }

    // ---- limits ----

    [Fact]
    public void Sections_of_this_or_a_later_chapter_never_appear()
    {
        var picks = RelatedParagraphPicker.Pick(Query(characters: ["Ada"], chapter: 2),
            [Section(1, "Before.", ["Ada"]), Section(2, "Same.", ["Ada"]), Section(3, "After.", ["Ada"])]);
        Assert.Equal(["Before."], Texts(picks));
    }

    [Fact]
    public void Identical_text_appears_once_and_the_limit_is_applied_after_that()
    {
        var sections = Enumerable.Range(1, 12).Select(i => Section(3, "Text " + i, ["Ada"], sequence: i))
            .Concat(Enumerable.Range(20, 5).Select(i => Section(3, "Repeated", ["Ada"], sequence: i)))
            .ToList();
        var picks = RelatedParagraphPicker.Pick(Query(characters: ["Ada"]), sections);

        Assert.Equal(RelatedParagraphPicker.MaxPicks, picks.Count);
        Assert.Single(picks, p => p.Paragraph.ParagraphContent == "Repeated");
    }

    [Fact]
    public void Ties_go_to_the_later_section_and_the_input_order_does_not_matter()
    {
        var sections = Enumerable.Range(1, 15).Select(i => Section(1 + i % 3, "Ada and the key " + i, ["Ada"], sequence: i)).ToList();
        var query = Query("the key of Ada", characters: ["Ada"]);
        var picks = RelatedParagraphPicker.Pick(query, sections);
        sections.Reverse();

        Assert.Equal(Texts(picks), Texts(RelatedParagraphPicker.Pick(query, sections)));
        Assert.Equal([14, 11, 8, 5, 2], picks.Take(5).Select(p => p.Paragraph.Sequence));
    }

    // ---- empty input ----

    [Fact]
    public void Nothing_to_go_on_gives_an_empty_list()
    {
        Assert.Empty(RelatedParagraphPicker.Pick(Query(timeline: "Morning"), [Section(3, "Rain.", ["Ada"], "Mill", "Morning")]));
        Assert.Empty(RelatedParagraphPicker.Pick(Query("Rain"), []));
        Assert.Empty(RelatedParagraphPicker.Pick(Query(characters: ["Ada"]), [Section(3, "  ", ["Ada"])]));
    }

    [Fact]
    public void Null_fields_do_not_throw()
    {
        var bare = new Paragraph { ParagraphContent = "Rain fell.", Characters = null!, Location = null!, Timeline = null! };
        var nullNames = new Paragraph { ParagraphContent = "Rain stopped.", Characters = [null!, new Character()], Location = new Location(), Timeline = new Timeline() };
        (int, Paragraph)[] sections = [(3, bare), (3, nullNames), (3, new Paragraph()), (3, null!)];

        Assert.Empty(RelatedParagraphPicker.Pick(new RelatedQuery(4, null!, null!, null!, null!, null!, null!, null!), sections));
        Assert.Equal(2, RelatedParagraphPicker.Pick(new RelatedQuery(4, null!, [null!], null!, null!, "rain", [null!], [null!]), sections).Count);
    }

    // ---- the service ----

    static AIPrompt Prompt(string text) => new() { AIPromptText = text, NumberOfWords = "100", ModelId = "test-model" };

    [Fact]
    public async Task The_service_picks_from_earlier_chapters_with_real_labels_and_no_embedding_model()
    {
        _f.Embeddings.Fail = true;
        var chapter = _f.Chapter(2);
        var paragraph = _f.Service.GetParagraphs(chapter)[1];

        var picks = await _f.Service.PickRelatedParagraphsAsync(chapter, paragraph, Prompt("When the smoke cleared, Father was gone."));

        var first = picks[0];
        Assert.Equal("When the smoke cleared, Father was gone.", first.Paragraph.ParagraphContent);
        Assert.Equal(1, first.ChapterSequence);
        Assert.Equal(2, first.Paragraph.Sequence);
        Assert.Equal("Ridge", first.Paragraph.Location.LocationName);
        Assert.Equal("Years Before", first.Paragraph.Timeline.TimelineName);
        Assert.Equal(["Balt"], first.Paragraph.Characters.Select(c => c.CharacterName));
        Assert.All(picks, p => Assert.Equal(1, p.ChapterSequence));
    }

    [Fact]
    public async Task The_service_uses_the_names_of_the_story()
    {
        // Nothing is tagged and no section contains the word "Village": only Locations/Village.csv makes the prompt match.
        var picks = await _f.Service.PickRelatedParagraphsAsync(_f.Chapter(2), new Paragraph { Sequence = 3 }, Prompt("Village"));
        Assert.Equal(["Years later, Freya found Balt mending nets."], Texts(picks));
    }

    [Fact]
    public async Task The_first_chapter_has_no_related_sections() =>
        Assert.Empty(await _f.Service.PickRelatedParagraphsAsync(_f.Chapter(1), _f.Service.GetParagraphs(_f.Chapter(1))[2], Prompt("Balt")));

    [Fact]
    public async Task A_failure_is_logged_once_and_gives_no_passages()
    {
        var chapter = new Chapter { ChapterName = "Chapter 2", Sequence = 2, Story = null! };
        Assert.Empty(await _f.Service.PickRelatedParagraphsAsync(chapter, new Paragraph(), Prompt("Balt")));
        Assert.Contains("PickRelatedParagraphsAsync failed: ", Assert.Single(_f.Log.Lines));
    }

    [Fact]
    public async Task A_section_that_cannot_be_opened_is_left_out()
    {
        var file = Path.Combine(_f.StoryDir, "Chapters", "Chapter1", "Paragraph1.txt");
        using var held = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);
        var picks = await _f.Service.PickRelatedParagraphsAsync(_f.Chapter(2), new Paragraph { Sequence = 3 }, Prompt("Balt"));

        Assert.Equal(2, picks.Count);
        Assert.DoesNotContain("Balt and his father held the ridge until dusk.", Texts(picks));
    }
}
