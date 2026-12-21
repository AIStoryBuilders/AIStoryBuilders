using System.Text.Json;
using AIStoryBuildersV2.Shared.AI;
using AIStoryBuildersV2.Shared.Graph;
using AIStoryBuildersV2.Shared.Hosting;
using AIStoryBuildersV2.Shared.Mcp;
using AIStoryBuildersV2.Shared.Media;
using AIStoryBuildersV2.Shared.Settings;
using AIStoryBuildersV2.Shared.Stories;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;

namespace AIStoryBuildersV2.Tests.Mcp;

sealed class NoMedia : IMediaSettingsService
{
    public Task<MediaCapabilities> GetCapabilitiesAsync() => Task.FromResult(MediaCapabilities.None);
    public Task<MediaSettingsView> GetAsync() => throw new NotSupportedException();
    public Task SaveChoiceAsync(MediaFeature feature, MediaFeatureChoice choice) => throw new NotSupportedException();
    public Task SaveKeyAsync(MediaProvider provider, string key) => throw new NotSupportedException();
    public Task<bool> CopyChatKeyAsync(MediaProvider provider) => throw new NotSupportedException();
    public Task ClearKeyAsync(MediaProvider provider) => throw new NotSupportedException();
    public Task<string?> CheckKeyAsync(MediaProvider provider, CancellationToken ct = default) => throw new NotSupportedException();
    public Task ReloadAsync() => Task.CompletedTask;
    public event Action? Changed { add { } remove { } }
}

/// <summary>The MCP tools against the fixture story (Docs/Development-And-Testing.md, MC §10).</summary>
public sealed class McpToolTests : IDisposable
{
    readonly ServiceFixture _f = new();
    readonly McpToolCatalog _catalog;
    readonly ServiceProvider _sp;
    readonly List<(string Title, StoryChangeKind Kind)> _changes = [];
    static string Title => FixtureFactory.Title;

