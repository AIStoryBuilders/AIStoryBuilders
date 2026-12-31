using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using AIStoryBuildersV2.Embeddings.Onnx;
using AIStoryBuildersV2.Shared.AI;
using AIStoryBuildersV2.Shared.Graph;
using AIStoryBuildersV2.Shared.Models;
using AIStoryBuildersV2.Shared.Stories;
using AIStoryBuildersV2.Shared.Stories.Storage;
using Microsoft.Extensions.AI;

namespace AIStoryBuildersV2.Tests;

/// <summary>
/// The comparison of the vector picks with the new ones (Docs/Vector-Removal-Plan.md §6.3, VR-T2). The first two tests are
/// opt-in: they skip unless ASB_COMPARE_DIR names a COPY of a stories folder with a cases.csv. The files they write there hold
/// manuscript text and are never committed. The other tests check the comparison itself. VR-T6 deletes this file.
/// </summary>
public class RelatedComparisonTests
{
    const string Variable = "ASB_COMPARE_DIR";

    static string? Dir => Environment.GetEnvironmentVariable(Variable) is { } dir && !string.IsNullOrWhiteSpace(dir) ? Path.GetFullPath(dir) : null;

    [SkippableFact]
    public async Task Compare_writes_a_blind_report()
    {
        Skip.If(Dir is null, $"Set {Variable} to a copy of a stories folder with a cases.csv.");
        RelatedComparison.CheckFolder(Dir!);
        using var generator = new LocalEmbeddingGenerator();
        await RelatedComparison.CompareAsync(Dir!, generator);
    }

    [SkippableFact]
    public void Answers_meet_the_bar()
    {
        Skip.If(Dir is null, $"Set {Variable} to a copy of a stories folder with a cases.csv.");
        RelatedComparison.CheckFolder(Dir!);
        var problems = RelatedComparison.Judge(Dir!);
        Skip.If(problems is null, "answers.csv is missing or has blanks.");
        Assert.True(problems!.Count == 0, string.Join("\n", problems));
    }

    // ---- tests of the comparison itself ----

    const string Header = "Id|Title|Chapter|Section|Start|Kind|Prompt\n";
    const string Cases = Header +
        "c01|Forgetting Baldur|2|1|empty|facts|Freya remembers the smoke at the ridge\n" +
        "c02|forgetting baldur|2|2|stored|theme|\n";

    static TempDir Copy(string cases = Cases)
    {
        var dir = new TempDir();
        FixtureFactory.WriteBefore(dir.Path);
        File.WriteAllText(dir.Combine("cases.csv"), cases);
        return dir;
    }

    static string Read(TempDir dir, string file) => File.ReadAllText(dir.Combine(file));

    [Fact]
    public async Task The_report_is_blind_and_the_key_says_which_list_is_which()
    {
        using var dir = Copy();
        await RelatedComparison.CompareAsync(dir.Path, new FakeEmbeddingGenerator());

        var report = Read(dir, "report.md");
        Assert.Contains("Freya remembers the smoke at the ridge", report);
        Assert.Contains("When the smoke cleared, Father was gone.", report);
        // c02 starts from its stored text; c01 is treated as a new section.
        Assert.Contains("At the ridge, Freya found a silver necklace in the heather.", report);
        Assert.DoesNotContain("Freya handed Balt a raven feather.", report);
        foreach (var hint in new[] { "old", "new", "score", "Years Before" })
            Assert.DoesNotMatch($@"\b{hint}\b", report);

        var key = Read(dir, "key.csv").Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(3, key.Length);
        Assert.All(key.Skip(1), line => Assert.Equal(["new", "old"], line.Split('|')[1..3].Order()));
        Assert.Equal("Id|Better\nc01|\nc02|\n", Read(dir, "answers.csv"));
    }

