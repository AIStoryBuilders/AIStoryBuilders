using System.ComponentModel;
using AIStoryBuildersV2.Shared.Hosting;
using AIStoryBuildersV2.Shared.Media;
using AIStoryBuildersV2.Shared.Models;
using JSONChapter = AIStoryBuildersV2.Shared.Models.JSON.JSONChapter;
using JSONChapters = AIStoryBuildersV2.Shared.Models.JSON.JSONChapters;
using JSONStory = AIStoryBuildersV2.Shared.Models.JSON.JSONStory;
using AIStoryBuildersV2.Shared.Settings;
using AIStoryBuildersV2.Shared.Stories;

namespace AIStoryBuildersV2.Shared.Mcp;

public sealed partial class McpToolCatalog
{
    const string TitleHelp = "The story's title, as list_stories gives it";
    const string ChapterHelp = "Chapter number, from 1";
    const string SectionHelp = "Section (paragraph) number in the chapter, from 1";

    void AppTools(List<McpTool> list)
    {
        Read(list, "app_info", "The app's version, whether its window is open and whether media is being created.", () => Run("app_info", async () =>
        {
            await Task.CompletedTask;
            var job = _ui.Services?.GetService(typeof(MediaJobService)) as MediaJobService;
            return new { app = "AI StoryBuilders", version = AppRelease.Version, windowOpen = _ui.IsOpen, creatingMedia = job?.Current is not null, exportsFolder = _host.IsBrowser ? null : ExportsFolder, importsFolder = _host.IsBrowser ? null : ImportsFolder };
        }));

        Read(list, "settings_summary", "Which AI provider and model are set, whether a key is set, and which media features are on. Never shows keys.", () => Run("settings_summary", async () =>
        {
            var s = await Get<IAppSettingsService>().GetAsync();
            var can = await Get<IMediaSettingsService>().GetCapabilitiesAsync();
            return new { provider = s.Provider.ToString(), model = s.Model, apiKeyConfigured = s.ApiKeyConfigured, media = new { images = can.Images, speech = can.Speech, motion = can.Motion, lipSync = can.LipSync } };
        }));
    }

