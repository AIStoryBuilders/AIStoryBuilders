using System.Diagnostics;
using AIStoryBuildersV2.Shared.Media;

namespace AIStoryBuildersV2.Tests.Media;

public class MediaReconcilerTests
{
    const string A = "The storm came in from the open sea just after dusk.";
    const string B = "Mara climbed the narrow stairs of the lighthouse with a lamp.";
    const string C = "Near the far rocks she saw a dark shape in the kelp.";
    const string D = "He opened his eyes and asked her where the map was.";

    static MediaIndex Index(params ParagraphMedia[] entries) => new() { Title = "T", Paragraphs = [.. entries] };
    static List<CurrentParagraph> Chapter(int n, params string[] texts) => texts.Select((t, i) => new CurrentParagraph(n, i + 1, t)).ToList();
    static MediaIndex Three(out string a, out string b, out string c)
    {
        var index = Index(MediaSamples.Entry(1, 1, A), MediaSamples.Entry(1, 2, B), MediaSamples.Entry(1, 3, C));
        (a, b, c) = (index.Paragraphs[0].Key, index.Paragraphs[1].Key, index.Paragraphs[2].Key);
        return index;
    }

    [Fact]
    public void Nothing_changed()
    {
        var index = Three(out _, out _, out _);
        Assert.False(MediaReconciler.Reconcile(index, Chapter(1, A, B, C)).Changed);
    }

    [Fact]
    public void Insert_shifts_the_later_media()
    {
        var index = Three(out var a, out var b, out var c);
        MediaReconciler.Reconcile(index, Chapter(1, A, D, B, C));
        Assert.Equal(a, index.At(1, 1)!.Key);
        Assert.Null(index.At(1, 2));
        Assert.Equal(b, index.At(1, 3)!.Key);
        Assert.Equal(c, index.At(1, 4)!.Key);
    }

    [Fact]
    public void Delete_unplaces_only_the_deleted_one_and_it_returns_with_its_text()
    {
        var index = Three(out _, out var b, out var c);
        var result = MediaReconciler.Reconcile(index, Chapter(1, A, C));
        Assert.Equal(1, result.Unplaced);
        Assert.False(index.Paragraphs.Single(p => p.Key == b).Placed);
        Assert.Equal(c, index.At(1, 2)!.Key);

        MediaReconciler.Reconcile(index, Chapter(1, A, C, B));
        Assert.Equal(b, index.At(1, 3)!.Key);
    }

    [Fact]
    public void Swapped_paragraphs_keep_their_media()
    {
        var index = Three(out var a, out var b, out _);
        MediaReconciler.Reconcile(index, Chapter(1, B, A, C));
        Assert.Equal(b, index.At(1, 1)!.Key);
        Assert.Equal(a, index.At(1, 2)!.Key);
    }

    [Fact]
    public void Inserting_and_deleting_chapters_moves_media_with_the_text()
    {
        var index = Three(out var a, out _, out var c);
        MediaReconciler.Reconcile(index, [.. Chapter(1, D), .. Chapter(2, A, B, C)]);
        Assert.Equal(a, index.At(2, 1)!.Key);
        MediaReconciler.Reconcile(index, Chapter(1, A, B, C));
        Assert.Equal(c, index.At(1, 3)!.Key);
    }

    [Fact]
    public void A_small_edit_keeps_the_media_and_marks_the_text_changed()
    {
        var index = Three(out _, out var b, out _);
        index.Paragraphs[1].Prompt = new() { Text = "p", TextHash = index.Paragraphs[1].TextHash };
        var result = MediaReconciler.Reconcile(index, Chapter(1, A, "Mara slowly climbed the narrow stairs of the old lighthouse with a lamp.", C));
        Assert.Equal(1, result.Edited);
        Assert.Equal(b, index.At(1, 2)!.Key);
        Assert.True(index.At(1, 2)!.TextChanged);
    }

    [Fact]
    public void A_full_rewrite_unplaces_the_media()
    {
        var index = Three(out _, out var b, out _);
        MediaReconciler.Reconcile(index, Chapter(1, A, "Gulls quarrelled over breadcrumbs outside an empty bakery.", C));
        Assert.Null(index.At(1, 2));
        Assert.False(index.Paragraphs.Single(p => p.Key == b).Placed);
    }

    [Fact]
    public void Repeated_lines_stay_in_order()
    {
        var index = Index(MediaSamples.Entry(1, 1, "Yes."), MediaSamples.Entry(1, 2, A), MediaSamples.Entry(1, 3, "Yes."));
        var (first, last) = (index.Paragraphs[0].Key, index.Paragraphs[2].Key);
        MediaReconciler.Reconcile(index, Chapter(1, "Yes.", D, A, "Yes."));
        Assert.Equal(first, index.At(1, 1)!.Key);
        Assert.Equal(last, index.At(1, 4)!.Key);
    }

    [Fact]
    public void Media_on_one_of_two_equal_lines_does_not_jump_to_the_other()
    {
        var index = Index(MediaSamples.Entry(1, 2, "Yes."));
        var key = index.Paragraphs[0].Key;
        MediaReconciler.Reconcile(index, Chapter(1, "Yes.", "Yes.", A));
        Assert.Equal(key, index.At(1, 2)!.Key);
    }

    [Fact]
    public void An_entry_without_media_is_dropped_with_its_paragraph()
    {
        var index = Index(MediaSamples.Entry(1, 1, A, withImage: false));
        MediaReconciler.Reconcile(index, Chapter(1, D));
        Assert.Empty(index.Paragraphs);
    }

    [Fact]
    public void Empty_paragraphs_are_ignored()
    {
        var index = Three(out _, out var b, out _);
        MediaReconciler.Reconcile(index, Chapter(1, A, "", B, C));
        Assert.Equal(b, index.At(1, 3)!.Key);
    }

    [Fact]
    public void A_novel_is_matched_in_under_a_second()
    {
        string Text(int i) => $"Paragraph number {i} tells of day {i * 7} and the {i * 31 % 997} ships that passed the light.";
        var index = Index([.. Enumerable.Range(1, 3000).Select(i => MediaSamples.Entry(1 + i / 100, i % 100, Text(i)))]);
        var now = Enumerable.Range(1, 3000).Select(i => new CurrentParagraph(1 + i / 100, i % 100, Text(i))).ToList();
        now.Insert(1500, new(16, -1, "Something new happened in the middle."));
        var clock = Stopwatch.StartNew();
        var result = MediaReconciler.Reconcile(index, now);
        Assert.Equal(0, result.Unplaced);
        Assert.True(clock.ElapsedMilliseconds < 1000, $"{clock.ElapsedMilliseconds} ms");
    }
}
