namespace AIStoryBuildersV2.Shared.Media;

public sealed record CurrentParagraph(int Chapter, int Sequence, string Text);
public sealed record ReconcileResult(int Moved, int Edited, int Unplaced, bool Changed);

/// <summary>
/// Matches stored media to the story's paragraphs by their text (Docs/Architecture.md, SM §5.3). A paragraph has no ID, only a file
/// number that shifts, and V1 or 4.0 can renumber files without this app knowing (SM4).
/// </summary>
public static class MediaReconciler
{
    const int MaxPairingCells = 250_000;

    /// <summary>Updates <paramref name="index"/> in place.</summary>
    public static ReconcileResult Reconcile(MediaIndex index, IReadOnlyList<CurrentParagraph> paragraphs)
    {
        var now = paragraphs.Where(p => MediaHash.Normalize(p.Text).Length > 0).OrderBy(p => p.Chapter).ThenBy(p => p.Sequence).ToList();
        var nowHash = now.Select(p => MediaHash.OfText(p.Text)).ToArray();
        var old = index.Paragraphs.Where(p => p.Placed).OrderBy(p => p.Chapter).ThenBy(p => p.Sequence).ToList();
        var match = new int[old.Count];
        Array.Fill(match, -1);

        // Step 2: unchanged text, in order. Text still at its stored place is matched first, so a repeated line keeps its own media.
        var place = now.Select((p, i) => (p, i)).ToDictionary(x => (x.p.Chapter, x.p.Sequence), x => x.i);
        var same = old.All(o => place.TryGetValue((o.Chapter, o.Sequence), out var i) && nowHash[i] == o.TextHash);
        if (same) for (var i = 0; i < old.Count; i++) match[i] = place[(old[i].Chapter, old[i].Sequence)];
        else Anchor(old.Select(o => o.TextHash).ToArray(), nowHash, 0, old.Count, 0, now.Count, match);
        var taken = new bool[now.Count];
        foreach (var m in match) if (m >= 0) taken[m] = true;

        // Step 3: unchanged text that moved, and unplaced media whose text came back.
        var free = Enumerable.Range(0, now.Count).Where(i => !taken[i]).GroupBy(i => nowHash[i]).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single());
        for (var i = 0; i < old.Count; i++)
        {
            if (match[i] >= 0 || !free.Remove(old[i].TextHash, out var at)) continue;
            match[i] = at;
            taken[at] = true;
        }
        var returned = new List<(ParagraphMedia Entry, int At)>();
        foreach (var lost in index.Paragraphs.Where(p => !p.Placed))
        {
            if (!free.Remove(lost.TextHash, out var at)) continue;
            returned.Add((lost, at));
            taken[at] = true;
        }

        // Step 4: edited text between two unchanged neighbours.
        var edited = 0;
        var fixedPoints = new List<(int Old, int New)> { (-1, -1) };
        for (var i = 0; i < old.Count; i++)
            if (match[i] > fixedPoints[^1].New) fixedPoints.Add((i, match[i]));
        fixedPoints.Add((old.Count, now.Count));
        for (var k = 1; k < fixedPoints.Count; k++)
        {
            var a = Range(fixedPoints[k - 1].Old + 1, fixedPoints[k].Old).Where(i => match[i] < 0).ToList();
            var b = Range(fixedPoints[k - 1].New + 1, fixedPoints[k].New).Where(i => !taken[i]).ToList();
            foreach (var (i, j) in Pair(a, b, old, now))
            {
                match[i] = j;
                taken[j] = true;
                edited++;
            }
        }