    [Fact]
    public async Task A_second_run_gives_the_same_files_and_keeps_the_answers()
    {
        using var dir = Copy();
        await RelatedComparison.CompareAsync(dir.Path, new FakeEmbeddingGenerator());
        var (report, key) = (Read(dir, "report.md"), Read(dir, "key.csv"));
        File.WriteAllText(dir.Combine("answers.csv"), "Id|Better\nc01|A\nc02|\n");
        File.AppendAllText(dir.Combine("cases.csv"), "c03|Forgetting Baldur|2|1|empty|facts|The raven\n");

        await RelatedComparison.CompareAsync(dir.Path, new FakeEmbeddingGenerator());

        Assert.StartsWith(report, Read(dir, "report.md"));
        Assert.StartsWith(key, Read(dir, "key.csv"));
        Assert.Equal("Id|Better\nc01|A\nc02|\nc03|\n", Read(dir, "answers.csv"));
    }

    [Fact]
    public async Task Lists_that_changed_after_they_were_judged_stop_the_run()
    {
        using var dir = Copy();
        await RelatedComparison.CompareAsync(dir.Path, new FakeEmbeddingGenerator());
        File.WriteAllText(dir.Combine("answers.csv"), "Id|Better\nc01|A\nc02|\n");
        var report = Read(dir, "report.md");
        File.WriteAllText(dir.Combine("cases.csv"), Cases.Replace("Freya remembers the smoke at the ridge", "mending nets"));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RelatedComparison.CompareAsync(dir.Path, new FakeEmbeddingGenerator()));

