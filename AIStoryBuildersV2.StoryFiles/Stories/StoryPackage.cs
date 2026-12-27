using System.IO.Compression;
using System.Text.Json;
using AIStoryBuildersV2.Shared.Media;
using AIStoryBuildersV2.Shared.Stories.Storage;

namespace AIStoryBuildersV2.Shared.Stories;

/// <summary>Manifest.config, as either format writes it. The last four are only in a .stybldmedia.</summary>
public sealed record StoryPackageManifest(string Version, string Title, string Style, string Theme, string Synopsis, string ExportedDate, string WorldFacts,
                           string? Format, int FormatVersion, int AssetCount, long AssetBytes);

/// <summary>What .stybld and .stybldmedia files have in common: names, manifest, limits and the version gate.</summary>
public static class StoryPackage
{
    public const string ManifestName = "Manifest.config", StoryName = "story.stybld", IndexName = "media/media.json";
    const long GB = 1024L * 1024 * 1024, MB = 1024 * 1024;

    public const string NewerFormatMessage = "This file was made by a newer version of AI Story Builders. Please update.";

    public static ZipLimits MediaLimits(bool isBrowser) => isBrowser
        ? new(MaxEntries: 10_000, MaxEntryBytes: 200 * MB, MaxTotalBytes: 250 * MB)
        : new(MaxEntries: 50_000, MaxEntryBytes: 2 * GB, MaxTotalBytes: 8 * GB);

    /// <summary>Whether a file is a media package. Anything else, even a damaged file, answers false and takes the ordinary import.</summary>
    public static bool IsMediaPackage(Stream source)
    {
        var start = source.Position;
        try
        {
            using var zip = new ZipArchive(source, ZipArchiveMode.Read, leaveOpen: true);
            return ReadManifest(zip)?.Format == MediaConstants.PackageFormat;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException) { return false; }
        finally { source.Position = start; }
    }

    public static StoryPackageManifest? ReadManifest(ZipArchive zip)
    {
        if (zip.GetEntry(ManifestName) is not { Length: < 1_000_000 } entry) return null;
        try
        {
            using var stream = entry.Open();
            return JsonSerializer.Deserialize<StoryPackageManifest>(stream);
        }
        catch (JsonException) { return null; }
    }

    /// <summary>V1's version gate: at most 3 numeric segments, not above 03.62.00 (D6). Anything unparseable is refused.</summary>
    public static bool IsSupportedVersion(string? version)
    {
        if (string.IsNullOrWhiteSpace(version)) return false;
        var segments = version.Split('.');
        if (segments.Length > 3) return false;
        int[] multipliers = [10000, 100, 1];
        var value = 0;
        for (var i = 0; i < segments.Length; i++)
        {
            if (!int.TryParse(segments[i], out var n)) return false;
            value += n * multipliers[i];
        }
        return value <= 36200;
    }
}
