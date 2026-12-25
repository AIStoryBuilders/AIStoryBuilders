#nullable disable
namespace AIStoryBuildersV2.Shared.Stories;

/// <summary>
/// Reads the files of one story folder. A record that can't be read is skipped and passed to <paramref name="log"/>: the app
/// writes it to its log, and Worlds shows it to the author.
/// </summary>
public sealed class StoryFolderReader(Action<string> log)
{
    public List<Timeline> GetTimelines(string storyPath)
    {
        var timelines = new List<Timeline>();
        var path = Path.Combine(storyPath, "Timelines.csv");
        if (!File.Exists(path)) return timelines;

        try
        {
            var lines = StoryFormat.ReadNonBlankLines(path);
            for (var i = 0; i < lines.Length; i++)
            {
                var f = lines[i].Split('|');
                if (f.Length < 3 || !StoryFormat.TryParseDate(f[2], out var start))
                {
                    log($"GetTimelines: skipped line {i + 1} of '{Path.GetFileName(storyPath)}/Timelines.csv'");
                    continue;
                }

                timelines.Add(new Timeline
                {
                    Id = i + 1,
                    TimelineName = f[0],
                    TimelineDescription = f[1],
                    StartDate = start,
                    StopDate = f.Length > 3 && StoryFormat.TryParseDate(f[3], out var stop) ? stop : null,
                });
            }
        }
        catch (Exception ex)
        {
            log("GetTimelines: " + ex.Message);
        }

        return timelines.OrderBy(x => x.StartDate).ToList();
    }

    public List<Location> GetLocations(string storyPath)
    {
        var locations = new List<Location>();
        var folder = Path.Combine(storyPath, "Locations");
        if (!Directory.Exists(folder)) return locations;

        var i = 1;
        foreach (var file in EnumerateEntityFiles(folder))
        {
            try
            {
                var location = new Location
                {
                    Id = i++,
                    LocationName = Path.GetFileNameWithoutExtension(file),
                    LocationDescription = [],
                };

                var ii = 1;
                foreach (var line in StoryFormat.ReadNonBlankLines(file))
                {
                    var f = line.Split('|');
                    if (f.Length < 2)
                    {
                        log($"GetLocations: skipped a record without '|' in '{location.LocationName}'");
                        continue;
                    }

                    location.LocationDescription.Add(new LocationDescription
                    {
                        Id = ii++,
                        Description = StoryFormat.LooksLikeVector(f[0]) ? "" : f[0],
                        Timeline = new Timeline { TimelineName = f[1] },
                    });
                }

                locations.Add(location);
            }
            catch (Exception ex)
            {
                log("GetLocations: " + ex.Message);
            }
        }

        return locations;
    }

    public List<Character> GetCharacters(string storyPath)
    {
        var characters = new List<Character>();
        var folder = Path.Combine(storyPath, "Characters");
        if (!Directory.Exists(folder)) return characters;

        var i = 1;
        foreach (var file in EnumerateEntityFiles(folder))
        {
            try
            {
                var name = Path.GetFileNameWithoutExtension(file);
                var backgrounds = new List<CharacterBackground>();
                var ii = 1;
                foreach (var line in StoryFormat.ReadNonBlankLines(file))
                {
                    var f = line.Split('|');
                    var background = new CharacterBackground
                    {
                        Id = ii,
                        Sequence = ii,
                        Type = f.Length > 0 ? f[0] : "",
                        Timeline = new Timeline { TimelineName = f.Length > 1 ? f[1] : "" },
                        Description = f.Length > 2 ? f[2] : "",
                        VectorContent = f.Length > 3 ? f[3] : "",
                        Character = new Character { CharacterName = name },
                    };

                    // A vector that ended up in the description field (V1's guard).
                    if (StoryFormat.LooksLikeVector(background.Description))
                    {
                        background.VectorContent = background.Description;
                        background.Description = "";
                    }

                    backgrounds.Add(background);
                    ii++;
                }

                characters.Add(new Character { Id = i++, CharacterName = name, CharacterBackground = backgrounds });
            }
            catch (Exception ex)
            {
                log("GetCharacters: " + ex.Message);
            }
        }

        return characters;
    }

    public List<Chapter> GetChapters(string storyPath, Story story)
    {
        var chapters = new List<Chapter>();
        var folder = Path.Combine(storyPath, "Chapters");
        if (!Directory.Exists(folder)) return chapters;

        foreach (var chapterFolder in Directory.GetDirectories(folder).OrderBy(x => x, StringComparer.Ordinal))
        {
            var folderName = Path.GetFileName(chapterFolder);
            if (StoryFormat.ChapterNumber(folderName) is not { } number)
            {
                log($"GetChapters: ignored folder '{folderName}' in '{Path.GetFileName(storyPath)}'");
                continue;
            }

            var synopsis = "";
            var file = Path.Combine(chapterFolder, folderName + ".txt");
            try
            {
                if (File.Exists(file))
                {
                    synopsis = StoryFormat.ReadNonBlankLines(file).Select(l => l.Split('|')[0]).FirstOrDefault() ?? "";
                    if (StoryFormat.LooksLikeVector(synopsis)) synopsis = "";
                }
                else
                {
                    log($"GetChapters: '{folderName}.txt' is missing in '{Path.GetFileName(storyPath)}'");
                }
            }
            catch (Exception ex)
            {
                log("GetChapters: " + ex.Message);
            }

            chapters.Add(new Chapter
            {
                ChapterName = "Chapter " + number,
                Sequence = number,
                Synopsis = synopsis,
                Story = story,
            });
        }

        return chapters.OrderBy(x => x.Sequence).ToList();
    }

    /// <summary>Paragraph{M}.txt files of a chapter by M. Other names (such as "Paragraph1 - Copy.txt") are logged and ignored.</summary>
    public SortedDictionary<int, string> ParagraphFiles(string chapterPath)
    {
        var files = new SortedDictionary<int, string>();
        if (!Directory.Exists(chapterPath)) return files;

        foreach (var file in Directory.GetFiles(chapterPath, "Paragraph*.txt", SearchOption.TopDirectoryOnly))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            if (StoryFormat.ParagraphNumber(name) is { } number) files[number] = file;
            else log($"GetParagraphs: ignored '{name}.txt' in '{Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(chapterPath)))}/{Path.GetFileName(chapterPath)}'");
        }
        return files;
    }

    public List<(int Number, StoryFormat.ParagraphRecord Record)> ReadParagraphRecords(string chapterPath)
    {
        var records = new List<(int, StoryFormat.ParagraphRecord)>();
        foreach (var (number, file) in ParagraphFiles(chapterPath))
        {
            try
            {
                if (StoryFormat.ParseParagraph(File.ReadAllText(file)) is { } record) records.Add((number, record));
                else log($"GetParagraphs: skipped 'Paragraph{number}.txt' (fewer than 4 fields)");
            }
            catch (Exception ex)
            {
                log("GetParagraphs: " + ex.Message);
            }
        }
        return records;
    }

    /// <summary>The *.csv files of Characters/ or Locations/, including subfolders as in V1, sorted by name.</summary>
    public static IEnumerable<string> EnumerateEntityFiles(string folder) =>
        Directory.GetFiles(folder, "*.csv", SearchOption.AllDirectories)
            .OrderBy(f => Path.GetFileNameWithoutExtension(f), StringComparer.OrdinalIgnoreCase);
}
