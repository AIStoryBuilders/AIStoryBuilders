using System.ComponentModel;
using AIStoryBuildersV2.Shared.AI;
using AIStoryBuildersV2.Shared.Fingerprint;
using AIStoryBuildersV2.Shared.Graph;
using AIStoryBuildersV2.Shared.Knowledge;
using AIStoryBuildersV2.Shared.KnowledgeAssist;
using AIStoryBuildersV2.Shared.Llm;
using AIStoryBuildersV2.Shared.Media;
using AIStoryBuildersV2.Shared.Models;
using AIStoryBuildersV2.Shared.Settings;
using AIStoryBuildersV2.Shared.Stories;
using Microsoft.Extensions.DependencyInjection;

namespace AIStoryBuildersV2.Shared.Mcp;

/// <summary>
/// The rest of the app's features as MCP tools, so MCP can do everything the window can: the writing style fingerprint,
/// Re-load Story, character attributes, more graph and knowledge base queries, settings without keys, and the Media
/// tab's single actions (prompts, sheets, voices, speakers, clean-up and media packages).
/// </summary>
public sealed partial class McpToolCatalog
{
    const string CharacterHelp = "The character's name";

    void MoreStoryTools(List<McpTool> list)
    {
        Read(list, "get_fingerprint", "The story's writing style fingerprint, if one was uploaded: its name, when, and whether it is valid.",
            ([Description(TitleHelp)] string title) => Run("get_fingerprint", async () =>
            {
                var f = await _svc.GetLexicalFingerprintAsync((await FindAsync(title)).Title);
                return new { status = f.Status.ToString(), name = f.Name, uploaded = f.UploadedUtc, error = f.Error, fingerprint = f.Fingerprint };
            }));

        Write(list, "set_fingerprint", "Uploads a writing style fingerprint (.json) from this computer. AI writing then follows it.",
            ([Description(TitleHelp)] string title, [Description("A .json fingerprint file." + PathHelp)] string? path = null) =>
            Edit("set_fingerprint", title, StoryChangeKind.Story, async story =>
            {
                var file = await ReadLocalAsync("set_fingerprint", path, [".json"], LexicalFingerprintDefaults.MaxFileBytes);
                var f = await _svc.SaveLexicalFingerprintAsync(story.Title, file.Bytes, file.Name);
                return f.Status == FingerprintStatus.Ok ? new { saved = true, name = f.Name } : throw new McpToolException(f.Error ?? "The file is not a valid fingerprint.");
            }));

        Write(list, "remove_fingerprint", "Removes the story's writing style fingerprint.", ([Description(TitleHelp)] string title) =>
            Edit("remove_fingerprint", title, StoryChangeKind.Story, async story => new { removed = await _svc.RemoveLexicalFingerprintAsync(story.Title) }), destructive: true);

        Paid(list, "reload_story", "Re-load Story, as on the Details tab: saves every file, makes the search vectors again and rebuilds the story graph.",
            ([Description(TitleHelp)] string title, [Description(EstimateHelp)] string? estimateId = null) => Run("reload_story", async () =>
            {
                var story = await FindAsync(title);
                var chars = _svc.GetChapters(story).Sum(c => (c.Synopsis ?? "").Length + _svc.GetParagraphs(c).Sum(p => (p.ParagraphContent ?? "").Length))
                            + _svc.GetCharacters(story).Sum(c => (c.CharacterBackground ?? []).Sum(b => (b.Description ?? "").Length));
                return await Priced("reload_story", new { title = story.Title }, estimateId, () =>
                    Task.FromResult<(object, IReadOnlyDictionary<string, long>)>((new { embeddingCharacters = chars, note = "Embedding calls only; no chat model is used." },
                        new Dictionary<string, long> { ["embeddingCharacters"] = chars })),
                    async () =>
                    {
                        var steps = new List<string>();
                        using (await _locks.TakeAsync(story.Title))
                            await _svc.ReloadStoryAsync(story, new SyncProgress<string>(steps.Add));
                        _svc.RaiseStoryChanged(story.Title, StoryChangeKind.Story);
                        return new { reloaded = true, steps };
                    });
            }));

        Paid(list, "ai_detect_character_attributes", "Autodetect Attributes, as in the section editor: AI finds the characters in a section and facts about them. Changes nothing; add what you want with add_character or update_character.",
            ([Description(TitleHelp)] string title, [Description(ChapterHelp)] int chapter, [Description(SectionHelp)] int section, [Description(EstimateHelp)] string? estimateId = null) =>
            Run("ai_detect_character_attributes", async () =>
            {
                var story = await FindAsync(title);
                var p = SectionOf(ChapterOf(story, chapter), section);
                var known = _svc.GetCharacters(story);
                return await Priced("ai_detect_character_attributes", new { title, chapter, section }, estimateId,
                    () => AiPrice((p.ParagraphContent ?? "").Length * 3 + known.Sum(c => (c.CharacterBackground ?? []).Sum(b => (b.Description ?? "").Length)), 3000, 3),
                    async () =>
                    {
                        await ModelAsync();
                        var orch = Get<OrchestratorMethods>();
                        var found = await orch.DetectCharacters(p);
                        var all = new List<SimpleCharacterSelector>();
                        var newOnes = found.Where(x => known.All(y => y.CharacterName != x.CharacterName)).ToList();
                        if (newOnes.Count > 0) all.AddRange(await orch.DetectCharacterAttributes(p, newOnes, "New Character") ?? []);
                        var existing = known.Where(x => found.Any(y => y.CharacterName == x.CharacterName)).ToList();
                        if (existing.Count > 0) all.AddRange(await orch.DetectCharacterAttributes(p, _svc.SimplifyCharacter(existing, p), "Existing Character") ?? []);
                        return new
                        {
                            characters = found.Select(c => c.CharacterName),
                            attributes = all.Select(s => s.CharacterValue.Split('|')).Where(x => x.Length >= 4)
                                .Select(x => new { character = x[0].Replace("[", "").Replace("]", ""), isNew = x[1] == "New Character", type = x[2], description = x[3] }),
                        };
                    });
            }));

        Read(list, "app_log", "The app's log, newest last. The log never holds keys.", ([Description("How many lines, 1 to 1000")] int lines = 100) =>
            Run("app_log", () => Task.FromResult<object?>(new { lines = _log.Lines.TakeLast(Math.Clamp(lines, 1, 1000)) })));
    }

