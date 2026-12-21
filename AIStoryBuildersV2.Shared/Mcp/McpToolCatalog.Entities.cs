using System.ComponentModel;
using System.Globalization;
using AIStoryBuildersV2.Shared.Models;
using AIStoryBuildersV2.Shared.Stories;

namespace AIStoryBuildersV2.Shared.Mcp;

/// <summary>A character fact: its kind (for example Appearance, Personality, Goals), the text, and an optional timeline.</summary>
public sealed record McpCharacterFact(string Type, string Description, string? Timeline = null);

/// <summary>A location description, optionally for one timeline.</summary>
public sealed record McpPlaceFact(string Description, string? Timeline = null);

public sealed partial class McpToolCatalog
{
    void EntityTools(List<McpTool> list)
    {
        // Characters

        Read(list, "list_characters", "Lists a story's characters with their facts.", ([Description(TitleHelp)] string title) => Run("list_characters", async () =>
            _svc.GetCharacters(await FindAsync(title)).Select(CharacterView)));

        Write(list, "add_character", "Adds a character.", ([Description(TitleHelp)] string title, string name, McpCharacterFact[]? facts = null) =>
            Edit("add_character", title, StoryChangeKind.Characters, async story =>
            {
                var clean = EntityName(name);
                if (_svc.GetCharacters(story).Any(c => string.Equals(c.CharacterName, clean, StringComparison.OrdinalIgnoreCase)))
                    throw new McpToolException($"There is already a character called {clean}.");
                var character = new Character { Id = -1, CharacterName = clean, Story = story, CharacterBackground = [] };
                SetFacts(character, facts);
                await _svc.AddUpdateCharacterAsync(character, clean);
                return CharacterView(character);
            }));

        Write(list, "update_character", "Replaces a character's facts.", ([Description(TitleHelp)] string title, string name, McpCharacterFact[] facts) =>
            Edit("update_character", title, StoryChangeKind.Characters, async story =>
            {
                var character = CharacterOf(story, name);
                SetFacts(character, facts);
                await _svc.AddUpdateCharacterAsync(character, character.CharacterName);
                return CharacterView(character);
            }));

        Write(list, "rename_character", "Renames a character everywhere in the story, including the text of every section.", ([Description(TitleHelp)] string title, string name, string newName) =>
            Edit("rename_character", title, StoryChangeKind.Characters, async story =>
            {
                var character = CharacterOf(story, name);
                var original = character.CharacterName;
                var clean = EntityName(newName);
                if (_svc.GetCharacters(story).Any(c => c.CharacterName != original && string.Equals(c.CharacterName, clean, StringComparison.OrdinalIgnoreCase)))
                    throw new McpToolException($"There is already a character called {clean}.");
                character.CharacterName = clean;
                await _svc.AddUpdateCharacterAsync(character, original);
                await _svc.UpdateCharacterNameAsync(character, original);
                return new { renamed = original, to = clean };
            }));

        Write(list, "delete_character", "Deletes a character.", ([Description(TitleHelp)] string title, string name) =>
            Edit("delete_character", title, StoryChangeKind.Characters, async story =>
            {
                var character = CharacterOf(story, name);
                _svc.DeleteCharacter(character, character.CharacterName);
                await Task.CompletedTask;
                return new { deleted = character.CharacterName };
            }), destructive: true);

        // Locations

        Read(list, "list_locations", "Lists a story's locations with their descriptions.", ([Description(TitleHelp)] string title) => Run("list_locations", async () =>
            _svc.GetLocations(await FindAsync(title)).Select(LocationView)));

        Write(list, "add_location", "Adds a location.", ([Description(TitleHelp)] string title, string name, McpPlaceFact[]? descriptions = null) =>
            Edit("add_location", title, StoryChangeKind.Locations, async story =>
            {
                var location = new Location { Id = -1, LocationName = EntityName(name), Story = story, LocationDescription = Places(descriptions) };
                if (_svc.LocationExists(location)) throw new McpToolException($"There is already a location called {location.LocationName}.");
                await _svc.AddLocationAsync(location);
                return LocationView(location);
            }));

        Write(list, "update_location", "Replaces a location's descriptions.", ([Description(TitleHelp)] string title, string name, McpPlaceFact[] descriptions) =>
            Edit("update_location", title, StoryChangeKind.Locations, async story =>
            {
                var location = LocationOf(story, name);
                location.LocationDescription = Places(descriptions);
                await _svc.UpdateLocationDescriptions(location);
                return LocationView(location);
            }));

        Write(list, "rename_location", "Renames a location everywhere in the story.", ([Description(TitleHelp)] string title, string name, string newName) =>
            Edit("rename_location", title, StoryChangeKind.Locations, async story =>
            {
                var location = LocationOf(story, name);
                var original = location.LocationName;
                location.LocationName = EntityName(newName);
                if (!string.Equals(original, location.LocationName, StringComparison.OrdinalIgnoreCase) && _svc.LocationExists(location))
                    throw new McpToolException($"There is already a location called {location.LocationName}.");
                _svc.UpdateLocationName(location, original);
                await _svc.UpdateLocationDescriptions(location);
                return new { renamed = original, to = location.LocationName };
            }));

        Write(list, "delete_location", "Deletes a location and removes it from every section.", ([Description(TitleHelp)] string title, string name) =>
            Edit("delete_location", title, StoryChangeKind.Locations, async story =>
            {
                var location = LocationOf(story, name);
                _svc.DeleteLocation(location);
                await Task.CompletedTask;
                return new { deleted = location.LocationName };
            }), destructive: true);

        // Timelines

        Read(list, "list_timelines", "Lists a story's timelines.", ([Description(TitleHelp)] string title) => Run("list_timelines", async () =>
            _svc.GetTimelines(await FindAsync(title)).Select(TimelineView)));

        Write(list, "add_timeline", "Adds a timeline.",
            ([Description(TitleHelp)] string title, string name, string? description = null, [Description("Start date, yyyy-MM-dd")] string? start = null,
             [Description("Stop date, yyyy-MM-dd; after start")] string? stop = null) =>
            Edit("add_timeline", title, StoryChangeKind.Timelines, async story =>
            {
                var clean = EntityName(name);
                if (_svc.GetTimelines(story).Any(t => string.Equals(t.TimelineName, clean, StringComparison.OrdinalIgnoreCase)))
                    throw new McpToolException($"There is already a timeline called {clean}.");
                var timeline = new Timeline { Id = -1, TimelineName = clean, TimelineDescription = Clean(description), Story = story };
                Dates(timeline, start ?? DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), stop);
                _svc.AddTimeline(timeline);
                await Task.CompletedTask;
                return TimelineView(timeline);
            }));

