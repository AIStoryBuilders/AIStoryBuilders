using System.Text.Json;
using AIStoryBuildersV2.Shared.Mcp;
using AIStoryBuildersV2.Shared.Stories;
using Microsoft.Extensions.DependencyInjection;

namespace AIStoryBuildersV2.Tests.Mcp;

sealed class MemoryMcpSettings : IMcpSettingsStore
{
    public McpSettings Saved = new();
    public Task<McpSettings> LoadAsync() => Task.FromResult(Saved);
    public Task SaveAsync(McpSettings s) { Saved = s; return Task.CompletedTask; }
}

sealed class FakePrompt : IAgentPrompt
{
    public AgentAnswer Answer = AgentAnswer.No;
    public readonly List<AgentQuestion> Asked = [];
    public Task<AgentAnswer> ConfirmAsync(AgentQuestion question) { Asked.Add(question); return Task.FromResult(Answer); }
    public Task<AgentFile?> PickFileAsync(string tool, IReadOnlyList<string> extensions, long maxBytes) => Task.FromResult<AgentFile?>(null);
}

/// <summary>The user's limits on agents, and the bridge the browser app uses (Docs/Development-And-Testing.md, WM §9).</summary>
public sealed partial class McpToolTests
{
    AgentToolBridge Bridge => _sp.GetRequiredService<AgentToolBridge>();
    Task Set(McpSettings s) => _sp.GetRequiredService<McpSettingsService>().SaveAsync(s);
    void OpenWindow() => _sp.GetRequiredService<UiScope>().Register(_sp, work => work());

    async Task<JsonElement> Invoke(string tool, object? args = null)
    {
        using var doc = JsonDocument.Parse(await Bridge.InvokeAsync(tool, args is null ? null : JsonSerializer.Serialize(args)));
        return doc.RootElement.Clone();
    }

    [Fact]
    public async Task The_bridge_lists_every_tool_with_its_schema_and_flags()
    {
        var list = await Bridge.ListAsync();
        Assert.Equal(_catalog.Tools.Select(t => t.Function.Name), list.Select(t => t.Name));
        Assert.All(list, t =>
        {
            var tool = _catalog.Tools.Single(x => x.Function.Name == t.Name);
            Assert.Equal(tool.Function.JsonSchema.GetRawText(), t.InputSchema.GetRawText());
            Assert.Equal((tool.ReadOnly, tool.Paid || tool.Destructive), (t.ReadOnly, t.Consequential));
            // WebMCP refuses other names and empty descriptions.
            Assert.Matches("^[A-Za-z0-9_.-]{1,128}$", t.Name);
            Assert.NotEmpty(t.Description);
        });
    }

    [Fact]
    public async Task The_bridge_gives_the_same_result_as_the_MCP_server()
    {
        Assert.Equal((await Call("get_story", new { title = Title })).GetRawText(), await Bridge.InvokeAsync("get_story", JsonSerializer.Serialize(new { title = Title })));
        Assert.StartsWith("e-", (await Invoke("ai_story_beats", new { title = Title, chapter = 1, section = 1 })).GetProperty("estimateId").GetString());
        Assert.Null(Error(await Invoke("update_chapter", new { title = Title, chapter = 1, synopsis = "Changed by an agent." })));
        Assert.Contains(_changes, c => c.Title == Title);
    }

    [Theory]
    [InlineData("nope", "{}", "no tool")]
    [InlineData("get_story", "[]", "JSON object")]
    [InlineData("get_story", "{", "doesn't match")]
    [InlineData("get_story", "{}", "doesn't match")]
    public async Task The_bridge_reports_bad_calls(string tool, string input, string expected)
    {
        using var doc = JsonDocument.Parse(await Bridge.InvokeAsync(tool, input));
        Assert.Contains(expected, Error(doc.RootElement));
    }

    [Fact]
    public async Task The_graph_shows_an_edit_made_before_it_was_first_loaded()
    {
        await _f.Service.EnsureGraphExistsAsync(Title);   // writes graph.json
        await Call("add_character", new { title = Title, name = "Newcomer" });
        _f.GraphCache.Remove(Title);                      // the app was closed and opened
        Assert.Contains("Newcomer", (await Call("graph_orphans", new { title = Title })).GetRawText());
    }

    [Fact]
    public async Task Nothing_runs_when_access_is_off()
    {
        await Set(_store.Saved with { Enabled = false });
        Assert.Contains("turned off", Error(await Invoke("list_stories")));
    }