    void MoreGraphTools(List<McpTool> list)
    {
        Read(list, "character_appearances", "Every section a character appears in.", ([Description(TitleHelp)] string title, [Description(CharacterHelp)] string character) =>
            Graph("character_appearances", title, q => q.GetCharacterAppearances(character)));
        Read(list, "character_interactions", "Who a character shares sections with, and how often.", ([Description(TitleHelp)] string title, [Description(CharacterHelp)] string character) =>
            Graph("character_interactions", title, q => q.GetCharacterInteractions(character)));
        Read(list, "chapter_characters", "The characters in a chapter.", ([Description(TitleHelp)] string title, [Description(ChapterHelp)] int chapter) => Run("chapter_characters", async () =>
        {
            var story = await FindAsync(title);
            var name = ChapterOf(story, chapter).ChapterName;
            await _svc.EnsureFreshGraphAsync(story.Title);
            using var _ = StoryGraphContext.Use(story.Title);
            return Get<IGraphQueryService>().GetChapterCharacters(name);
        }));
        Read(list, "location_usage", "Where and when a location is used.", ([Description(TitleHelp)] string title, string location) =>
            Graph("location_usage", title, q => q.GetLocationUsage(location)));
        Read(list, "location_timeline", "What happens at a location, in story order.", ([Description(TitleHelp)] string title, string location) =>
            Graph("location_timeline", title, q => q.GetLocationTimeline(location)));
        Read(list, "timeline_chapters", "The chapters a timeline runs through.", ([Description(TitleHelp)] string title, string timeline) =>
            Graph("timeline_chapters", title, q => q.GetTimelineChapters(timeline)));
        Read(list, "entity_attributes", "The facts the graph holds about one character, location or timeline.",
            ([Description(TitleHelp)] string title, [Description("character, location or timeline")] string kind, string name) =>
            Graph("entity_attributes", title, q => q.GetEntityAttributes(kind, name)));
        Read(list, "graph_orphans", "Characters, locations and timelines that no section uses.", ([Description(TitleHelp)] string title) =>
            Graph("graph_orphans", title, q => q.GetOrphanedNodes()));
    }

