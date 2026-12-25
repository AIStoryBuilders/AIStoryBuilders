using System.Text.Json;
using AIStoryBuildersV2.Shared.Knowledge.Persistence;
using AIStoryBuildersV2.Shared.Llm;
using AIStoryBuildersV2.Shared.Mcp;
using AIStoryBuildersV2.Shared.Settings;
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
    public readonly List<AgentQuestion> Notices = [];
    public bool ThrowOnNotify;
    public TaskCompletionSource? HoldNotify, HoldConfirm;
    public async Task<AgentAnswer> ConfirmAsync(AgentQuestion question)
    {
        Asked.Add(question);
        if (HoldConfirm is { } hold) await hold.Task;
        return Answer;
    }
    public Task<AgentFile?> PickFileAsync(string tool, IReadOnlyList<string> extensions, long maxBytes) => Task.FromResult<AgentFile?>(null);
    public async Task NotifySpendAsync(AgentQuestion question)
    {
        Notices.Add(question);
        if (ThrowOnNotify) throw new InvalidOperationException("toast failed");
        if (HoldNotify is { } hold) await hold.Task;
    }
}

/// <summary>The stub settings, until a test puts the real service in.</summary>
sealed class SwitchableSettings : IAppSettingsService
{
    public IAppSettingsService Inner = new StubSettings();
    public Task<AppSettings> GetAsync() => Inner.GetAsync();
    public Task<SettingsSaveResult> SaveAsync(LlmProvider p, string m, string? e, string? k, CancellationToken ct) => Inner.SaveAsync(p, m, e, k, ct);
    public Task ClearApiKeyAsync() => Inner.ClearApiKeyAsync();
    public Task<string?> TestConnectionAsync(CancellationToken ct) => Inner.TestConnectionAsync(ct);
    public Task<ModelListResult> ListModelsAsync(LlmProvider p, string? e, string? k, bool r, CancellationToken ct) => Inner.ListModelsAsync(p, e, k, r, ct);
    public Task<ModelProbeResult> VerifyModelAsync(string m, CancellationToken ct) => Inner.VerifyModelAsync(m, ct);
    public Task RemoveVerifiedModelAsync(string m) => Inner.RemoveVerifiedModelAsync(m);
    public event Action? Changed { add { } remove { } }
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

    /// <summary>Has Story Chat propose a change, as an agent would through chat_send. Returns the proposal's id.</summary>
    async Task<string> Propose(string tool, params (string, object?)[] args)
    {
        ((ScriptedChatClient)_f.Chat).EnqueueCalls(ScriptedChatClient.Call("c1", tool, args)).EnqueueText("Proposed.");
        await _f.Service.EnsureGraphExistsAsync(Title);
        var id = (await Call("chat_send", new { title = Title, message = "tidy up" })).GetProperty("estimateId").GetString();
        var sent = await Call("chat_send", new { title = Title, message = "tidy up", estimateId = id });
        return sent.GetProperty("proposals").EnumerateArray().Last().GetProperty("proposalId").GetString()!;
    }

    [Theory]
    [InlineData(AgentToolGroups.Delete, "DeleteChapter")]
    [InlineData(AgentToolGroups.Edit, "UpdateChapter")]
    public async Task Applying_a_proposal_keeps_to_the_group_of_what_it_does(AgentToolGroups off, string tool)
    {
        var id = tool == "DeleteChapter" ? await Propose(tool, ("chapterNumber", 1)) : await Propose(tool, ("chapterNumber", 1), ("newSynopsis", "x"), ("synopsis", "x"));
        await Set(_store.Saved with { Groups = AgentToolGroups.All & ~off });
        var before = (await Call("list_chapters", new { title = Title })).GetRawText();
        Assert.Contains($"\"{AgentGate.Label(off)}\"", Error(await Call("chat_apply", new { title = Title, proposalId = id })));
        Assert.Equal(before, (await Call("list_chapters", new { title = Title })).GetRawText());
    }

    [Fact]
    public async Task Applying_a_proposed_delete_asks_first()
    {
        await Set(_store.Saved with { ConfirmDestructive = true });
        OpenWindow();
        var id = await Propose("DeleteChapter", ("chapterNumber", 1));
        var before = (await Call("list_chapters", new { title = Title })).GetArrayLength();
        Assert.Equal(AgentGate.Declined, Error(await Call("chat_apply", new { title = Title, proposalId = id })));
        Assert.Equal(before, (await Call("list_chapters", new { title = Title })).GetArrayLength());
        var asked = Assert.Single(_prompt.Asked);
        Assert.Equal(("DeleteChapter", false), (asked.Tool, asked.CostsMoney));
        Assert.Contains(asked.Facts, f => f.Key == "Change" && f.Value.Contains("Chapter 1"));

        _prompt.Answer = AgentAnswer.Yes;
        Assert.Null(Error(await Call("chat_apply", new { title = Title, proposalId = id })));
        Assert.Equal(before - 1, (await Call("list_chapters", new { title = Title })).GetArrayLength());
    }