        Write(list, "update_timeline", "Changes a timeline's description or dates. Leave out what stays.",
            ([Description(TitleHelp)] string title, string name, string? description = null, string? start = null, string? stop = null) =>
            Edit("update_timeline", title, StoryChangeKind.Timelines, async story =>
            {
                var timeline = TimelineOf(story, name);
                if (description is not null) timeline.TimelineDescription = description;
                Dates(timeline, start, stop);
                _svc.UpdateTimeline(timeline, timeline.TimelineName);
                await Task.CompletedTask;
                return TimelineView(timeline);
            }));

        Write(list, "rename_timeline", "Renames a timeline everywhere in the story.", ([Description(TitleHelp)] string title, string name, string newName) =>
            Edit("rename_timeline", title, StoryChangeKind.Timelines, async story =>
            {
                var timeline = TimelineOf(story, name);
                var original = timeline.TimelineName;
                timeline.TimelineName = EntityName(newName);
                if (_svc.GetTimelines(story).Any(t => t.TimelineName != original && string.Equals(t.TimelineName, timeline.TimelineName, StringComparison.OrdinalIgnoreCase)))
                    throw new McpToolException($"There is already a timeline called {timeline.TimelineName}.");
                await _svc.UpdateTimelineAndTimelineNameAsync(timeline, original);
                return new { renamed = original, to = timeline.TimelineName };
            }));