    void MoreKnowledgeTools(List<McpTool> list)
    {
        Read(list, "kb_links", "A knowledge base page's links and the pages that link to it.", ([Description(TitleHelp)] string title, [Description(PageHelp)] string path) =>
            Kb("kb_links", title, (t, ct) => t.GetLinksAsync(path, ct)));
        Read(list, "kb_stats", "How many pages and links the knowledge base has, and how many links point nowhere.", ([Description(TitleHelp)] string title) => Run("kb_stats", async () =>
            await (await OpenKbAsync((await FindAsync(title)).Title)).Graph.GetStatsAsync()));
        Read(list, "kb_unresolved_links", "Links in the knowledge base that point to pages that don't exist.", ([Description(TitleHelp)] string title) => Run("kb_unresolved_links", async () =>
            (await (await OpenKbAsync((await FindAsync(title)).Title)).Graph.GetUnresolvedLinksAsync())
                .Select(l => new { source = l.SourcePath, target = l.RawTarget, line = l.Line })));
        Read(list, "kb_neighborhood", "The pages linked to a page, up to three links away, as the knowledge graph view shows them.",
            ([Description(TitleHelp)] string title, [Description(PageHelp)] string path, [Description("1 to 3")] int depth = 1) => Run("kb_neighborhood", async () =>
            {
                var n = await (await OpenKbAsync((await FindAsync(title)).Title)).Graph.GetNeighborhoodAsync(path, depth);
                return new { pages = n.Pages, links = n.Links.Select(l => new { source = l.SourcePath, target = l.ResolvedPath ?? l.RawTarget }) };
            }));
        Write(list, "kb_move_folder", "Moves a knowledge base folder into another folder.", ([Description(TitleHelp)] string title, string path, [Description("The folder to move it into; \"\" is the root")] string destination) =>
            KbFolder("kb_move_folder", title, KbFolderEditKind.Move, path, destination));
    }

    static Task<(object, IReadOnlyDictionary<string, long>)> ProbePrice(string model) => Task.FromResult(TestPrice(model, 3, "One more call if the provider refuses a required tool call."));

    static (object, IReadOnlyDictionary<string, long>) TestPrice(string model, int calls, string? note) =>
        (new AiEstimate(model, 500 * calls, ProbeConstants.MaxOutputTokens * calls, calls, note), new Dictionary<string, long> { ["calls"] = calls });

