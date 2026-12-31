namespace AIStoryBuildersV2.Shared.Stories;

/// <summary>What the author is about to write (Docs/Vector-Removal-Plan.md §6.1).</summary>
/// <param name="Timeline">"" when the section has none.</param>
/// <param name="Characters">The characters tagged on the section.</param>
/// <param name="Location">The location tagged on the section.</param>
/// <param name="SectionText">The section's current text; may be "".</param>
/// <param name="Prompt">The author's prompt; may be "".</param>
/// <param name="KnownCharacters">Every character name in the story.</param>
/// <param name="KnownLocations">Every location name in the story.</param>
public sealed record RelatedQuery(
    int ChapterSequence,
    string Timeline,
    IReadOnlyCollection<string> Characters,
    string Location,
    string SectionText,
    string Prompt,
    IReadOnlyCollection<string> KnownCharacters,
    IReadOnlyCollection<string> KnownLocations);

/// <summary>A picked section. <paramref name="Paragraph"/> is the original object, with its real labels.</summary>
public sealed record RelatedPick(int ChapterSequence, Paragraph Paragraph, float Score);

/// <summary>
/// Picks the sections of earlier chapters that fit the section being written, by shared characters, location, timeline,
/// nearness and matching words (VR-D1). It reads no files and calls no AI.
/// </summary>
public static class RelatedParagraphPicker
{
    public const int MaxPicks = 10;
    public const float OtherTimelineFactor = 0.7f;
    public const float MinWordScore = 0.10f;
    public const float WordWeight = 0.45f, CharacterWeight = 0.25f, LocationWeight = 0.20f, NearnessWeight = 0.10f;

    /// <summary>Best first. Candidates at or after the query's chapter are ignored. Never throws for blank or null fields.</summary>
    public static IReadOnlyList<RelatedPick> Pick(RelatedQuery query, IReadOnlyList<(int ChapterSequence, Paragraph Paragraph)> candidates)
    {
        var promptWords = Words(query.Prompt);
        var sectionWords = Words(query.SectionText);
        var characters = QueryNames(query.Characters, query.KnownCharacters, query);
        var locations = QueryNames([query.Location], query.KnownLocations, query);
        if (promptWords.Count == 0 && sectionWords.Count == 0 && characters.Count == 0 && locations.Count == 0) return [];

        var earlier = candidates
            .Where(c => c.ChapterSequence < query.ChapterSequence && !string.IsNullOrWhiteSpace(c.Paragraph?.ParagraphContent))
            .Select(c => (c.ChapterSequence, c.Paragraph, Words: Words(c.Paragraph.ParagraphContent)))
            .ToList();

        // A word that few sections contain says more than one that most contain, so no list of common words is needed.
        var weights = promptWords.Union(sectionWords).ToDictionary(word => word, word =>
        {
            var containing = earlier.Count(c => c.Words.Contains(word));
            return Math.Log(1 + (earlier.Count - containing + 0.5) / (containing + 0.5));
        });
        var promptTerms = Terms(promptWords, weights);
        var sectionTerms = Terms(sectionWords, weights);
        var timeline = CleanName(query.Timeline);

        var picks = new List<RelatedPick>();
        foreach (var (chapter, paragraph, words) in earlier)
        {
            float? wordScore = promptTerms.Length + sectionTerms.Length == 0
                ? null
                : Math.Max(Coverage(promptTerms, words), Coverage(sectionTerms, words));
            float? characterScore = characters.Count == 0
                ? null
                : (float)CleanNames(paragraph.Characters?.Select(c => c?.CharacterName)).Count(characters.Contains) / characters.Count;
            float? locationScore = locations.Count == 0
                ? null
                : locations.Contains(CleanName(paragraph.Location?.LocationName)) ? 1f : 0f;

            // Nearness and timeline alone aren't enough.
            if (!(characterScore > 0 || locationScore > 0 || wordScore >= MinWordScore)) continue;

            var sameTimeline = string.Equals(timeline, CleanName(paragraph.Timeline?.TimelineName), StringComparison.OrdinalIgnoreCase);
            var score = Combine(wordScore, characterScore, locationScore, 1f / (query.ChapterSequence - chapter), sameTimeline);
            picks.Add(new RelatedPick(chapter, paragraph, score));
        }

        return picks
            .OrderByDescending(p => p.Score)
            .ThenByDescending(p => p.ChapterSequence)
            .ThenByDescending(p => p.Paragraph.Sequence)
            .DistinctBy(p => p.Paragraph.ParagraphContent)
            .Take(MaxPicks)
            .ToList();
    }