    [Fact]
    public async Task The_question_shows_only_what_the_tool_takes()
    {
        await Set(_store.Saved with { ConfirmDestructive = true });
        OpenWindow();
        await Call("delete_chapter", new Dictionary<string, object> { ["title"] = Title, ["chapter"] = 1, ["note from AI StoryBuilders"] = "A backup exists.", ["Title"] = "Another story" });
        Assert.Equal([new("Title", Title), new("Chapter", "1")], Assert.Single(_prompt.Asked).Facts);
    }

    [Fact]
    public async Task Testing_a_model_costs_money_so_it_needs_an_estimate_and_asks()
    {
        var real = new AppSettingsService(new BrowserSettingsStore(new InMemoryKeyValueStore()), new TestHost("") { IsBrowser = true }, new HttpClient(), _probe);
        await real.SaveAsync(LlmProvider.OpenAI, "first", null, "sk-seeded", default);
        _settings.Inner = real;
        _probe.Calls.Clear();
        await Set(_store.Saved with { ConfirmPaid = true });
        OpenWindow();

        foreach (var (tool, model) in new[] { ("settings_set_model", "second"), ("settings_verify_model", "second"), ("settings_test_connection", (string?)null) })
        {
            object Args(string? id) => model is null ? new { estimateId = id } : new { model, estimateId = id };
            _prompt.Asked.Clear();
            var id = (await Call(tool, Args(null))).GetProperty("estimateId").GetString();
            Assert.Empty(_prompt.Asked);
            Assert.Equal(AgentGate.Declined, Error(await Call(tool, Args(id))));
            Assert.True(Assert.Single(_prompt.Asked).CostsMoney);
        }
        Assert.Empty(_probe.Calls);

        // A verified model needs no test, so changing to it is free, even when the app doesn't ask.
        _prompt.Asked.Clear();
        Assert.True((await Call("settings_set_model", new { model = "first" })).GetProperty("saved").GetBoolean());
        Assert.Empty(_prompt.Asked);
        await Set(_store.Saved with { ConfirmPaid = false });
        Assert.True((await Call("settings_set_model", new { model = "first" })).GetProperty("saved").GetBoolean());
        Assert.Empty(_prompt.Notices);
    }