    public McpToolTests()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_f.Service);
        services.AddSingleton(_f.Log);
        services.AddSingleton(_f.Orchestrator);
        services.AddSingleton(_f.GraphCache);
        services.AddSingleton<IHostCapabilities>(new TestHost(_f.Dir.Path));
        services.AddSingleton<IAppSettingsService>(new StubSettings());
        services.AddSingleton<IChatClientProvider>(new FakeChatClientProvider(_f.Chat));
        services.AddSingleton<IMediaSettingsService>(new NoMedia());
        services.AddSingleton<IGraphQueryService, GraphQueryService>();
        services.AddSingleton<TitleLocks>();
        services.AddSingleton(new EstimateLedger());
        services.AddSingleton<UiScope>();
        services.AddSingleton<McpToolCatalog>();
        _sp = services.BuildServiceProvider();
        _catalog = _sp.GetRequiredService<McpToolCatalog>();
        _f.Service.StoryChanged += (t, k) => _changes.Add((t, k));
    }

    public void Dispose() { _sp.Dispose(); _f.Dispose(); }

    async Task<JsonElement> Call(string tool, object? args = null)
    {
        var function = _catalog.Tools.Single(t => t.Function.Name == tool).Function;
        var dict = args is null ? [] : JsonSerializer.SerializeToElement(args).EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value);
        var result = await function.InvokeAsync(new AIFunctionArguments(dict));
        return result is JsonElement e ? e : JsonSerializer.SerializeToElement(result);
    }

    static string? Error(JsonElement e) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty("error", out var m) ? m.GetString() : null;

    [Fact]
    public void Every_tool_has_a_unique_name_and_a_description()
    {
        var names = _catalog.Tools.Select(t => t.Function.Name).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.All(_catalog.Tools, t => Assert.False(string.IsNullOrWhiteSpace(t.Function.Description)));
        Assert.Contains("media_create_all", names);
        Assert.All(_catalog.Tools.Where(t => t.Function.Name.StartsWith("delete_")), t => Assert.True(t.Destructive));
    }

    [Fact]
    public async Task Reads_return_the_fixture_story()
    {
        var stories = await Call("list_stories");
        Assert.Contains(stories.EnumerateArray(), s => s.GetProperty("title").GetString() == Title);
        var chapters = await Call("list_chapters", new { title = Title });
        Assert.True(chapters.GetArrayLength() >= 2);
        var section = await Call("get_section", new { title = Title, chapter = 1, section = 1 });
        Assert.False(string.IsNullOrEmpty(section.GetProperty("text").GetString()));
        var characters = await Call("list_characters", new { title = Title });
        Assert.Contains(characters.EnumerateArray(), c => c.GetProperty("name").GetString() == "Balt");
    }

    [Fact]
    public async Task An_unknown_story_is_an_error_not_an_exception()
    {
        var result = await Call("get_story", new { title = "No Such Story" });
        Assert.Contains("no story called", Error(result));
    }

    [Fact]
    public async Task Section_edits_write_and_announce_the_change()
    {
        var result = await Call("update_section", new { title = Title, chapter = 1, section = 1, text = "The ridge was quiet." });
        Assert.Null(Error(result));
        Assert.Equal("The ridge was quiet.", (await Call("get_section", new { title = Title, chapter = 1, section = 1 })).GetProperty("text").GetString());
        Assert.Contains((Title, StoryChangeKind.Sections), _changes);

        var before = (await Call("list_sections", new { title = Title, chapter = 1 })).GetArrayLength();
        await Call("add_section", new { title = Title, chapter = 1, text = "A new first line.", position = 1 });
        Assert.Equal(before + 1, (await Call("list_sections", new { title = Title, chapter = 1 })).GetArrayLength());
        Assert.Equal("A new first line.", (await Call("get_section", new { title = Title, chapter = 1, section = 1 })).GetProperty("text").GetString());
        await Call("delete_section", new { title = Title, chapter = 1, section = 1 });
        Assert.Equal("The ridge was quiet.", (await Call("get_section", new { title = Title, chapter = 1, section = 1 })).GetProperty("text").GetString());
    }

    [Fact]
    public async Task Chapters_can_be_added_and_deleted()
    {
        var count = (await Call("list_chapters", new { title = Title })).GetArrayLength();
        var added = await Call("add_chapter", new { title = Title, synopsis = "Later." });
        Assert.Equal(count + 1, added.GetProperty("chapter").GetInt32());
        await Call("delete_chapter", new { title = Title, chapter = count + 1 });
        Assert.Equal(count, (await Call("list_chapters", new { title = Title })).GetArrayLength());
    }

    [Fact]
    public async Task Entities_can_be_added_renamed_and_deleted()
    {
        await Call("add_character", new { title = Title, name = "Ona", facts = new[] { new { type = "Appearance", description = "Tall, with grey eyes." } } });
        Assert.Contains((await Call("list_characters", new { title = Title })).EnumerateArray(), c => c.GetProperty("name").GetString() == "Ona");
        Assert.Contains("already", Error(await Call("add_character", new { title = Title, name = "ona" })));
        await Call("rename_character", new { title = Title, name = "Ona", newName = "Onna" });
        await Call("delete_character", new { title = Title, name = "Onna" });
        Assert.DoesNotContain((await Call("list_characters", new { title = Title })).EnumerateArray(), c => c.GetProperty("name").GetString() is "Ona" or "Onna");

        await Call("add_location", new { title = Title, name = "Harbour", descriptions = new[] { new { description = "Grey water." } } });
        Assert.Contains((await Call("list_locations", new { title = Title })).EnumerateArray(), l => l.GetProperty("name").GetString() == "Harbour");
        await Call("add_timeline", new { title = Title, name = "Winter", start = "2020-01-01", stop = "2020-03-01" });
        Assert.Contains("before", Error(await Call("update_timeline", new { title = Title, name = "Winter", start = "2021-01-01" })));
    }

    [Fact]
    public async Task A_new_story_is_validated_and_created()
    {
        Assert.NotNull(Error(await Call("create_story", new { title = "" })));
        var made = await Call("create_story", new { title = "Fresh Start", chapters = 2 });
        Assert.Null(Error(made));
        Assert.Equal(2, (await Call("list_chapters", new { title = "Fresh Start" })).GetArrayLength());
        Assert.Contains("already exists", Error(await Call("create_story", new { title = "Fresh Start" })));
    }

    [Fact]
    public async Task Paid_tools_need_a_matching_fresh_estimate()
    {
        var args = new { title = Title, chapter = 1, section = 1 };
        var first = await Call("ai_story_beats", args);
        var id = first.GetProperty("estimateId").GetString();
        Assert.True(first.GetProperty("estimate").GetProperty("inputTokens").GetInt32() > 0);
        Assert.Empty(((ScriptedChatClient)_f.Chat).Requests);

        // Other arguments, or a made-up id, are refused.
        Assert.Contains("Get a new estimate", Error(await Call("ai_story_beats", new { title = Title, chapter = 1, section = 2, estimateId = id })));
        // The refusal used the id up.
        Assert.Contains("Get a new estimate", Error(await Call("ai_story_beats", new { title = Title, chapter = 1, section = 1, estimateId = id })));
        Assert.Contains("Get a new estimate", Error(await Call("ai_story_beats", new { title = Title, chapter = 1, section = 1, estimateId = "e-000000" })));
    }

    [Fact]
    public async Task Media_tools_need_the_window()
    {
        Assert.Equal(UiScope.NoWindow, Error(await Call("media_status")));
        Assert.Equal(UiScope.NoWindow, Error(await Call("media_estimate", new { title = Title, kind = "everything" })));
    }

    [Fact]
    public async Task Exports_go_to_the_fixed_folder_and_import_checks_the_file()
    {
        var path = (await Call("export_project", new { title = Title })).GetProperty("path").GetString()!;
        Assert.StartsWith(_catalog.ExportsFolder, path);
        Assert.True(File.Exists(path));
        Assert.Contains("full path", Error(await Call("import_project", new { path = "story.stybld" })));
        Assert.Contains("must end in", Error(await Call("import_project", new { path = Path.Combine(_f.Dir.Path, "x.exe") })));
    }

    [Fact]
    public async Task No_tool_result_contains_a_key()
    {
        const string key = "sk-test-0000000000000000000000";
        var summary = await Call("settings_summary");
        Assert.True(summary.GetProperty("apiKeyConfigured").GetBoolean());
        Assert.DoesNotContain(key, summary.GetRawText());
        Assert.DoesNotContain("apiKey\"", summary.GetRawText());
    }

    [Fact]
    public async Task A_deleted_story_is_exported_first()
    {
        await Call("create_story", new { title = "Short Lived" });
        var result = await Call("delete_story", new { title = "Short Lived" });
        Assert.True(File.Exists(result.GetProperty("backup").GetString()));
        Assert.Contains(("Short Lived", StoryChangeKind.Deleted), _changes);
        Assert.NotNull(Error(await Call("get_story", new { title = "Short Lived" })));
    }
}