        Assert.Contains("c01", ex.Message);
        Assert.Equal(report, Read(dir, "report.md"));
        Assert.Equal("Id|Better\nc01|A\nc02|\n", Read(dir, "answers.csv"));
    }

    [Fact]
    public async Task A_story_without_vectors_gets_them_first_and_one_with_them_is_not_written()
    {
        using var dir = Copy();
        var file = dir.Combine("Forgetting Baldur/Chapters/Chapter1/Paragraph1.txt");
        await RelatedComparison.CompareAsync(dir.Path, new FakeEmbeddingGenerator());
        Assert.False(Directory.Exists(dir.Combine("Forgetting Baldur/Graph")));

        var record = StoryFormat.ParseParagraph(File.ReadAllText(file))!;
        File.WriteAllText(file, StoryFormat.FormatParagraph(record.Location, record.Timeline, record.Characters, record.Content, ""));
        await RelatedComparison.CompareAsync(dir.Path, new FakeEmbeddingGenerator());

        Assert.NotNull(StoryFormat.ParseVector(StoryFormat.ParseParagraph(File.ReadAllText(file))!.Vector));
    }

    [Theory]
    [InlineData("c01|Forgetting Baldur|2|1|empty|facts|", "needs a prompt")]
    [InlineData("c01|Forgetting Baldur|1|1|empty|facts|x", "Chapter")]
    [InlineData("c01|Forgetting Baldur|2|9|empty|facts|x", "no section 9")]
    [InlineData("c01|Another story|2|1|empty|facts|x", "no story")]
    [InlineData("c01|Forgetting Baldur|2|1|begin|facts|x", "Start")]
    [InlineData("c01|Forgetting Baldur|2|1|empty|mood|x", "Kind")]
    [InlineData("c01|Forgetting Baldur|2", "7 fields")]
    [InlineData("c01|Forgetting Baldur|2|1|empty|facts|x\nc01|Forgetting Baldur|2|2|empty|facts|x", "twice")]
    public async Task A_bad_case_is_named_and_nothing_is_written(string lines, string expected)
    {
        using var dir = Copy(Header + lines + "\n");
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => RelatedComparison.CompareAsync(dir.Path, new FakeEmbeddingGenerator()));
        Assert.Contains(expected, ex.Message);
        Assert.False(File.Exists(dir.Combine("report.md")));
    }

    [Fact]
    public void A_folder_inside_the_repo_or_the_real_stories_folder_is_refused()
    {
        Assert.Throws<InvalidOperationException>(() => RelatedComparison.CheckFolder(Path.Combine(FixtureFactory.SourceFixturePath("V1Story")!, "before")));
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        Assert.Throws<InvalidOperationException>(() => RelatedComparison.CheckFolder(Path.Combine(documents, "AIStoryBuilders")));
        using var dir = new TempDir();
        RelatedComparison.CheckFolder(dir.Path);
    }

    /// <summary>40 judged cases in 3 stories: 20 empty and 20 stored, of which 10 are theme cases. The new list is always A.</summary>
    static TempDir Judged(Func<int, string> answer, int count = 40)
    {
        var dir = new TempDir();
        var ids = Enumerable.Range(0, count).ToList();
        File.WriteAllText(dir.Combine("cases.csv"), Header + string.Concat(ids.Select(i =>
            $"c{i}|Story {i % 3}|2|1|{(i % 2 == 0 ? "empty" : "stored")}|{(i % 4 == 0 ? "theme" : "facts")}|x\n")));
        File.WriteAllText(dir.Combine("key.csv"), "Id|A|B|Lists|OldScores|NewScores\n" + string.Concat(ids.Select(i => $"c{i}|new|old|h|0.5 0.3|0.9 0.1\n")));
        File.WriteAllText(dir.Combine("answers.csv"), "Id|Better\n" + string.Concat(ids.Select(i => $"c{i}|{answer(i)}\n")));
        return dir;
    }

    [Fact]
    public void Answers_that_meet_the_bar_pass_and_the_counts_are_written()
    {
        // Every fifth case goes to the old list: 32 of 40 is exactly 80%.
        using var dir = Judged(i => i % 5 == 0 ? "B" : i % 2 == 0 ? "same" : "a");
        Assert.Empty(RelatedComparison.Judge(dir.Path)!);

        var result = Read(dir, "result.md");
        Assert.Contains("| All | 40 | 16 | 16 | 8 | 80% |", result);
        Assert.Contains("| New | 0.50 | 0.10 | 0.90 |", result);
        Assert.Contains("| Old | 0.40 | 0.30 | 0.50 |", result);
    }

    [Fact]
    public void Each_part_of_the_bar_can_fail_alone()
    {
        using var all = Judged(i => i % 2 == 1 && i < 18 ? "B" : "A");           // 9 of the stored cases
        Assert.Contains("All", Assert.Single(RelatedComparison.Judge(all.Path)!));
        using var empty = Judged(i => i % 4 == 2 && i < 20 ? "B" : "A");         // 5 of 20 empty cases, 35 of 40 in all
        Assert.Contains("Empty", Assert.Single(RelatedComparison.Judge(empty.Path)!));
        using var few = Judged(_ => "A", count: 29);
        Assert.Contains(RelatedComparison.Judge(few.Path)!, p => p.Contains("30 cases"));
        using var typo = Judged(i => i == 3 ? "C" : "A");
        Assert.Throws<InvalidOperationException>(() => RelatedComparison.Judge(typo.Path));
    }

    [Fact]
    public void More_than_half_of_the_theme_cases_lost_fails()
    {
        // 6 of 10 theme cases are lost. They are all empty cases too, so that part fails with it.
        using var dir = Judged(i => i % 4 == 0 && i < 24 ? "B" : "A");
        Assert.Contains(RelatedComparison.Judge(dir.Path)!, p => p.Contains("Theme"));
        using var half = Judged(i => i % 4 == 0 && i < 20 ? "B" : "A");
        Assert.DoesNotContain(RelatedComparison.Judge(half.Path)!, p => p.Contains("Theme"));
    }

    [Fact]
    public void Missing_or_blank_answers_are_not_judged()
    {
        using var blank = Judged(i => i == 7 ? "" : "A");
        Assert.Null(RelatedComparison.Judge(blank.Path));
        File.Delete(blank.Combine("answers.csv"));
        Assert.Null(RelatedComparison.Judge(blank.Path));
        Assert.False(File.Exists(blank.Combine("result.md")));
    }
}

/// <summary>Runs both pickers over the cases of a folder, writes the blind report and judges the answers.</summary>
static class RelatedComparison
{
    sealed record Case(string Id, string Title, int Chapter, int Section, bool Empty, bool Theme, string Prompt);