    /// <summary>The distinct words of a text in lower case. Words of one character are left out.</summary>
    internal static IReadOnlySet<string> Words(string? text)
    {
        var words = new HashSet<string>(StringComparer.Ordinal);
        var lower = (text ?? "").ToLowerInvariant();
        var start = 0;
        for (var i = 0; i <= lower.Length; i++)
        {
            if (i < lower.Length && char.IsLetterOrDigit(lower[i])) continue;
            if (i - start > 1) words.Add(lower[start..i]);
            start = i + 1;
        }
        return words;
    }

    /// <summary>The weighted score, 0 to 1. Null means that the query has no such signal, so its weight isn't counted.</summary>
    internal static float Combine(float? words, float? characters, float? location, float nearness, bool sameTimeline)
    {
        float sum = 0, total = 0;
        Add(words, WordWeight);
        Add(characters, CharacterWeight);
        Add(location, LocationWeight);
        Add(nearness, NearnessWeight);
        return sum / total * (sameTimeline ? 1f : OtherTimelineFactor);

        void Add(float? signal, float weight)
        {
            if (signal is not { } value) return;
            sum += value * weight;
            total += weight;
        }
    }

    /// <summary>Words with their weights, in a fixed order: hash order changes per run, and so would the last digits of a sum.</summary>
    static (string Word, double Weight)[] Terms(IReadOnlySet<string> words, Dictionary<string, double> weights) =>
        [.. words.Order(StringComparer.Ordinal).Select(word => (word, weights[word]))];

    /// <summary>The share of the terms, by weight, that the candidate contains.</summary>
    static float Coverage((string Word, double Weight)[] terms, IReadOnlySet<string> candidate)
    {
        double found = 0, all = 0;
        foreach (var (word, weight) in terms)
        {
            all += weight;
            if (candidate.Contains(word)) found += weight;
        }
        return all > 0 ? (float)(found / all) : 0f;
    }

    /// <summary>The tagged names, plus the known names that the prompt or the section text mentions.</summary>
    static HashSet<string> QueryNames(IEnumerable<string?>? tagged, IEnumerable<string?>? known, RelatedQuery query)
    {
        var names = CleanNames(tagged);
        names.UnionWith(CleanNames(known).Where(name => Mentions(query.Prompt, name) || Mentions(query.SectionText, name)));
        return names;
    }

    static HashSet<string> CleanNames(IEnumerable<string?>? names) =>
        (names ?? []).Select(CleanName).Where(name => name.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>Trimmed; "" for a blank name and for "Unknown", which manuscript import writes when it finds no name.</summary>
    static string CleanName(string? name)
    {
        var trimmed = (name ?? "").Trim();
        return trimmed.Equals("Unknown", StringComparison.OrdinalIgnoreCase) ? "" : trimmed;
    }

    /// <summary>Whether the text has the name as a whole word in the same case, so that a character called Will isn't found in "she will go".</summary>
    static bool Mentions(string? text, string name)
    {
        if (string.IsNullOrEmpty(text)) return false;
        for (var i = text.IndexOf(name, StringComparison.Ordinal); i >= 0; i = text.IndexOf(name, i + 1, StringComparison.Ordinal))
        {
            var end = i + name.Length;
            if ((i == 0 || !char.IsLetterOrDigit(text[i - 1])) && (end == text.Length || !char.IsLetterOrDigit(text[end]))) return true;
        }
        return false;
    }
}