    void SettingsTools(List<McpTool> list)
    {
        Read(list, "settings_list_models", "The models the AI provider offers, and which are verified.", ([Description("Ask the provider again instead of using the saved list")] bool refresh = false) =>
            Run("settings_list_models", async () =>
            {
                var settings = Get<IAppSettingsService>();
                var s = await settings.GetAsync();
                var r = await settings.ListModelsAsync(s.Provider, s.Endpoint, null, refresh, CancellationToken.None);
                return new { provider = s.Provider.ToString(), current = s.Model, models = r.Models, status = r.Status.ToString(), message = r.Message, verified = s.VerifiedModels.Select(v => v.Model) };
            }));

        Paid(list, "settings_set_model", "Changes the AI model. The provider, endpoint and key can only be changed in the app. A model already verified is free and set at once; another one gets a few short test calls first.",
            ([Description("The model's name")] string model, [Description(EstimateHelp)] string? estimateId = null) =>
            Run("settings_set_model", async () =>
            {
                var settings = Get<IAppSettingsService>();
                var s = await settings.GetAsync();
                var name = Clean(model);
                return s.VerifiedModels.Any(v => v.Model == name) ? await SaveAsync() : await Priced("settings_set_model", new { model = name }, estimateId, () => ProbePrice(name), SaveAsync);

                async Task<object?> SaveAsync()
                {
                    // An agent never chooses where the saved key goes (SEC-028).
                    var r = await settings.SaveAsync(s.Provider, name, s.Endpoint, null, CancellationToken.None);
                    return r.Saved ? new { saved = true, provider = s.Provider.ToString(), model = name } : throw new McpToolException(r.Error ?? r.Probe?.Message ?? "The model didn't pass its test.");
                }
            }));

        Paid(list, "settings_test_connection", "Sends one short message to the AI provider to check the key and model.", ([Description(EstimateHelp)] string? estimateId = null) => Run("settings_test_connection", async () =>
            await Priced("settings_test_connection", new { }, estimateId, async () => TestPrice((await Get<IAppSettingsService>().GetAsync()).Model, 1, null), async () =>
                await Get<IAppSettingsService>().TestConnectionAsync(CancellationToken.None) is { } error ? throw new McpToolException(error) : new { works = true })));

        Paid(list, "settings_verify_model", "Tests a model with a few short calls, as Verified models in Settings does, and adds it to the verified list if it passes.", (string model, [Description(EstimateHelp)] string? estimateId = null) =>
            Run("settings_verify_model", async () => await Priced("settings_verify_model", new { model = Clean(model) }, estimateId, () => ProbePrice(Clean(model)), async () =>
            {
                var r = await Get<IAppSettingsService>().VerifyModelAsync(Clean(model), CancellationToken.None);
                return new { passed = r.Passed, failedAt = r.FailedAt?.ToString(), message = r.Message, seconds = Math.Round(r.Elapsed.TotalSeconds, 1) };
            })));

        Write(list, "settings_remove_verified_model", "Takes a model off the verified list.", (string model) => Run("settings_remove_verified_model", async () =>
        {
            await Get<IAppSettingsService>().RemoveVerifiedModelAsync(model);
            return new { removed = model };
        }));

        Read(list, "media_settings", "Which provider and model each media feature uses, and which providers have a key. Never shows keys.", () => Run("media_settings", async () =>
        {
            var v = await Get<IMediaSettingsService>().GetAsync();
            object Of(MediaFeatureChoice c) => new { provider = c.Provider, model = c.Model };
            return new { images = Of(v.Image), speech = Of(v.Speech), motion = Of(v.Motion), lipSync = Of(v.Choice(MediaFeature.LipSync)), providersWithKeys = v.ConfiguredKeys.Select(k => k.ToString()) };
        }));

        Write(list, "media_settings_set", "Turns a media feature on or off, or changes its provider or model. Keys can only be entered in the app.",
            ([Description("images, speech, motion or lipsync (matches the mouths in motion clips to the voices; Windows app only)")] string feature, [Description("GoogleAI, OpenAI or ElevenLabs; \"off\" turns the feature off")] string provider, [Description("Leave out for the provider's default")] string? model = null) =>
            Run("media_settings_set", async () =>
            {
                var f = (feature ?? "").Trim().ToLowerInvariant() switch
                {
                    "images" or "image" => MediaFeature.Image,
                    "speech" or "audio" => MediaFeature.Speech,
                    "motion" or "video" => MediaFeature.Motion,
                    "lipsync" or "lip sync" or "lips" => MediaFeature.LipSync,
                    _ => throw new McpToolException("feature is images, speech, motion or lipsync."),
                };
                string? p = null;
                if (!string.Equals(provider?.Trim(), "off", StringComparison.OrdinalIgnoreCase))
                    p = Enum.TryParse<MediaProvider>(provider?.Trim(), true, out var mp) && mp != MediaProvider.Fake ? mp.ToString() : throw new McpToolException("provider is GoogleAI, OpenAI, ElevenLabs or off.");
                await Get<IMediaSettingsService>().SaveChoiceAsync(f, new(p, p is null || string.IsNullOrWhiteSpace(model) ? null : model.Trim()));
                var can = await Get<IMediaSettingsService>().GetCapabilitiesAsync();
                return new { saved = true, media = new { images = can.Images, speech = can.Speech, motion = can.Motion, lipSync = can.LipSync } };
            }));
    }

