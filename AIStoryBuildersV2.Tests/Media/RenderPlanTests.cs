using AIStoryBuildersV2.Shared.Media;

namespace AIStoryBuildersV2.Tests.Media;

public class RenderPlanTests
{
    static RenderSection S(int chapter, string? image, double? speech = null, string? clip = null) =>
        new(chapter, "Chapter " + chapter, "One two three four five six seven eight nine ten.", image, clip is null ? null : [clip], speech is null ? null : "a", speech);

    [Fact]
    public void Sections_last_as_long_as_their_speech_or_reading_time()
    {
        Assert.Equal(5.4, RenderPlanBuilder.SecondsFor("x", 5), 3);
        Assert.Equal(4, RenderPlanBuilder.SecondsFor("One two.", null));
        Assert.Equal(20, RenderPlanBuilder.SecondsFor(string.Join(' ', Enumerable.Repeat("word", 500)), null));
        Assert.Equal([3], RenderPlanBuilder.ClipParts("x", 1));
        Assert.Equal([10], RenderPlanBuilder.ClipParts("x", 9.6));
    }

    [Fact]
    public void A_section_longer_than_one_clip_gets_several_clips_that_cover_it()
    {
        Assert.Equal([8, 8, 8], RenderPlanBuilder.ClipParts("x", 22));
        Assert.Equal(MediaConstants.MaxClipParts, RenderPlanBuilder.ClipParts("x", 600).Count);
        var item = RenderPlanBuilder.Video([new(1, "Chapter 1", "x", "i", ["a", "b"], null, null)], "mp4").Items[0];
        Assert.Equal(["a", "b"], item.ClipUrls);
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
