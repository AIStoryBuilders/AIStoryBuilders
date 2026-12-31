using System.Text.RegularExpressions;
using AIStoryBuildersV2.Shared.Llm;
using AIStoryBuildersV2.Shared.Markdown;
using AIStoryBuildersV2.Shared.Media;
using AIStoryBuildersV2.Shared.Settings;

namespace AIStoryBuildersV2.Tests;

/// <summary>The "?" beside each key, and the links in the docs (Docs/Provider-Key-Help-Plan.md §10).</summary>
public class ProviderKeyHelpTests
{
    public static TheoryData<KeyHelpTopic> Topics => new(Enum.GetValues<KeyHelpTopic>());

    [Fact]
    public void Every_provider_has_a_topic_except_Fake()
    {
        Assert.All(Enum.GetValues<LlmProvider>(), p => Assert.Equal(p != LlmProvider.Fake, ProviderKeyHelp.TopicFor(p) is not null));
        Assert.All(Enum.GetValues<MediaProvider>(), p => Assert.Equal(p != MediaProvider.Fake, ProviderKeyHelp.TopicFor(p) is not null));
    }

    [Fact]
    public void Shared_providers_share_a_topic()
    {
        Assert.Equal(ProviderKeyHelp.TopicFor(LlmProvider.GoogleAI), ProviderKeyHelp.TopicFor(MediaProvider.GoogleAI));
        Assert.Equal(ProviderKeyHelp.TopicFor(LlmProvider.OpenAI), ProviderKeyHelp.TopicFor(MediaProvider.OpenAI));
    }

    [Theory, MemberData(nameof(Topics))]
    public void Every_topic_has_a_guide_section(KeyHelpTopic topic) => Assert.False(string.IsNullOrWhiteSpace(Section(topic)));

    [Theory, MemberData(nameof(Topics))]
    public void The_guide_links_to_the_same_page_as_the_app(KeyHelpTopic topic)
    {
        if (ProviderKeyHelp.Get(topic).PageUrl is { } url) Assert.Contains($"href=\"{url}\"", Section(topic));
    }

    [Theory, MemberData(nameof(Topics))]
    public void Sections_never_leave_the_page(KeyHelpTopic topic)
    {
        Assert.DoesNotContain("href=\"help", Section(topic));
        Assert.DoesNotContain("<img", Section(topic));
    }

    [Theory, MemberData(nameof(Topics))]
    public void Section_links_go_to_known_hosts(KeyHelpTopic topic)
    {
        var known = Enum.GetValues<KeyHelpTopic>().Select(t => ProviderKeyHelp.Get(t).PageUrl).OfType<string>().Select(u => new Uri(u).Host)
            .Concat(["help.openai.com", "learn.microsoft.com"]).ToHashSet();

        Assert.All(Regex.Matches(Section(topic), "href=\"([^\"]+)\"").Select(m => new Uri(m.Groups[1].Value)), u =>
        {
            Assert.Equal("https", u.Scheme);
            Assert.Contains(u.Host, known);
        });
    }

    [Theory]
    [InlineData("README.md")]
    [InlineData("Docs/User-Guide.md")]
    [InlineData("Docs/Development-And-Testing.md")]
    [InlineData("tools/QuickStartVideo/README.md")]
    public void Docs_have_no_outdated_key_pages(string file)
    {
        var text = Read(file);
        Assert.DoesNotContain("console.anthropic.com", text);
        Assert.DoesNotContain("aistudio.google.com/app/apikey", text);
    }

    [Fact]
    public void Docs_link_to_the_key_pages()
    {
        var readme = Read("README.md");
        Assert.All([KeyHelpTopic.GoogleAI, KeyHelpTopic.OpenAI, KeyHelpTopic.ElevenLabs], t => Assert.Contains($"]({ProviderKeyHelp.Get(t).PageUrl})", readme));
        Assert.Contains($"]({ProviderKeyHelp.Get(KeyHelpTopic.ElevenLabs).PageUrl})", Read("tools/QuickStartVideo/README.md"));
        Assert.Contains("](User-Guide.md#get-an-api-key)", Read("Docs/Development-And-Testing.md"));
    }

    static string Section(KeyHelpTopic topic) => HelpMarkdown.LoadSection(ProviderKeyHelp.Get(topic).HeadingId) ?? "";

    static string Read(string file)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, "Docs"))) dir = dir.Parent;
        Assert.NotNull(dir);
        return File.ReadAllText(Path.Combine(dir.FullName, file));
    }
}