    sealed record Pick(string Text, float Score);

    sealed record Result(Case Case, Paragraph Section, List<Pick> Old, List<Pick> New)
    {
        /// <summary>Whether A is the new list. It follows from the id, so a second run gives the same order.</summary>
        public bool NewIsA { get; } = SHA256.HashData(Encoding.UTF8.GetBytes(Case.Id))[0] % 2 == 0;

        /// <summary>Changes when either list does, so that an answer is never counted for lists nobody judged.</summary>
        public string Lists { get; } = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            string.Join('\u0001', Old.Select(p => p.Text)) + '\u0002' + string.Join('\u0001', New.Select(p => p.Text)))), 0, 8);
    }

    /// <summary>The run can write to the stories and leaves manuscript text behind, so only a copy outside the repo will do.</summary>
    public static void CheckFolder(string dir)
    {
        var repo = Path.GetFullPath(Path.Combine(FixtureFactory.SourceFixturePath("")!, "..", ".."));
        if (IsInside(dir, repo)) throw new InvalidOperationException("ASB_COMPARE_DIR must be outside the repo: the reports hold manuscript text.");
        var stories = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AIStoryBuilders");
        if (IsInside(dir, stories)) throw new InvalidOperationException("ASB_COMPARE_DIR is your real stories folder. Use a copy: the run can write to the stories.");
        if (!Directory.Exists(dir)) throw new InvalidOperationException("ASB_COMPARE_DIR doesn't exist.");

        static bool IsInside(string path, string folder) =>
            (Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)) + Path.DirectorySeparatorChar)
            .StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Gives every section its vector, as V2 did before VR-T4.</summary>
    static async Task AddVectorsAsync(string storyDir, OrchestratorMethods orchestrator)
    {
        foreach (var file in Directory.GetFiles(Path.Combine(storyDir, "Chapters"), "Paragraph*.txt", SearchOption.AllDirectories))
        {
            if (StoryFormat.ParseParagraph(File.ReadAllText(file)) is not { } r || string.IsNullOrWhiteSpace(r.Content)) continue;
            var content = r.Content.Replace("|", "");
            StoryFormat.WriteAllText(file, StoryFormat.FormatParagraph(r.Location, r.Timeline, r.Characters, content, await orchestrator.GetVectorEmbedding(content, false)));
        }
    }

    public static async Task CompareAsync(string dir, IEmbeddingGenerator<string, Embedding<float>> generator)
    {
        var cases = ReadCases(dir);
        var log = new LogService(new MemoryAppDataStore()) { SaveDelay = TimeSpan.FromMinutes(10) };
        var orchestrator = new OrchestratorMethods(log, generator, new FakeChatClientProvider(new ScriptedChatClient()), new StubSettings());
        var service = new AIStoryBuildersService(new TestHost(dir), new CsvStoryLibraryStore(dir), new RecordingPersistence(), log, generator, orchestrator,
            new StoryGraphCache(), new GraphBuilder(), new AppMetadata { Version = StoryStorageConstants.StybldFormatVersion });

        // Check every case before anything is written or the model runs.
        var stories = await service.GetStorysAsync();
        var errors = new List<string>();
        var sections = new List<(Case Case, Story Story, Chapter Chapter, Paragraph Section)>();
        foreach (var c in cases)
        {
            var story = stories.FirstOrDefault(s => StoryTitle.SameTitle(s.Title, c.Title));
            var chapter = story is null ? null : service.GetChapters(story).FirstOrDefault(x => x.Sequence == c.Chapter);
            var section = chapter is null ? null : service.GetParagraphs(chapter).FirstOrDefault(p => p.Sequence == c.Section);
            if (story is null) errors.Add($"{c.Id}: no story '{c.Title}'.");
            else if (chapter is null) errors.Add($"{c.Id}: '{c.Title}' has no chapter {c.Chapter}.");
            else if (section is null) errors.Add($"{c.Id}: chapter {c.Chapter} has no section {c.Section}.");
            else if (!c.Empty && string.IsNullOrWhiteSpace(section.ParagraphContent)) errors.Add($"{c.Id}: the section has no text, so Start must be 'empty'.");
            else sections.Add((c, story, chapter, section));
        }
        Throw(errors);

        // The old picker can't see a section without a vector.
        foreach (var story in sections.Select(s => s.Story).Distinct())
        {
            var missing = service.GetChapters(story).Any(chapter =>
                service.GetParagraphs(chapter).Count(p => !string.IsNullOrWhiteSpace(p.ParagraphContent)) > service.GetAllParagraphVectorsForChapter(chapter).Count(v => !string.IsNullOrWhiteSpace(v.Content)));
            if (missing) await AddVectorsAsync(Path.Combine(dir, story.Title), orchestrator);
        }

        var results = new List<Result>();
        foreach (var (c, _, chapter, section) in sections)
        {
            if (c.Empty) section.ParagraphContent = "";
            var prompt = new AIPrompt { AIPromptText = c.Prompt };
            var old = await service.GetRelatedParagraphs(chapter, section, prompt);
            var @new = await service.PickRelatedParagraphsAsync(chapter, section, prompt);
            results.Add(new Result(c, section,
                old.Select(p => new Pick(p.Paragraph.ParagraphContent, p.Score)).ToList(),
                @new.Select(p => new Pick(p.Paragraph.ParagraphContent, p.Score)).ToList()));
        }

        // The app goes on without passages when the picker fails. Here that would count against the new list.
        if (log.Lines.FirstOrDefault(l => l.Contains("PickRelatedParagraphsAsync failed")) is { } failure) throw new InvalidOperationException(failure);

        var answers = ReadAnswers(dir) ?? [];
        var judged = ReadRows(dir, "key.csv").Where(f => f.Length > 3).ToDictionary(f => f[0], f => f[3]);
        var stale = results.Where(r => !string.IsNullOrEmpty(answers.GetValueOrDefault(r.Case.Id)) && judged.GetValueOrDefault(r.Case.Id) != r.Lists).Select(r => r.Case.Id).ToList();
        if (stale.Count > 0)
            throw new InvalidOperationException($"The lists of {string.Join(", ", stale)} changed after they were judged. Delete answers.csv and judge again.");

        Write(dir, "report.md", Report(results));
        Write(dir, "key.csv", "Id|A|B|Lists|OldScores|NewScores\n" + string.Concat(results.Select(r =>
            $"{r.Case.Id}|{(r.NewIsA ? "new|old" : "old|new")}|{r.Lists}|{Scores(r.Old)}|{Scores(r.New)}\n")));
        foreach (var r in results) answers.TryAdd(r.Case.Id, "");
        Write(dir, "answers.csv", "Id|Better\n" + string.Concat(answers.Select(a => $"{a.Key}|{a.Value}\n")));

        static string Scores(List<Pick> picks) => string.Join(' ', picks.Select(p => p.Score.ToString("0.0000", CultureInfo.InvariantCulture)));
    }

    /// <summary>Writes result.md and returns the parts of the bar that aren't met. Null when there is nothing to judge yet.</summary>
    public static List<string>? Judge(string dir)
    {
        if (ReadAnswers(dir) is not { } answers) return null;
        var cases = ReadCases(dir).ToDictionary(c => c.Id);
        var key = ReadRows(dir, "key.csv");
        var noKey = cases.Keys.Except(key.Select(f => f[0])).ToList();
        if (noKey.Count > 0) throw new InvalidOperationException($"{string.Join(", ", noKey)}: not in key.csv. Run Compare_writes_a_blind_report again.");
        key = key.Where(f => cases.ContainsKey(f[0])).ToList();
        if (key.Any(f => string.IsNullOrEmpty(answers.GetValueOrDefault(f[0])))) return null;

        // 1 = the new list is better, 0 = the same, -1 = the old list is better.
        var votes = key.Select(f => (Case: cases[f[0]], Vote: answers[f[0]].ToLowerInvariant() switch
        {
            "same" => 0,
            "a" => f[1] == "new" ? 1 : -1,
            "b" => f[2] == "new" ? 1 : -1,
            var other => throw new InvalidOperationException($"{f[0]}: '{other}' in answers.csv must be A, B or same."),
        })).ToList();

        var problems = new List<string>();
        var rows = new StringBuilder();
        Group("All", _ => true, 80);
        Group("Empty", c => c.Empty, 80);
        Group("Stored", c => !c.Empty, null);
        Group("Facts", c => !c.Theme, null);
        Group("Theme", c => c.Theme, 50);

        if (votes.Count < 30) problems.Add($"There must be at least 30 cases; there are {votes.Count}.");
        if (votes.Count(v => v.Case.Empty) < 15) problems.Add("There must be at least 15 cases with Start 'empty'.");
        if (votes.Count(v => v.Case.Theme) < 10) problems.Add("There must be at least 10 cases with Kind 'theme'.");
        if (votes.Select(v => v.Case.Title.ToUpperInvariant()).Distinct().Count() < 3) problems.Add("The cases must come from at least 3 stories.");

        var (oldScores, newScores) = (ScoresOf(4), ScoresOf(5));
        var gap = Math.Abs(Median(oldScores) - Median(newScores));
        Write(dir, "result.md", $"""
            # Result: {(problems.Count == 0 ? "the bar is met" : "the bar is NOT met")}

            | Cases | Count | New better | Same | Old better | New better or the same |
            |---|---|---|---|---|---|
            {rows}
            {string.Concat(problems.Select(p => "- " + p + "\n"))}
            | Scores | Median | Lowest | Highest |
            |---|---|---|---|
            {ScoreRow("Old", oldScores)}
            {ScoreRow("New", newScores)}

            {(gap > 0.15 ? "The medians differ by more than 0.15: note it in the PR (R2)." : "The medians are within 0.15 of each other (R2).")}

            """);
        return problems;

        void Group(string name, Func<Case, bool> include, int? bar)
        {
            var group = votes.Where(v => include(v.Case)).Select(v => v.Vote).ToList();
            var good = group.Count(v => v >= 0);
            var share = group.Count == 0 ? 0 : 100.0 * good / group.Count;
            rows.Append(CultureInfo.InvariantCulture, $"| {name} | {group.Count} | {group.Count(v => v > 0)} | {group.Count(v => v == 0)} | {group.Count(v => v < 0)} | {share:0.#}% |\n");
            if (bar is { } percent && good * 100 < percent * group.Count)
                problems.Add(string.Create(CultureInfo.InvariantCulture, $"{name}: the new list is better or the same in {share:0.#}%, and the bar is {percent}%."));
        }

        List<double> ScoresOf(int column) => key.SelectMany(f => f[column].Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Select(s => double.Parse(s, CultureInfo.InvariantCulture)).Order().ToList();
        static double Median(List<double> sorted) => sorted.Count == 0 ? 0 : (sorted[(sorted.Count - 1) / 2] + sorted[sorted.Count / 2]) / 2;
        static string ScoreRow(string name, List<double> sorted) => string.Create(CultureInfo.InvariantCulture,
            $"| {name} | {Median(sorted):0.00} | {sorted.FirstOrDefault():0.00} | {sorted.LastOrDefault():0.00} |");
    }

    static string Report(List<Result> results)
    {
        var text = new StringBuilder("""
            # Which passages would help more?

            For each case, imagine writing the section. Decide which list of earlier passages, A or B, would help more, and
            write `A`, `B` or `same` after its id in `answers.csv`. Don't open `key.csv` until every case has an answer.


            """.ReplaceLineEndings("\n"));
        foreach (var r in results)
        {
            text.Append($"## {r.Case.Id}: {r.Case.Title}, chapter {r.Case.Chapter}, section {r.Case.Section}\n\n");
            text.Append($"- **Prompt:** {(r.Case.Prompt.Length == 0 ? "(none)" : r.Case.Prompt)}\n");
            text.Append($"- **Location:** {r.Section.Location.LocationName}\n- **Timeline:** {r.Section.Timeline.TimelineName}\n");
            text.Append($"- **Characters:** {string.Join(", ", r.Section.Characters.Select(c => c.CharacterName))}\n\n");
            if (!r.Case.Empty) text.Append("The section now:\n\n").Append(Quote(r.Section.ParagraphContent));
            Append("A", r.NewIsA ? r.New : r.Old);
            Append("B", r.NewIsA ? r.Old : r.New);
        }
        return text.ToString();

        void Append(string name, List<Pick> picks)
        {
            text.Append($"### {name}\n\n");
            if (picks.Count == 0) text.Append("(no passages)\n\n");
            for (var i = 0; i < picks.Count; i++) text.Append($"{name}{i + 1}\n\n").Append(Quote(picks[i].Text));
        }

        static string Quote(string content) => string.Concat(content.ReplaceLineEndings("\n").Split('\n').Select(line => "> " + line + "\n")) + "\n";
    }

    static List<Case> ReadCases(string dir)
    {
        if (!File.Exists(Path.Combine(dir, "cases.csv"))) throw new InvalidOperationException("cases.csv is missing.");
        var errors = new List<string>();
        var cases = new List<Case>();
        foreach (var f in ReadRows(dir, "cases.csv", 7))
        {
            if (f.Length < 7) { errors.Add($"{f[0]}: a case needs 7 fields: Id|Title|Chapter|Section|Start|Kind|Prompt."); continue; }
            var start = f[4].ToLowerInvariant();
            var kind = f[5].ToLowerInvariant();
            if (f[0].Length == 0) errors.Add("A case has no Id.");
            if (cases.Any(c => c.Id == f[0])) errors.Add($"{f[0]}: the Id is used twice.");
            if (!int.TryParse(f[2], out var chapter) || chapter < 2) errors.Add($"{f[0]}: Chapter must be 2 or later.");
            if (!int.TryParse(f[3], out var section)) errors.Add($"{f[0]}: Section must be a number.");
            if (start is not ("empty" or "stored")) errors.Add($"{f[0]}: Start must be 'empty' or 'stored'.");
            if (kind is not ("facts" or "theme")) errors.Add($"{f[0]}: Kind must be 'facts' or 'theme'.");
            if (start == "empty" && f[6].Length == 0) errors.Add($"{f[0]}: a case with Start 'empty' needs a prompt.");
            cases.Add(new Case(f[0], f[1], chapter, section, start == "empty", kind == "theme", f[6]));
        }
        if (cases.Count == 0 && errors.Count == 0) errors.Add("cases.csv has no cases.");
        Throw(errors);
        return cases;
    }

    /// <summary>Id → the answer as typed, or "". Null when there is no answers.csv.</summary>
    static Dictionary<string, string>? ReadAnswers(string dir) => File.Exists(Path.Combine(dir, "answers.csv"))
        ? ReadRows(dir, "answers.csv").ToDictionary(f => f[0], f => f.Length > 1 ? f[1] : "")
        : null;

    /// <summary>The trimmed fields of every line after the header. An extra '|' stays in the last field.</summary>
    static List<string[]> ReadRows(string dir, string file, int fields = int.MaxValue)
    {
        var path = Path.Combine(dir, file);
        return File.Exists(path)
            ? File.ReadAllLines(path).Skip(1).Where(l => !string.IsNullOrWhiteSpace(l)).Select(l => l.Split('|', fields, StringSplitOptions.TrimEntries)).ToList()
            : [];
    }

    static void Throw(List<string> errors)
    {
        if (errors.Count > 0) throw new InvalidOperationException(string.Join("\n", errors));
    }

    static void Write(string dir, string file, string text) => File.WriteAllText(Path.Combine(dir, file), text.ReplaceLineEndings("\n"), StoryFormat.Utf8NoBom);
}