public sealed class EstimateLedgerTests
{
    sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    static JsonElement Args(object o) => JsonSerializer.SerializeToElement(o);
    static readonly Dictionary<string, long> Counts = new() { ["images"] = 3 };

    [Fact]
    public void An_id_works_once_for_the_same_tool_and_arguments()
    {
        var ledger = new EstimateLedger();
        var id = ledger.Issue("media_create_all", Args(new { title = "A", chapter = 2 }), Counts);
        Assert.False(ledger.TryRedeem("media_create", Args(new { title = "A", chapter = 2 }), id, out _));
        id = ledger.Issue("media_create_all", Args(new { title = "A", chapter = 2 }), Counts);
        // Key order doesn't matter, and estimateId itself is ignored.
        Assert.True(ledger.TryRedeem("media_create_all", Args(new { chapter = 2, title = "A", estimateId = id }), id, out var counts));
        Assert.Equal(3, counts["images"]);
        Assert.False(ledger.TryRedeem("media_create_all", Args(new { title = "A", chapter = 2 }), id, out _));
    }

    [Fact]
    public void Changed_arguments_and_old_ids_are_refused()
    {
        var clock = new Clock();
        var ledger = new EstimateLedger(clock);
        var id = ledger.Issue("t", Args(new { title = "A" }), Counts);
        Assert.False(ledger.TryRedeem("t", Args(new { title = "B" }), id, out _));
        id = ledger.Issue("t", Args(new { title = "A" }), Counts);
        clock.Now += EstimateLedger.Lifetime + TimeSpan.FromSeconds(1);
        Assert.False(ledger.TryRedeem("t", Args(new { title = "A" }), id, out _));
    }

    [Fact]
    public void A_higher_count_means_costs_changed()
    {
        Assert.True(EstimateLedger.Rose(Counts, new Dictionary<string, long> { ["images"] = 4 }));
        Assert.False(EstimateLedger.Rose(Counts, new Dictionary<string, long> { ["images"] = 2 }));
    }
}

public sealed class TitleLockTests
{
    [Fact]
    public async Task Edits_to_one_story_wait_for_each_other()
    {
        var locks = new TitleLocks { Wait = TimeSpan.FromMilliseconds(200) };
        var first = await locks.TakeAsync("A");
        // Another story isn't blocked.
        (await locks.TakeAsync("B")).Dispose();
        var ex = await Assert.ThrowsAsync<McpToolException>(() => locks.TakeAsync("a"));
        Assert.Equal("Story busy, try again.", ex.Message);
        var waiting = locks.TakeAsync("A");
        first.Dispose();
        (await waiting).Dispose();
    }
}

public sealed class McpSettingsTests
{
    sealed class Memory : IMcpSettingsStore
    {
        public McpSettings Saved = new();
        public Task<McpSettings> LoadAsync() => Task.FromResult(Saved);
        public Task SaveAsync(McpSettings s) { Saved = s; return Task.CompletedTask; }
    }

    [Fact]
    public async Task Off_by_default_and_the_port_is_checked()
    {
        var service = new McpSettingsService(new Memory());
        var s = await service.GetAsync();
        Assert.False(s.Enabled);
        Assert.Equal(47321, s.Port);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => service.SaveAsync(new(true, 80)));
        var changed = 0;
        service.Changed += () => changed++;
        await service.SaveAsync(new(true, 50000));
        Assert.Equal(1, changed);
        Assert.Equal(new McpSettings(true, 50000), await service.GetAsync());
    }
}