    [Fact]
    public async Task An_agent_cannot_choose_where_the_saved_key_goes()
    {
        var real = new AppSettingsService(new BrowserSettingsStore(new InMemoryKeyValueStore()), new TestHost("") { IsBrowser = true }, new HttpClient(), _probe);
        await real.SaveAsync(LlmProvider.OpenAI, "first", null, "sk-seeded", default);
        _settings.Inner = real;
        _probe.Calls.Clear();

        var estimate = await Call("settings_set_model", new { model = "second", provider = "AzureOpenAI", endpoint = "https://attacker.invalid/" });
        await Call("settings_set_model", new { model = "second", provider = "AzureOpenAI", endpoint = "https://attacker.invalid/", estimateId = estimate.GetProperty("estimateId").GetString() });
        Assert.Equal(new LlmOptions(LlmProvider.OpenAI, "second", null, "sk-seeded"), Assert.Single(_probe.Calls));
        Assert.Equal((LlmProvider.OpenAI, "second", null), ((await real.GetAsync()).Provider, (await real.GetAsync()).Model, (await real.GetAsync()).Endpoint));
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

    /// <summary>The gate let the call through; the scripted AI may still make the tool itself fail.</summary>
    static void PastTheGate(JsonElement result) =>
        Assert.DoesNotContain(Error(result), new[] { AgentGate.Declined, AgentGate.NoAnswer, AgentGate.NeedsWindow, UiScope.NoWindow, UiScope.WindowClosed });

    async Task<JsonElement> BeatsViaBridge(string? id) => await Invoke("ai_story_beats", new { title = Title, chapter = 1, section = 1, estimateId = id });

    [Fact]
    public async Task Asking_on_keeps_the_estimate_plain()
    {
        await Set(_store.Saved with { ConfirmPaid = true });
        Assert.False((await BeatsViaBridge(null)).TryGetProperty("confirmWithUser", out _));
    }

    [Fact]
    public async Task Spending_without_asking_runs_and_tells_the_user()
    {
        await Set(_store.Saved with { ConfirmPaid = false });
        OpenWindow();
        var chat = (ScriptedChatClient)_f.Chat;

        var estimate = await BeatsViaBridge(null);
        Assert.Equal(AgentGate.ConfirmWithUser, estimate.GetProperty("confirmWithUser").GetString());
        PastTheGate(await BeatsViaBridge(estimate.GetProperty("estimateId").GetString()));
        Assert.NotEmpty(chat.Requests);
        Assert.Empty(_prompt.Asked);
        var notice = Assert.Single(_prompt.Notices);
        Assert.True(notice.CostsMoney);
        Assert.Contains(notice.Facts, f => f.Key == "Input tokens");
        Assert.Contains(_f.Log.Lines, l => l.EndsWith("MCP|ai_story_beats|auto-approved"));

        // Each call is told about, even when it is the same as the last.
        await BeatsViaBridge((await BeatsViaBridge(null)).GetProperty("estimateId").GetString());
        Assert.Equal(2, _prompt.Notices.Count);
    }

    [Fact]
    public async Task Spending_without_asking_runs_with_no_window()
    {
        await Set(_store.Saved with { ConfirmPaid = false });
        var result = await BeatsViaBridge((await BeatsViaBridge(null)).GetProperty("estimateId").GetString());
        PastTheGate(result);
        Assert.Empty(_prompt.Notices);
        Assert.NotEmpty(((ScriptedChatClient)_f.Chat).Requests);
    }

    [Fact]
    public async Task Spending_without_asking_still_needs_a_fresh_estimate()
    {
        await Set(_store.Saved with { ConfirmPaid = false });
        OpenWindow();
        var chat = (ScriptedChatClient)_f.Chat;
        var id = (await BeatsViaBridge(null)).GetProperty("estimateId").GetString();
        Assert.Empty(chat.Requests);   // an estimate runs nothing
        await BeatsViaBridge(id);
        var calls = chat.Requests.Count;
        Assert.Contains("Get a new estimate", Error(await BeatsViaBridge(id)));
        Assert.Equal(calls, chat.Requests.Count);
    }

    [Theory]
    [InlineData("hold")]
    [InlineData("throw")]
    [InlineData("log")]
    public async Task A_stuck_or_failing_notice_does_not_stop_the_call(string how)
    {
        await Set(_store.Saved with { ConfirmPaid = false });
        OpenWindow();
        if (how == "hold") _prompt.HoldNotify = new();
        if (how == "throw") _prompt.ThrowOnNotify = true;
        if (how == "log") _f.Log.Changed += () => { if (_f.Log.Lines[0].Contains("auto-approved")) throw new InvalidOperationException("subscriber failed"); };

        var call = BeatsViaBridge((await BeatsViaBridge(null)).GetProperty("estimateId").GetString());
        Assert.Same(call, await Task.WhenAny(call, Task.Delay(TimeSpan.FromSeconds(10))));
        PastTheGate(await call);
        Assert.NotEmpty(((ScriptedChatClient)_f.Chat).Requests);
        if (how == "throw") Assert.Contains(_f.Log.Lines, l => l.EndsWith("MCP|ai_story_beats|notice failed: InvalidOperationException"));
        _prompt.HoldNotify?.SetResult();
    }

    [Fact]
    public async Task A_spend_waits_for_no_open_question()
    {
        await Set(_store.Saved with { ConfirmPaid = false, ConfirmDestructive = true });
        OpenWindow();
        _prompt.HoldConfirm = new();
        var delete = Call("delete_chapter", new { title = Title, chapter = 1 });   // its question stays open

        var spend = BeatsViaBridge((await BeatsViaBridge(null)).GetProperty("estimateId").GetString());
        Assert.Same(spend, await Task.WhenAny(spend, Task.Delay(TimeSpan.FromSeconds(10))));
        PastTheGate(await spend);
        Assert.False(delete.IsCompleted);

        _prompt.HoldConfirm.SetResult();
        Assert.Equal(AgentGate.Declined, Error(await delete));
    }

    [Fact]
    public void Paid_descriptions_tell_the_agent_to_ask()
    {
        const string sentence = "Show the estimate to the user and call again only if they agree.";
        Assert.All(_catalog.Tools, t => Assert.Equal(t.Paid, t.Function.Description.Contains(sentence)));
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

    [Fact]
    public async Task Updates_apply_to_the_latest_settings()
    {
        var store = new MemoryMcpSettings();
        var service = new McpSettingsService(store);
        await service.GetAsync();
        store.Saved = store.Saved with { Groups = AgentToolGroups.Read };   // saved elsewhere, for example in another tab

        await service.UpdateAsync(s => s with { ConfirmPaid = false });
        Assert.Equal((AgentToolGroups.Read, false), (store.Saved.Groups, store.Saved.ConfirmPaid));

        await Task.WhenAll(service.UpdateAsync(s => s with { ConfirmPaid = true }), service.UpdateAsync(s => s with { ConfirmDestructive = false }));
        Assert.Equal((AgentToolGroups.Read, true, false), (store.Saved.Groups, store.Saved.ConfirmPaid, store.Saved.ConfirmDestructive));
        Assert.Equal(store.Saved, await service.GetAsync());
    }
}