    [Fact]
    public async Task Every_group_has_tools_and_a_name()
    {
        foreach (var group in Enum.GetValues<AgentToolGroups>().Where(g => g is not (AgentToolGroups.None or AgentToolGroups.All)))
        {
            Assert.NotEmpty(_catalog.ToolsIn(group));
            Assert.NotEqual(group.ToString(), group is AgentToolGroups.Settings or AgentToolGroups.Media or AgentToolGroups.Delete ? "" : AgentGate.Label(group));
        }
        Assert.All(_catalog.Tools, t => Assert.Equal(t.Destructive, t.Group == AgentToolGroups.Delete));
        // Reading only means just that.
        Assert.All(_catalog.ToolsIn(AgentToolGroups.Read), t => Assert.True(t.ReadOnly && !t.Paid));
        await Task.CompletedTask;
    }

    [Fact]
    public async Task A_group_that_is_off_is_not_listed_and_cannot_be_called()
    {
        await Set(_store.Saved with { Groups = AgentToolGroups.Read });
        Assert.DoesNotContain(await Bridge.ListAsync(), t => t.Name == "delete_story");
        Assert.Contains("\"Delete\"", Error(await Invoke("delete_story", new { title = Title })));
        // The MCP server calls the function itself, so the limit holds there too.
        Assert.Contains("\"Edit stories\"", Error(await Call("update_chapter", new { title = Title, chapter = 1, synopsis = "x" })));
        Assert.Null(Error(await Call("get_story", new { title = Title })));
    }

    [Fact]
    public async Task Deleting_asks_first_and_a_no_changes_nothing()
    {
        await Set(_store.Saved with { ConfirmDestructive = true });
        Assert.Equal(AgentGate.NeedsWindow, Error(await Call("delete_chapter", new { title = Title, chapter = 1 })));
        OpenWindow();
        var before = (await Call("list_chapters", new { title = Title })).GetArrayLength();
        Assert.Equal(AgentGate.Declined, Error(await Call("delete_chapter", new { title = Title, chapter = 1 })));
        _prompt.Answer = AgentAnswer.TimedOut;
        Assert.Equal(AgentGate.NoAnswer, Error(await Call("delete_chapter", new { title = Title, chapter = 1 })));
        Assert.Equal(before, (await Call("list_chapters", new { title = Title })).GetArrayLength());
        Assert.Contains(_prompt.Asked[0].Facts, f => f is { Key: "Title", Value: FixtureFactory.Title });

        _prompt.Answer = AgentAnswer.Yes;
        Assert.Null(Error(await Call("delete_chapter", new { title = Title, chapter = 1 })));
        Assert.Equal(before - 1, (await Call("list_chapters", new { title = Title })).GetArrayLength());
    }

    [Fact]
    public async Task Spending_asks_first_with_the_estimate()
    {
        await Set(_store.Saved with { ConfirmPaid = true });
        OpenWindow();
        var chat = (ScriptedChatClient)_f.Chat;
        async Task<JsonElement> Beats(string? id) => await Call("ai_story_beats", new { title = Title, chapter = 1, section = 1, estimateId = id });

        var id = (await Beats(null)).GetProperty("estimateId").GetString();
        Assert.Empty(_prompt.Asked);   // an estimate is free
        Assert.Equal(AgentGate.Declined, Error(await Beats(id)));
        Assert.Empty(chat.Requests);
        var asked = Assert.Single(_prompt.Asked);
        Assert.True(asked.CostsMoney);
        Assert.Contains(asked.Facts, f => f.Key == "Input tokens");
        // A no uses the estimate up: the agent can't ask over and over with it.
        Assert.Contains("Get a new estimate", Error(await Beats(id)));

        _prompt.Answer = AgentAnswer.Yes;
        await Beats((await Beats(null)).GetProperty("estimateId").GetString());
        Assert.NotEmpty(chat.Requests);
    }
}

public sealed class McpSettingsJsonTests
{
    [Fact]
    public void Settings_from_before_groups_get_the_safe_defaults()
    {
        Assert.Equal(new McpSettings(true, 50000), McpSettings.FromJson("""{"Enabled":true,"Port":50000}"""));
        Assert.True(new McpSettings() is { Enabled: false, Groups: AgentToolGroups.All, ConfirmPaid: true, ConfirmDestructive: true });
        Assert.Equal(new McpSettings(), McpSettings.FromJson("not json"));
        var s = new McpSettings(true, 50000, AgentToolGroups.Read | AgentToolGroups.Media, false, false);
        Assert.Equal(s, McpSettings.FromJson(s.ToJson()));
    }
}