    void MoreMediaTools(List<McpTool> list)
    {
        Read(list, "media_get_section", "A section's media: its image prompt, which styles have an image, its narration and clips, and who speaks each quote.",
            ([Description(TitleHelp)] string title, [Description(ChapterHelp)] int chapter, [Description(SectionHelp)] int section) => Run("media_get_section", async () =>
            {
                var story = await FindAsync(title);
                SectionOf(ChapterOf(story, chapter), section);
                var index = await Index(story.Title);
                var e = index.At(chapter, section);
                return new
                {
                    activeStyle = StyleName(index.ActiveStyle),
                    prompt = e?.Prompt?.Text, promptBy = e?.Prompt?.Origin.ToString(),
                    images = e?.Images.Where(i => i.Value.AssetId is not null).Select(i => StyleName(i.Key)) ?? [],
                    clips = e?.Clips.Where(i => i.Value.AssetId is not null).Select(i => StyleName(i.Key)) ?? [],
                    narration = e?.Speech?.AssetId is not null, narrationSeconds = e?.Speech?.Seconds,
                    speakers = e?.Script?.Speakers,
                };
            }));

        Write(list, "media_set_prompt", "Sets the prompt a section's image is drawn from, as the section's media panel does.",
            ([Description(TitleHelp)] string title, [Description(ChapterHelp)] int chapter, [Description(SectionHelp)] int section, string prompt) => Run("media_set_prompt", async () =>
            {
                var story = await FindAsync(title);
                var text = SectionOf(ChapterOf(story, chapter), section).ParagraphContent ?? "";
                await Ui(sp => sp.GetRequiredService<MediaJobService>().SetPromptAsync(story.Title, chapter, section, text, Clean(prompt), MediaOrigin.User));
                return new { saved = true };
            }));

        Paid(list, "media_suggest_prompt", "Asks AI to write a section's image prompt and saves it. Makes no image.",
            ([Description(TitleHelp)] string title, [Description(ChapterHelp)] int chapter, [Description(SectionHelp)] int section, [Description(EstimateHelp)] string? estimateId = null) =>
            Run("media_suggest_prompt", async () =>
            {
                var story = await FindAsync(title);
                var p = SectionOf(ChapterOf(story, chapter), section);
                return await Priced("media_suggest_prompt", new { title, chapter, section }, estimateId, () => AiPrice((p.ParagraphContent ?? "").Length + 2000, 800, 1), async () =>
                {
                    var r = await Ui(sp => sp.GetRequiredService<MediaJobService>().SuggestPromptAsync(story.Title, chapter, section));
                    return new { prompt = r.Value, status = r.Status.ToString(), message = r.Message };
                });
            }));

        Write(list, "media_set_style", "Sets the story's image style: the one shown and used for new images.", ([Description(TitleHelp)] string title, [Description(StyleHelp)] string style) =>
            Run("media_set_style", async () =>
            {
                var story = await FindAsync(title);
                var s = ParseStyle(style);
                await Change(story.Title, i => i.ActiveStyle = s);
                return new { style = StyleName(s) };
            }));

        Read(list, "media_list_sheets", "The reference sheets: each character, place and time with its description and which styles have a picture.", ([Description(TitleHelp)] string title) =>
            Run("media_list_sheets", async () =>
            {
                var story = await FindAsync(title);
                var index = await Index(story.Title);
                return AllSheets(story).Select(k => (k, s: index.Sheet(k))).Select(x => new
                {
                    kind = x.k.Kind.ToString().ToLowerInvariant(), name = x.k.Name, description = x.s?.Description, describedBy = x.s?.Origin.ToString(),
                    pictures = x.s?.Images.Where(i => i.Value.AssetId is not null).Select(i => StyleName(i.Key)) ?? [],
                });
            }));

        Write(list, "media_set_sheet", "Sets the description a character's, place's or time's reference picture is drawn from.",
            ([Description(TitleHelp)] string title, [Description("character, location or timeline")] string kind, string name, string description) => Run("media_set_sheet", async () =>
            {
                var story = await FindAsync(title);
                var key = SheetKeyOf(story, kind, name);
                var text = Clean(description);
                if (text.Length > MediaConstants.MaxSheetDescriptionChars) text = text[..MediaConstants.MaxSheetDescriptionChars];
                await Change(story.Title, i =>
                {
                    if (i.Sheet(key) is not { } sheet) i.Sheets.Add(sheet = new() { Kind = key.Kind, Name = key.Name, Timeline = key.Timeline });
                    (sheet.Description, sheet.Origin) = (text, MediaOrigin.User);
                });
                return new { saved = true };
            }));

        Paid(list, "media_guess_sheets", "Asks AI to describe the characters, places and times that have no description yet (or one, if named). Makes no pictures.",
            ([Description(TitleHelp)] string title, [Description("character, location or timeline; leave out for all missing")] string? kind = null, string? name = null, [Description(EstimateHelp)] string? estimateId = null) =>
            Run("media_guess_sheets", async () =>
            {
                var story = await FindAsync(title);
                IReadOnlyList<SheetKey>? keys = string.IsNullOrWhiteSpace(name) ? null : [SheetKeyOf(story, kind ?? "", name)];
                var count = keys?.Count ?? AllSheets(story).Count;
                return await Priced("media_guess_sheets", new { title = story.Title, kind, name }, estimateId, () => AiPrice(4000 + 400 * count, 200 * count, 1), async () =>
                {
                    var r = await Ui(sp => sp.GetRequiredService<MediaJobService>().GuessSheetsAsync(story.Title, keys));
                    return new { described = r.Value, status = r.Status.ToString(), message = r.Message };
                });
            }));

        Read(list, "media_list_voices", "The speech provider's voices, and which voice reads for the narrator and each character.", ([Description(TitleHelp)] string title) =>
            Run("media_list_voices", async () =>
            {
                var story = await FindAsync(title);
                return await Ui(async sp =>
                {
                    var speech = await sp.GetRequiredService<IMediaClientProvider>().GetSpeechAsync() ?? throw new McpToolException("Speech is off. Turn it on in Settings.");
                    var voices = await speech.ListVoicesAsync(CancellationToken.None);
                    var index = await sp.GetRequiredService<MediaIndexService>().ReconcileAsync(new Story { Title = story.Title });
                    return (object)new
                    {
                        provider = speech.Provider,
                        cast = new[] { MediaTextAssistant.Narrator }.Concat(_svc.GetCharacters(story).Select(c => c.CharacterName))
                            .Select(n => new { speaker = n, voice = index.Voice(n == MediaTextAssistant.Narrator ? null : n, speech.Provider)?.Name }),
                        voices = voices.Select(v => new { voiceId = v.VoiceId, name = v.Name, gender = v.Gender, age = v.Age, accent = v.Accent, description = v.Description }),
                    };
                });
            }));

        Write(list, "media_set_voice", "Chooses the voice that reads for the narrator or a character.",
            ([Description(TitleHelp)] string title, [Description("\"Narrator\" or a character's name")] string speaker, [Description("A voiceId from media_list_voices; leave out to clear a character's voice")] string? voiceId = null) =>
            Run("media_set_voice", async () =>
            {
                var story = await FindAsync(title);
                var narrator = string.Equals(Clean(speaker), MediaTextAssistant.Narrator, StringComparison.OrdinalIgnoreCase);
                var name = narrator ? null : _svc.GetCharacters(story).FirstOrDefault(c => string.Equals(c.CharacterName, Clean(speaker), StringComparison.OrdinalIgnoreCase))?.CharacterName
                                             ?? throw new McpToolException($"\"{speaker}\" is not a character. Call list_characters.");
                return await Ui(async sp =>
                {
                    var speech = await sp.GetRequiredService<IMediaClientProvider>().GetSpeechAsync() ?? throw new McpToolException("Speech is off. Turn it on in Settings.");
                    VoiceChoice? choice = null;
                    if (!string.IsNullOrWhiteSpace(voiceId))
                    {
                        var v = (await speech.ListVoicesAsync(CancellationToken.None)).FirstOrDefault(x => x.VoiceId == voiceId.Trim()) ?? throw new McpToolException("There is no such voice. Call media_list_voices.");
                        choice = new(speech.Provider, v.VoiceId, v.Name, MediaOrigin.User);
                    }
                    else if (narrator) throw new McpToolException("The narrator needs a voice.");
                    await sp.GetRequiredService<MediaIndexService>().UpdateAsync(story.Title, i => i.SetVoice(name, speech.Provider, choice));
                    return (object)new { speaker = name ?? MediaTextAssistant.Narrator, voice = choice?.Name };
                });
            }));

        Paid(list, "media_guess_voices", "Asks AI to choose voices for the narrator and characters that have none.", ([Description(TitleHelp)] string title, [Description(EstimateHelp)] string? estimateId = null) =>
            Run("media_guess_voices", async () =>
            {
                var story = await FindAsync(title);
                var count = _svc.GetCharacters(story).Count + 1;
                return await Priced("media_guess_voices", new { title = story.Title }, estimateId, () => AiPrice(6000 + 300 * count, 100 * count, 1), async () =>
                {
                    var r = await Ui(sp => sp.GetRequiredService<MediaJobService>().GuessVoicesAsync(story.Title));
                    return new { chosen = r.Value, status = r.Status.ToString(), message = r.Message };
                });
            }));

        Write(list, "media_set_speakers", "Sets who speaks each quote in a section, for narration. Quotes are numbered from 1 in the order they appear; a quote left out is read by the narrator.",
            ([Description(TitleHelp)] string title, [Description(ChapterHelp)] int chapter, [Description(SectionHelp)] int section,
             [Description("Quote number to character name, for example {\"1\":\"Mara\",\"3\":\"Tom\"}")] Dictionary<int, string> speakers) => Run("media_set_speakers", async () =>
            {
                var story = await FindAsync(title);
                var text = SectionOf(ChapterOf(story, chapter), section).ParagraphContent ?? "";
                var names = _svc.GetCharacters(story).Select(c => c.CharacterName).ToHashSet(StringComparer.OrdinalIgnoreCase);
                if (speakers.Values.FirstOrDefault(n => !names.Contains(n) && !string.Equals(n, MediaTextAssistant.Narrator, StringComparison.OrdinalIgnoreCase)) is { } bad)
                    throw new McpToolException($"\"{bad}\" is not a character. Call list_characters.");
                await Change(story.Title, i => MediaJobService.EntryFor(i, chapter, section, text).Script = new()
                {
                    TextHash = MediaHash.OfText(text), Edited = true,
                    Speakers = speakers.Where(s => !string.Equals(s.Value, MediaTextAssistant.Narrator, StringComparison.OrdinalIgnoreCase)).ToDictionary(s => s.Key, s => s.Value),
                });
                return new { saved = true };
            }));

        Read(list, "media_storage", "How much space the story's media takes, and how much is unused (replaced images and recordings).", ([Description(TitleHelp)] string title) =>
            Run("media_storage", async () =>
            {
                var story = await FindAsync(title);
                return await Ui(async sp =>
                {
                    var all = await sp.GetRequiredService<IMediaStore>().ListAsync(story.Title);
                    var unused = await sp.GetRequiredService<MediaIndexService>().FindUnusedAsync(story.Title);
                    return (object)new { files = all.Count, bytes = all.Sum(f => f.Bytes), unusedFiles = unused.Count, unusedBytes = unused.Sum(f => f.Bytes) };
                });
            }));

        Write(list, "media_delete_output", "Deletes a finished audiobook or video. It can be made again for free.", ([Description(TitleHelp)] string title, [Description("The file name from media_list_outputs")] string file) =>
            Run("media_delete_output", async () =>
            {
                var story = await FindAsync(title);
                return await Ui(async sp =>
                {
                    var index = sp.GetRequiredService<MediaIndexService>();
                    var o = (await index.ReconcileAsync(new Story { Title = story.Title })).Outputs.FirstOrDefault(x => string.Equals(x.FileName, Clean(file), StringComparison.OrdinalIgnoreCase))
                            ?? throw new McpToolException("There is no such file. Call media_list_outputs.");
                    await sp.GetRequiredService<IMediaStore>().DeleteAsync(story.Title, o.File);
                    await index.UpdateAsync(story.Title, i => i.Outputs.RemoveAll(x => x.Id == o.Id));
                    return (object)new { deleted = o.FileName };
                });
            }), destructive: true);

        Write(list, "media_delete_unused", "Deletes images and recordings that were replaced. It can't be undone.", ([Description(TitleHelp)] string title) =>
            Run("media_delete_unused", async () =>
            {
                var story = await FindAsync(title);
                return await Ui(async sp =>
                {
                    var store = sp.GetRequiredService<IMediaStore>();
                    var unused = await sp.GetRequiredService<MediaIndexService>().FindUnusedAsync(story.Title);
                    foreach (var f in unused) await store.DeleteAsync(story.Title, f.File);
                    return (object)new { deletedFiles = unused.Count, freedBytes = unused.Sum(f => f.Bytes) };
                });
            }), destructive: true);

        Read(list, "media_list_unplaced", "Media whose section was moved or deleted, so it is no longer attached to one.", ([Description(TitleHelp)] string title) =>
            Run("media_list_unplaced", async () =>
            {
                var story = await FindAsync(title);
                return (await Index(story.Title)).Paragraphs.Where(p => !p.Placed).Select(p => new
                {
                    key = p.Key, wasChapter = p.Chapter, wasSection = p.Sequence, text = p.SourceText.Length > 120 ? p.SourceText[..120] + "…" : p.SourceText,
                    images = p.Images.Count(i => i.Value.AssetId is not null), narration = p.Speech?.AssetId is not null,
                });
            }));

        Write(list, "media_reattach", "Attaches unplaced media to a section.", ([Description(TitleHelp)] string title, [Description("The key from media_list_unplaced")] string key,
            [Description(ChapterHelp)] int chapter, [Description(SectionHelp)] int section) => Run("media_reattach", async () =>
            {
                var story = await FindAsync(title);
                var text = SectionOf(ChapterOf(story, chapter), section).ParagraphContent ?? "";
                await Ui(async sp => { await sp.GetRequiredService<MediaIndexService>().ReattachAsync(story.Title, key, new CurrentParagraph(chapter, section, text)); return 0; });
                return new { attached = true };
            }));

        Write(list, "media_delete_unplaced", "Deletes unplaced media. It can't be undone.", ([Description(TitleHelp)] string title, [Description("The key from media_list_unplaced")] string key) =>
            Run("media_delete_unplaced", async () =>
            {
                var story = await FindAsync(title);
                await Change(story.Title, i => i.Paragraphs.RemoveAll(p => !p.Placed && p.Key == key));
                return new { deleted = key };
            }), destructive: true);

        Write(list, "media_export_package", "Saves the story with all its media as a " + MediaConstants.PackageExtension + " file in the app's exports folder and returns its path. The browser app downloads it.",
            ([Description(TitleHelp)] string title, [Description("Also include finished audiobooks and videos")] bool includeOutputs = true) => Run("media_export_package", async () =>
            {
                var story = await FindAsync(title);
                if (_host.IsBrowser)
                    return await Ui(async sp =>
                    {
                        using var package = new MemoryStream();
                        await sp.GetRequiredService<MediaPackageService>().ExportAsync(story, includeOutputs, package);
                        package.Position = 0;
                        await sp.GetRequiredService<IFileExportService>().SaveAsync(story.Title + MediaConstants.PackageExtension, package, "application/octet-stream");
                        return (object)new { downloaded = story.Title + MediaConstants.PackageExtension, bytes = package.Length };
                    });
                Directory.CreateDirectory(ExportsFolder);
                var name = string.Concat(story.Title.Split(Path.GetInvalidFileNameChars())).Trim();
                var path = Path.Combine(ExportsFolder, (name.Length == 0 ? "Story" : name) + MediaConstants.PackageExtension);
                await Ui(async sp =>
                {
                    await using var file = File.Create(path);
                    await sp.GetRequiredService<MediaPackageService>().ExportAsync(story, includeOutputs, file);
                    return 0;
                });
                return new { path, bytes = new FileInfo(path).Length };
            }));

        Write(list, "media_import_package", "Imports a " + MediaConstants.PackageExtension + " file from this computer: a story with its media.",
            ([Description("A " + MediaConstants.PackageExtension + " file." + PathHelp)] string? path = null) => Run("media_import_package", async () =>
            {
                var picked = _host.IsBrowser ? await Get<AgentGate>().PickFileAsync("media_import_package", [MediaConstants.PackageExtension], MediaPackageService.Limits(isBrowser: true).MaxTotalBytes) : null;
                var full = picked is null ? ImportFile(path, [MediaConstants.PackageExtension], MediaPackageService.Limits(isBrowser: false).MaxTotalBytes) : null;
                var r = await Ui(async sp =>
                {
                    await using Stream file = picked is null ? File.OpenRead(full!) : new MemoryStream(picked.Bytes);
                    return await sp.GetRequiredService<MediaPackageService>().ImportAsync(file);
                });
                if (!r.Imported) throw new McpToolException(r.Message);
                await _svc.EnsureGraphExistsAsync(r.Title);
                _svc.RaiseStoryChanged(r.Title, StoryChangeKind.Created);
                return new { title = r.Title, message = r.Message, dropped = r.Dropped };
            }));
    }

