namespace AIStoryBuildersV2.Shared.Media;

/// <param name="Quote">The quote's number, from 1; null for narration.</param>
public sealed record SpokenPart(string Text, int? Quote);

/// <summary>
/// Cuts a paragraph into narration and quotes (Docs/Architecture.md, SM §5.6). Joining the parts gives back the exact text, so AI only
/// ever names a speaker and can't change the author's words (SM8).
/// </summary>
public static class DialogueSplitter
{
    public static List<SpokenPart> Split(string text)
    {
        var parts = new List<SpokenPart>();
        int start = 0, quotes = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var close = text[i] switch { '"' => '"', '“' => '”', '«' => '»', '„' => '“', _ => '\0' };
            if (close == '\0') continue;
            var end = text.IndexOf(close, i + 1);
            // Speech that runs on into the next paragraph has no closing mark here.
            if (end < 0) end = text.Length - 1;
            if (i > start) parts.Add(new(text[start..i], null));
            parts.Add(new(text[i..(end + 1)], ++quotes));
            start = end + 1;
            i = end;
        }
        if (start < text.Length) parts.Add(new(text[start..], null));
        return parts;
    }

    /// <summary>The paragraph with [[1]]…[[/1]] around each quote, for the speaker prompt.</summary>
    public static NumberedParagraph Number(string text)
    {
        var parts = Split(text);
        return new(string.Concat(parts.Select(p => p.Quote is { } n ? $"[[{n}]]{p.Text}[[/{n}]]" : p.Text)),
            parts.Where(p => p.Quote is not null).ToDictionary(p => p.Quote!.Value, p => p.Text));
    }

    /// <summary>Cuts text that is too long for one request, at the end of a sentence where there is one.</summary>
    public static IEnumerable<string> Chunk(string text, int max)
    {
        while (text.Length > max)
        {
            var cut = text.LastIndexOfAny(['.', '!', '?', '\n'], max - 1);
            if (cut < max / 4) cut = text.LastIndexOf(' ', max - 1);
            if (cut <= 0) cut = max - 1;
            yield return text[..(cut + 1)];
            text = text[(cut + 1)..];
        }
        if (text.Length > 0) yield return text;
    }
}

public sealed record NumberedParagraph(string Text, IReadOnlyDictionary<int, string> Quotes);
