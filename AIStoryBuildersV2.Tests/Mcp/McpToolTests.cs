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
public sealed partial class McpToolTests : IDisposable
{
    readonly ServiceFixture _f = new();
    readonly McpToolCatalog _catalog;
    readonly ServiceProvider _sp;
    readonly List<(string Title, StoryChangeKind Kind)> _changes = [];
    // The other tests aren't about asking first (see AgentAccessTests.cs).
    readonly MemoryMcpSettings _store = new() { Saved = new(true, ConfirmPaid: false, ConfirmDestructive: false) };
    readonly FakePrompt _prompt = new();
    readonly StubProbe _probe = new();
    readonly SwitchableSettings _settings = new();
    static string Title => FixtureFactory.Title;

    public McpToolTests()
    {
        var services = new ServiceCollection();
        services.AddSingleton(_f.Service);
        services.AddSingleton(_f.Log);
        services.AddSingleton(_f.Orchestrator);
        // The last two are only for "Search knowledgebase", which no test here turns on.
        services.AddSingleton(new ParagraphAiHelper(_f.Service, _f.Orchestrator, null!, null!));
        services.AddSingleton(_f.GraphCache);
        services.AddSingleton<IHostCapabilities>(new TestHost(_f.Dir.Path));
        services.AddSingleton<IAppSettingsService>(_settings);
        services.AddSingleton<IChatClientProvider>(new FakeChatClientProvider(_f.Chat));
        services.AddSingleton<IMediaSettingsService>(new NoMedia());
        services.AddSingleton<IGraphQueryService, GraphQueryService>();
        services.AddSingleton<IGraphMutationService>(new GraphMutationService(_f.Service, new GraphBuilder(), _f.GraphCache));
        services.AddSingleton<TitleLocks>();
        services.AddSingleton(new EstimateLedger());
        services.AddSingleton<UiScope>();
        services.AddSingleton<IMcpSettingsStore>(_store);
        services.AddSingleton<McpSettingsService>();
        services.AddSingleton<AgentGate>();
        services.AddSingleton<AgentToolBridge>();
        services.AddSingleton<IAgentPrompt>(_prompt);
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
    public void Every_delete_tool_tells_the_agent_to_confirm_with_the_user_once()
    {
        Assert.All(_catalog.Tools.Where(t => t.Destructive), t =>
            Assert.Single(System.Text.RegularExpressions.Regex.Matches(t.Function.Description, "Confirm with the user before calling\\.")));
        Assert.All(_catalog.Tools.Where(t => !t.Destructive), t => Assert.DoesNotContain("Confirm with the user", t.Function.Description));
    }

    [Fact]
    public void Every_app_feature_has_a_tool()
    {
        var names = _catalog.Tools.Select(t => t.Function.Name).ToHashSet();
        string[] wanted =
        [
            "get_fingerprint", "set_fingerprint", "remove_fingerprint", "reload_story", "ai_detect_character_attributes", "app_log",
            "character_appearances", "character_interactions", "chapter_characters", "location_usage", "location_timeline", "timeline_chapters", "entity_attributes", "graph_orphans",
            "kb_links", "kb_stats", "kb_unresolved_links", "kb_neighborhood", "kb_move_folder",
            "settings_list_models", "settings_set_model", "settings_test_connection", "settings_verify_model", "settings_remove_verified_model", "media_settings", "media_settings_set",
            "media_get_section", "media_set_prompt", "media_suggest_prompt", "media_set_style", "media_list_sheets", "media_set_sheet", "media_guess_sheets",
            "media_list_voices", "media_set_voice", "media_guess_voices", "media_set_speakers", "media_storage", "media_delete_output", "media_delete_unused",
            "media_list_unplaced", "media_reattach", "media_delete_unplaced", "media_export_package", "media_import_package",
        ];
        Assert.DoesNotContain(wanted, w => !names.Contains(w));
        Assert.All(_catalog.Tools.Where(t => t.Function.Name is "remove_fingerprint" or "media_delete_output" or "media_delete_unused" or "media_delete_unplaced"), t => Assert.True(t.Destructive));
        Assert.All(_catalog.Tools.Where(t => t.Function.Name is "ai_detect_character_attributes" or "media_suggest_prompt" or "media_guess_sheets" or "media_guess_voices"), t => Assert.True(t.Paid));
        var reload = _catalog.Tools.Single(t => t.Function.Name == "reload_story");
        Assert.False(reload.Paid);
        Assert.Equal(AgentToolGroups.Edit, reload.Group);
    }

    [Fact]
    public async Task New_graph_reads_work_on_the_fixture()
    {
        foreach (var (tool, args) in new (string, object)[]
        {
            ("character_appearances", new { title = Title, character = "Balt" }),
            ("character_interactions", new { title = Title, character = "Balt" }),
            ("chapter_characters", new { title = Title, chapter = 1 }),
            ("location_usage", new { title = Title, location = "Village" }),
            ("location_timeline", new { title = Title, location = "Village" }),
            ("timeline_chapters", new { title = Title, timeline = "Present Day" }),
            ("entity_attributes", new { title = Title, kind = "character", name = "Balt" }),
            ("graph_orphans", new { title = Title }),
            ("get_fingerprint", new { title = Title }),
            ("app_log", new { lines = 5 }),
        })
        {
            var r = await Call(tool, args);
            Assert.True(Error(r) is null, $"{tool}: {Error(r)}");
        }
        Assert.Contains((await Call("character_appearances", new { title = Title, character = "Balt" })).EnumerateArray(), _ => true);
    }

    [Fact]
    public async Task Fingerprint_rejects_a_bad_file_and_can_be_removed()
    {
        Directory.CreateDirectory(_catalog.ImportsFolder);
        var path = Path.Combine(_catalog.ImportsFolder, "style-" + Guid.NewGuid().ToString("N") + ".json");
        await File.WriteAllTextAsync(path, "not json");
        try { Assert.DoesNotContain("folder", Error(await Call("set_fingerprint", new { title = Title, path }))); }
        finally { File.Delete(path); }
        Assert.Null(Error(await Call("remove_fingerprint", new { title = Title })));
    }

    [Fact]
    public async Task Reload_story_runs_on_the_first_call()
    {
        var reload = await Call("reload_story", new { title = Title });
        Assert.True(reload.GetProperty("reloaded").GetBoolean());
        Assert.Contains("Step 2/5: Saving sections…", reload.GetProperty("steps").EnumerateArray().Select(s => s.GetString()));
        Assert.Single(_changes);
    }

    [Fact]
    public async Task Attribute_detection_only_estimates_without_an_id()
    {
        var detect = await Call("ai_detect_character_attributes", new { title = Title, chapter = 1, section = 1 });
        Assert.StartsWith("e-", detect.GetProperty("estimateId").GetString());
        Assert.Empty(_changes);
    }

    [Fact]
    public async Task Media_tab_tools_need_the_window()
    {
        foreach (var (tool, args) in new (string, object)[]
        {
            ("media_get_section", new { title = Title, chapter = 1, section = 1 }),
            ("media_set_style", new { title = Title, style = "Cartoon" }),
            ("media_list_sheets", new { title = Title }),
            ("media_list_voices", new { title = Title }),
            ("media_storage", new { title = Title }),
            ("media_list_unplaced", new { title = Title }),
        })
            Assert.Equal(UiScope.NoWindow, Error(await Call(tool, args)));
        Assert.Contains("style is", Error(await Call("media_set_style", new { title = Title, style = "Oil" })));
        Assert.Contains("not a character", Error(await Call("media_set_speakers", new { title = Title, chapter = 1, section = 1, speakers = new Dictionary<string, string> { ["1"] = "Nobody" } })));
    }

    [Fact]
    public async Task Settings_tools_never_take_or_show_keys()
    {
        Assert.Contains("feature is", Error(await Call("media_settings_set", new { feature = "smell", provider = "off" })));
        foreach (var t in _catalog.Tools.Where(t => t.Function.Name.StartsWith("settings_") || t.Function.Name.StartsWith("media_settings")))
            Assert.DoesNotContain("key", t.Function.JsonSchema.GetRawText(), StringComparison.OrdinalIgnoreCase);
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
    public async Task Writing_a_section_sends_the_descriptions_of_its_location()
    {
        var chat = (ScriptedChatClient)_f.Chat;
        chat.EnqueueText("""{"paragraph_content":"Freya knelt in the heather."}""");
        const string prompt = "Freya looks around.";
        var id = (await Call("ai_write_section", new { title = Title, chapter = 2, section = 2, prompt })).GetProperty("estimateId").GetString();

        Assert.Null(Error(await Call("ai_write_section", new { title = Title, chapter = 2, section = 2, prompt, estimateId = id })));

        Assert.Contains("A windswept ridge above the fjord.", Assert.Single(chat.Requests).Last().Text);
        // The save still writes just the location's name.
        var saved = _f.Service.GetParagraphs(_f.Chapter(2)).Single(p => p.Sequence == 2);
        Assert.Equal("Freya knelt in the heather.", saved.ParagraphContent);
        Assert.Equal("Ridge", saved.Location.LocationName);
        Assert.Equal("Present Day", saved.Timeline.TimelineName);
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
        Assert.Contains("no such file", Error(await Call("import_project", new { path = Guid.NewGuid() + ".stybld" })));
        Assert.Contains("must end in", Error(await Call("import_project", new { path = "x.exe" })));
        // What an agent exported it can import again.
        await _f.Service.DeleteStoryAsync(Title);
        Assert.Null(Error(await Call("import_project", new { path })));
        Assert.Null(Error(await Call("get_story", new { title = Title })));
    }

    [Theory]
    [InlineData(@"\\attacker.invalid\share\x")]
    [InlineData("//attacker.invalid/share/x")]
    [InlineData(@"\\attacker.invalid@SSL\DavWWWRoot\x")]
    [InlineData(@"\\?\C:\x")]
    [InlineData(@"\\.\pipe\x")]
    [InlineData(@"C:\Windows\x")]
    [InlineData(@"..\AIStoryBuildersImportsX\x")]
    [InlineData(@"..\x")]
    public async Task Agents_import_only_from_the_imports_and_exports_folders(string path)
    {
        OpenWindow();
        foreach (var (tool, extension) in new[] { ("import_project", ".stybld"), ("import_manuscript", ".md"), ("set_fingerprint", ".json"), ("media_import_package", ".stybldmedia") })
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Assert.Contains("only import files from one folder", Error(await Call(tool, tool == "set_fingerprint" ? new { title = Title, path = path + extension } : new { path = path + extension })));
            Assert.True(clock.Elapsed < TimeSpan.FromSeconds(2), "The path was looked up.");   // a network lookup takes far longer
        }
    }

    [Fact]
    public async Task A_link_out_of_the_imports_folder_is_refused()
    {
        var outside = Directory.CreateDirectory(Path.Combine(_f.Dir.Path, "outside")).FullName;
        await File.WriteAllTextAsync(Path.Combine(outside, "private.md"), "Private.");
        Directory.CreateDirectory(_catalog.ImportsFolder);
        var link = Path.Combine(_catalog.ImportsFolder, "link-" + Guid.NewGuid().ToString("N"));
        // A junction needs no special rights, unlike a symbolic link.
        using (var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{outside}\"") { CreateNoWindow = true })!) await p.WaitForExitAsync();
        try
        {
            Assert.True(File.Exists(Path.Combine(link, "private.md")));
            Assert.Contains("Links can't be imported", Error(await Call("import_manuscript", new { path = Path.Combine(link, "private.md") })));
        }
        finally { Directory.Delete(link); }
    }

    [Fact]
    public async Task A_manuscript_estimate_is_for_that_content()
    {
        Directory.CreateDirectory(_catalog.ImportsFolder);
        var path = Path.Combine(_catalog.ImportsFolder, "m-" + Guid.NewGuid().ToString("N")[..8] + ".md");
        try
        {
            await File.WriteAllTextAsync(path, "Chapter 1. One.");
            var first = await Call("import_manuscript", new { path = Path.GetFileName(path) });
            var id = first.GetProperty("estimateId").GetString();
            await File.WriteAllTextAsync(path, "Chapter 1. Two.");   // the same length
            Assert.Contains("Get a new estimate", Error(await Call("import_manuscript", new { path = Path.GetFileName(path), estimateId = id })));
        }
        finally { File.Delete(path); }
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
    [Fact]
    public async Task Off_by_default_and_the_port_is_checked()
    {
        var service = new McpSettingsService(new MemoryMcpSettings());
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