        Write(list, "delete_timeline", "Deletes a timeline and removes it from the story.", ([Description(TitleHelp)] string title, string name) =>
            Edit("delete_timeline", title, StoryChangeKind.Timelines, async story =>
            {
                var timeline = TimelineOf(story, name);
                await _svc.DeleteTimelineAndTimelineNameAsync(timeline, timeline.TimelineName);
                return new { deleted = timeline.TimelineName };
            }), destructive: true);
    }

    static string EntityName(string? name)
    {
        var clean = Clean(name).Replace("|", "").Replace("[", "").Replace("]", "");
        return clean.Length == 0 ? throw new McpToolException("A name is required.") : clean;
    }

    Character CharacterOf(Story story, string name)
    {
        var c = _svc.GetCharacters(story).FirstOrDefault(c => string.Equals(c.CharacterName, Clean(name), StringComparison.OrdinalIgnoreCase))
                ?? throw new McpToolException($"There is no character called {name}. Call list_characters.");
        c.Story = story;
        return c;
    }

    Location LocationOf(Story story, string name)
    {
        var l = _svc.GetLocations(story).FirstOrDefault(l => string.Equals(l.LocationName, Clean(name), StringComparison.OrdinalIgnoreCase))
                ?? throw new McpToolException($"There is no location called {name}. Call list_locations.");
        l.Story = story;
        return l;
    }

    Timeline TimelineOf(Story story, string name)
    {
        var t = _svc.GetTimelines(story).FirstOrDefault(t => string.Equals(t.TimelineName, Clean(name), StringComparison.OrdinalIgnoreCase))
                ?? throw new McpToolException($"There is no timeline called {name}. Call list_timelines.");
        t.Story = story;
        return t;
    }

    static void SetFacts(Character character, McpCharacterFact[]? facts) =>
        character.CharacterBackground = [.. (facts ?? []).Where(f => !string.IsNullOrWhiteSpace(f.Description)).Select((f, i) => new CharacterBackground
        {
            Id = i + 1, Sequence = i + 1, Type = string.IsNullOrWhiteSpace(f.Type) ? "Facts" : f.Type.Trim(), Description = f.Description.Trim(), Character = character,
            Timeline = new Timeline { TimelineName = Clean(f.Timeline) },
        })];

    static List<LocationDescription> Places(McpPlaceFact[]? descriptions) =>
        [.. (descriptions ?? []).Where(d => !string.IsNullOrWhiteSpace(d.Description)).Select((d, i) => new LocationDescription
        {
            Id = i + 1, Description = d.Description.Trim(), Timeline = new Timeline { TimelineName = Clean(d.Timeline) },
        })];

    static void Dates(Timeline t, string? start, string? stop)
    {
        static DateTime? Parse(string? s) => string.IsNullOrWhiteSpace(s) ? null
            : DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : throw new McpToolException($"\"{s}\" is not a date. Use yyyy-MM-dd.");
        if (Parse(start) is { } a) t.StartDate = a;
        if (Parse(stop) is { } b) t.StopDate = b;
        t.StartDate ??= DateTime.Today;
        if (t.StopDate is { } end && t.StartDate >= end) throw new McpToolException("The start date must be before the stop date.");
    }

    static object CharacterView(Character c) => new
    {
        name = c.CharacterName,
        facts = (c.CharacterBackground ?? []).Select(b => new { type = b.Type, description = b.Description, timeline = b.Timeline?.TimelineName ?? "" }),
    };

    static object LocationView(Location l) => new
    {
        name = l.LocationName,
        descriptions = (l.LocationDescription ?? []).Select(d => new { description = d.Description, timeline = d.Timeline?.TimelineName ?? "" }),
    };

    static object TimelineView(Timeline t) => new
    {
        name = t.TimelineName, description = t.TimelineDescription,
        start = t.StartDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), stop = t.StopDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
    };
}