    // Helpers

    Task<T> Ui<T>(Func<IServiceProvider, Task<T>> work) => _ui.RunAsync(work);
    Task Ui(Func<IServiceProvider, Task> work) => _ui.RunAsync(async sp => { await work(sp); return 0; });

    async Task<MediaIndex> Index(string title)
    {
        // Matching media to sections needs the story's files; without them everything would look unplaced.
        await UnpackAsync(title);
        return await Ui(sp => sp.GetRequiredService<MediaIndexService>().ReconcileAsync(new Story { Title = title }));
    }

    Task Change(string title, Action<MediaIndex> change) => Ui(sp => sp.GetRequiredService<MediaIndexService>().UpdateAsync(title, change));

    List<SheetKey> AllSheets(Story story) =>
    [
        .. _svc.GetCharacters(story).Select(c => new SheetKey(MediaEntityKind.Character, c.CharacterName)),
        .. _svc.GetLocations(story).Select(l => new SheetKey(MediaEntityKind.Location, l.LocationName)),
        .. _svc.GetTimelines(story).Select(t => new SheetKey(MediaEntityKind.Timeline, t.TimelineName)),
    ];

    SheetKey SheetKeyOf(Story story, string kind, string name)
    {
        var k = (kind ?? "").Trim().ToLowerInvariant() switch
        {
            "character" => MediaEntityKind.Character,
            "location" or "place" => MediaEntityKind.Location,
            "timeline" or "time" => MediaEntityKind.Timeline,
            _ => throw new McpToolException("kind is character, location or timeline."),
        };
        return AllSheets(story).FirstOrDefault(s => s.Kind == k && string.Equals(s.Name, Clean(name), StringComparison.OrdinalIgnoreCase))
               ?? throw new McpToolException($"There is no {k.ToString().ToLowerInvariant()} called \"{name}\".");
    }

    static string StyleName(ImageStyle s) => s == ImageStyle.Sketch ? "Storyboard" : s.ToString();

    /// <summary>Collects progress on the calling thread; <see cref="Progress{T}"/> would post it later.</summary>
    sealed class SyncProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