        int moved = 0, unplaced = 0;
        var changed = false;
        for (var i = 0; i < old.Count; i++)
        {
            var entry = old[i];
            if (match[i] < 0)
            {
                changed = true;
                // Step 5. An entry that holds nothing worth keeping is dropped.
                if (entry.HasAnything) { entry.Placed = false; unplaced++; }
                else index.Paragraphs.Remove(entry);
                continue;
            }
            if (Place(entry, now[match[i]], nowHash[match[i]], out var didMove)) changed = true;
            if (didMove) moved++;
        }
        foreach (var (entry, at) in returned)
        {
            entry.Placed = true;
            Place(entry, now[at], nowHash[at], out _);
            changed = true;
        }
        return new(moved, edited, unplaced, changed);
    }

    static bool Place(ParagraphMedia entry, CurrentParagraph p, string hash, out bool moved)
    {
        moved = entry.Chapter != p.Chapter || entry.Sequence != p.Sequence;
        if (!moved && entry.TextHash == hash) return false;
        (entry.Chapter, entry.Sequence, entry.TextHash, entry.SourceText) = (p.Chapter, p.Sequence, hash, p.Text);
        return true;
    }

    static IEnumerable<int> Range(int from, int to) => from < to ? Enumerable.Range(from, to - from) : [];

    /// <summary>
    /// Patience matching: equal ends first, then text that occurs once on both sides, then the gaps again. It keeps repeated
    /// lines such as "Yes." in order and stays fast for a whole novel.
    /// </summary>
    static void Anchor(string[] a, string[] b, int a0, int a1, int b0, int b1, int[] match)
    {
        while (a0 < a1 && b0 < b1 && a[a0] == b[b0]) match[a0++] = b0++;
        while (a0 < a1 && b0 < b1 && a[a1 - 1] == b[b1 - 1]) match[--a1] = --b1;
        if (a0 >= a1 || b0 >= b1) return;

        var inB = Enumerable.Range(b0, b1 - b0).GroupBy(i => b[i]).Where(g => g.Count() == 1).ToDictionary(g => g.Key, g => g.Single());
        var unique = Enumerable.Range(a0, a1 - a0).GroupBy(i => a[i]).Where(g => g.Count() == 1 && inB.ContainsKey(g.Key))
            .Select(g => (A: g.Single(), B: inB[g.Key])).OrderBy(x => x.A).ToList();
        var chain = LongestIncreasing(unique);
        if (chain.Count == 0) return;

        var (pa, pb) = (a0, b0);
        foreach (var (i, j) in chain)
        {
            match[i] = j;
            Anchor(a, b, pa, i, pb, j, match);
            (pa, pb) = (i + 1, j + 1);
        }
        Anchor(a, b, pa, a1, pb, b1, match);
    }

    static List<(int A, int B)> LongestIncreasing(List<(int A, int B)> items)
    {
        var tails = new List<int>();
        var previous = new int[items.Count];
        for (var i = 0; i < items.Count; i++)
        {
            int lo = 0, hi = tails.Count;
            while (lo < hi)
            {
                var mid = (lo + hi) / 2;
                if (items[tails[mid]].B < items[i].B) lo = mid + 1; else hi = mid;
            }
            previous[i] = lo > 0 ? tails[lo - 1] : -1;
            if (lo == tails.Count) tails.Add(i); else tails[lo] = i;
        }
        var result = new List<(int, int)>();
        for (var i = tails.Count > 0 ? tails[^1] : -1; i >= 0; i = previous[i]) result.Add(items[i]);
        result.Reverse();
        return result;
    }

    /// <summary>The order-preserving pairing with the highest total similarity, using only pairs that are similar enough.</summary>
    static List<(int Old, int New)> Pair(List<int> a, List<int> b, List<ParagraphMedia> old, List<CurrentParagraph> now)
    {
        if (a.Count == 0 || b.Count == 0 || (long)a.Count * b.Count > MaxPairingCells) return [];
        var wordsA = a.Select(i => Words(old[i].SourceText)).ToArray();
        var wordsB = b.Select(i => Words(now[i].Text)).ToArray();
        var best = new double[a.Count + 1, b.Count + 1];
        var sim = new double[a.Count, b.Count];
        for (var i = a.Count - 1; i >= 0; i--)
            for (var j = b.Count - 1; j >= 0; j--)
            {
                sim[i, j] = Similarity(wordsA[i], wordsB[j]);
                var skip = Math.Max(best[i + 1, j], best[i, j + 1]);
                best[i, j] = sim[i, j] >= MediaConstants.EditSimilarity ? Math.Max(skip, sim[i, j] + best[i + 1, j + 1]) : skip;
            }
        var pairs = new List<(int, int)>();
        for (int i = 0, j = 0; i < a.Count && j < b.Count;)
        {
            if (sim[i, j] >= MediaConstants.EditSimilarity && best[i, j] == sim[i, j] + best[i + 1, j + 1]) pairs.Add((a[i++], b[j++]));
            else if (best[i + 1, j] >= best[i, j + 1]) i++;
            else j++;
        }
        return pairs;
    }

    static HashSet<string> Words(string text) =>
        [.. text.ToLowerInvariant().Split([' ', '\r', '\n', '\t', '.', ',', ';', ':', '!', '?', '"', '“', '”', '(', ')', '—'], StringSplitOptions.RemoveEmptyEntries)];

    static double Similarity(HashSet<string> a, HashSet<string> b) =>
        a.Count + b.Count == 0 ? 0 : 2.0 * a.Count(b.Contains) / (a.Count + b.Count);
    internal static double Similarity(string a, string b) => Similarity(Words(a), Words(b));
}
