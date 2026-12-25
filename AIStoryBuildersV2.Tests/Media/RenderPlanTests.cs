using AIStoryBuildersV2.Shared.Media;

namespace AIStoryBuildersV2.Tests.Media;

public class RenderPlanTests
{
    static RenderSection S(int chapter, string? image, double? speech = null, string? clip = null) =>
        new(chapter, "Chapter " + chapter, "One two three four five six seven eight nine ten.", image, clip is null ? null : [new(clip, 0, 4)], speech is null ? null : "a", speech);

    [Fact]
    public void Sections_last_as_long_as_their_speech_or_reading_time()
    {
        Assert.Equal(5.4, RenderPlanBuilder.SecondsFor("x", 5), 3);
        Assert.Equal(4, RenderPlanBuilder.SecondsFor("One two.", null));
        Assert.Equal(20, RenderPlanBuilder.SecondsFor(string.Join(' ', Enumerable.Repeat("word", 500)), null));
    }

    [Fact]
    public void A_missing_clip_keeps_its_time_and_a_section_without_any_has_only_its_picture()
    {
        List<RenderClip> clips = [new("a", 0, 8), new(null, 8, 5), new("c", 13, 7)];
        Assert.Equal(clips, RenderPlanBuilder.Video([new(1, "Chapter 1", "x", "i", clips, null, null)], "mp4").Items[0].Clips);
        Assert.Null(RenderPlanBuilder.Video([new(1, "Chapter 1", "x", "i", [new(null, 0, 8)], null, null)], "mp4").Items[0].Clips);
    }

    [Fact]
    public void One_chapter_has_no_cards_and_several_have_one_each()
    {
        Assert.DoesNotContain(RenderPlanBuilder.Video([S(1, "i"), S(1, "j")], "mp4").Items, i => i.Card is not null);
        var items = RenderPlanBuilder.Video([S(1, "i"), S(2, "j")], "mp4").Items;
        Assert.Equal(["Chapter 1", null, "Chapter 2", null], items.Select(i => i.Card));
    }

    [Fact]
    public void A_missing_picture_holds_the_one_before_it_but_not_across_chapters()
    {
        var items = RenderPlanBuilder.Video([S(1, "i"), S(1, null), S(2, null)], "mp4").Items;
        Assert.Equal("i", items[2].ImageUrl);
        Assert.Null(items[4].ImageUrl);
        Assert.Equal("Chapter 2", items[4].Card);
    }

    [Fact]
    public void Containers_follow_what_the_device_can_encode()
    {
        Assert.Equal("mp4", new RenderSupport(true, true, true, true).VideoContainer);
        Assert.Equal("webm", new RenderSupport(true, false, true, true).VideoContainer);
        Assert.Null(new RenderSupport(true, false, false, false).VideoContainer);
        Assert.Equal("m4a", new RenderSupport(false, true, false, false).AudioContainer);
    }
}