    void StoryTools(List<McpTool> list)
    {
        Read(list, "list_stories", "Lists every story with its style, theme and synopsis.", () => Run("list_stories", async () =>
            (await _svc.GetStorysAsync()).Select(s => new { title = s.Title, style = s.Style, theme = s.Theme, synopsis = s.Synopsis })));

        Read(list, "get_story", "A story's details, chapters, characters, locations and timelines.", ([Description(TitleHelp)] string title) => Run("get_story", async () =>
        {
            var story = await FindAsync(title);
            var chapters = _svc.GetChapters(story);
            return new
            {
                title = story.Title, style = story.Style, theme = story.Theme, synopsis = story.Synopsis, worldFacts = story.WorldFacts,
                chapters = chapters.Select(c => new { chapter = c.Sequence, synopsis = c.Synopsis, sections = _svc.CountParagraphs(c) }),
                characters = _svc.GetCharacters(story).Select(c => c.CharacterName),
                locations = _svc.GetLocations(story).Select(l => l.LocationName),
                timelines = _svc.GetTimelines(story).Select(t => t.TimelineName),
            };
        }));

        Write(list, "create_story", "Creates an empty story with the given number of chapters. No AI is used (see ai_create_story).",
            ([Description("New title")] string title, [Description("Style, for example Fantasy")] string? style = null, string? theme = null,
             string? synopsis = null, [Description("How many empty chapters, 1 to 50")] int chapters = 1) => Run("create_story", async () =>
        {
            var name = Clean(title);
            if (StoryTitle.Validate(name) is { } bad) throw new McpToolException(bad);
            if (await _svc.StoryExistsAsync(name)) throw new McpToolException($"A story called \"{name}\" already exists.");
            var story = new Story { Title = name, Style = Clean(style), Theme = Clean(theme), Synopsis = Clean(synopsis), ChapterCount = Math.Clamp(chapters, 1, 50).ToString() };
            using (await _locks.TakeAsync(name))
            {
                await _svc.WriteNewStoryAsync(story, new JSONStory { characters = [], locations = [], timelines = [] },
                    new JSONChapters { chapter = [.. Enumerable.Range(0, Math.Clamp(chapters, 1, 50)).Select(_ => new JSONChapter { chapter_synopsis = " ", paragraphs = [] })] });
                await _svc.EnsureGraphExistsAsync(name);
            }
            _svc.RaiseStoryChanged(name, StoryChangeKind.Created);
            return new { title = name, chapters = Math.Clamp(chapters, 1, 50) };
        }));

        Write(list, "update_story", "Changes a story's style, theme, synopsis or world facts. Leave out what stays.",
            ([Description(TitleHelp)] string title, string? style = null, string? theme = null, string? synopsis = null, string? worldFacts = null) =>
            Edit("update_story", title, StoryChangeKind.Story, async story =>
            {
                if (style is not null) story.Style = style;
                if (theme is not null) story.Theme = theme;
                if (synopsis is not null) story.Synopsis = synopsis;
                if (worldFacts is not null) story.WorldFacts = worldFacts;
                await _svc.UpdateStoryAsync(story);
                return new { title = story.Title, style = story.Style, theme = story.Theme, synopsis = story.Synopsis, worldFacts = story.WorldFacts };
            }));

        Write(list, "delete_story", "Deletes a story for good. A .stybld export is saved first, and its path returned. Confirm with the user before calling.",
            ([Description(TitleHelp)] string title) => Run("delete_story", async () =>
            {
                var story = await FindAsync(title);
                string backup;
                using (await _locks.TakeAsync(story.Title))
                {
                    backup = await SaveExportAsync(story.Title, ".stybld", _svc.ExportProject(story));
                    var mediaKept = false;
                    if (_ui.IsOpen)
                        await _ui.RunAsync(async sp =>
                        {
                            var ui = (Components.StoryMedia.MediaUi)sp.GetService(typeof(Components.StoryMedia.MediaUi))!;
                            await ui.StopForAsync(story.Title);
                            await _svc.DeleteStoryAsync(story.Title);
                            await ui.DeleteStoryMediaAsync(story.Title);
                            return 0;
                        });
                    else
                    {
                        await _svc.DeleteStoryAsync(story.Title);
                        mediaKept = true;
                    }
                    _svc.RaiseStoryChanged(story.Title, StoryChangeKind.Deleted);
                    return new { deleted = story.Title, backup, note = mediaKept ? "The window was closed, so the story's images and recordings were kept." : null };
                }
            }), destructive: true);

        // Chapters

        Read(list, "list_chapters", "Lists a story's chapters with their synopses and section counts.", ([Description(TitleHelp)] string title) => Run("list_chapters", async () =>
        {
            var story = await FindAsync(title);
            return _svc.GetChapters(story).Select(c => new { chapter = c.Sequence, synopsis = c.Synopsis, sections = _svc.CountParagraphs(c) });
        }));

        Write(list, "add_chapter", "Adds a chapter at the end.", ([Description(TitleHelp)] string title, string? synopsis = null) =>
            Edit("add_chapter", title, StoryChangeKind.Chapters, async story =>
            {
                var number = _svc.CountChapters(story) + 1;
                await _svc.AddChapterAsync(new Chapter { ChapterName = $"Chapter {number}", Sequence = number, Synopsis = Clean(synopsis), Story = story }, $"Chapter{number}");
                return new { chapter = number };
            }));

        Write(list, "insert_chapter", "Inserts a chapter before another; later chapters move up by one.",
            ([Description(TitleHelp)] string title, [Description("The new chapter takes this number")] int before, string? synopsis = null) =>
            Edit("insert_chapter", title, StoryChangeKind.Chapters, async story =>
            {
                var at = ChapterOf(story, before);
                _svc.RestructureChapters(at, RestructureType.Add);
                await _svc.InsertChapterAsync(new Chapter { ChapterName = $"Chapter{before}", Sequence = before, Synopsis = string.IsNullOrWhiteSpace(synopsis) ? "New Chapter" : synopsis, Story = story });
                return new { chapter = before };
            }));

        Write(list, "update_chapter", "Changes a chapter's synopsis.", ([Description(TitleHelp)] string title, [Description(ChapterHelp)] int chapter, string synopsis) =>
            Edit("update_chapter", title, StoryChangeKind.Chapters, async story =>
            {
                var c = ChapterOf(story, chapter);
                c.Synopsis = synopsis ?? "";
                await _svc.UpdateChapterAsync(c);
                return new { chapter, synopsis = c.Synopsis };
            }));

        Write(list, "delete_chapter", "Deletes a chapter and its sections; later chapters move down by one.", ([Description(TitleHelp)] string title, [Description(ChapterHelp)] int chapter) =>
            Edit("delete_chapter", title, StoryChangeKind.Chapters, async story =>
            {
                if (_svc.CountChapters(story) <= 1) throw new McpToolException("A story keeps at least one chapter.");
                var c = ChapterOf(story, chapter);
                _svc.DeleteChapter(c);
                _svc.RestructureChapters(c, RestructureType.Delete);
                await Task.CompletedTask;
                return new { deleted = chapter };
            }), destructive: true);

        // Sections

        Read(list, "list_sections", "Lists a chapter's sections with a short start of each.", ([Description(TitleHelp)] string title, [Description(ChapterHelp)] int chapter) => Run("list_sections", async () =>
        {
            var c = ChapterOf(await FindAsync(title), chapter);
            return _svc.GetParagraphs(c).Select(p => new { section = p.Sequence, start = Start(p.ParagraphContent), words = Words(p.ParagraphContent) });
        }));

        Read(list, "get_section", "A section's full text with its location, timeline and characters.",
            ([Description(TitleHelp)] string title, [Description(ChapterHelp)] int chapter, [Description(SectionHelp)] int section) => Run("get_section", async () =>
            Section(SectionOf(ChapterOf(await FindAsync(title), chapter), section))));

        Write(list, "add_section", "Adds a section. Later sections move down by one.",
            ([Description(TitleHelp)] string title, [Description(ChapterHelp)] int chapter, string? text = null,
             [Description("Its number; leave out to add at the end")] int? position = null, string? location = null, string? timeline = null, string[]? characters = null) =>
            Edit("add_section", title, StoryChangeKind.Sections, async story =>
            {
                var c = ChapterOf(story, chapter);
                var count = _svc.CountParagraphs(c);
                var at = Math.Clamp(position ?? count + 1, 1, count + 1);
                var p = new Paragraph
                {
                    Sequence = at, ParagraphContent = text ?? "", Chapter = c, Location = new Location { LocationName = Clean(location) }, Timeline = new Timeline { TimelineName = Clean(timeline) },
                    Characters = [.. (characters ?? []).Select(n => new Character { CharacterName = Clean(n) }).Where(x => x.CharacterName.Length > 0)],
                };
                _svc.AddParagraph(c, p);
                if (!string.IsNullOrWhiteSpace(text)) await _svc.UpdateParagraph(c, p);
                return new { chapter, section = at };
            }));

        Write(list, "update_section", "Changes a section's text, location, timeline or characters. Leave out what stays.",
            ([Description(TitleHelp)] string title, [Description(ChapterHelp)] int chapter, [Description(SectionHelp)] int section, string? text = null,
             string? location = null, string? timeline = null, string[]? characters = null) =>
            Edit("update_section", title, StoryChangeKind.Sections, async story =>
            {
                var p = SectionOf(ChapterOf(story, chapter), section);
                if (text is not null) p.ParagraphContent = text;
                if (location is not null) p.Location = new Location { LocationName = Clean(location) };
                if (timeline is not null) p.Timeline = new Timeline { TimelineName = Clean(timeline) };
                if (characters is not null) p.Characters = [.. characters.Select(n => new Character { CharacterName = Clean(n) }).Where(x => x.CharacterName.Length > 0)];
                p.Location ??= new Location { LocationName = "" };
                p.Timeline ??= new Timeline { TimelineName = "" };
                await _svc.UpdateParagraph(p.Chapter, p);
                return Section(SectionOf(ChapterOf(story, chapter), section));
            }));

        Write(list, "delete_section", "Deletes a section; later sections move up by one.",
            ([Description(TitleHelp)] string title, [Description(ChapterHelp)] int chapter, [Description(SectionHelp)] int section) =>
            Edit("delete_section", title, StoryChangeKind.Sections, async story =>
            {
                var c = ChapterOf(story, chapter);
                _svc.DeleteParagraph(c, SectionOf(c, section));
                await Task.CompletedTask;
                return new { deleted = section, chapter };
            }), destructive: true);
    }

    static object Section(Paragraph p) => new
    {
        chapter = p.Chapter?.Sequence, section = p.Sequence, text = p.ParagraphContent ?? "", location = p.Location?.LocationName ?? "",
        timeline = p.Timeline?.TimelineName ?? "", characters = (p.Characters ?? []).Select(c => c.CharacterName),
    };

    static string Start(string? text)
    {
        var t = (text ?? "").ReplaceLineEndings(" ").Trim();
        return t.Length > 120 ? t[..120] + "…" : t;
    }

    static int Words(string? text) => (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
}
