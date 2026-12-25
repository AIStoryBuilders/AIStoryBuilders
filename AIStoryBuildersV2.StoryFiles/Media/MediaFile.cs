using System.Text.RegularExpressions;

namespace AIStoryBuildersV2.Shared.Media;

public enum MediaFolder { Assets, Outputs }

/// <summary>A media file. IDs are 32 hex digits and extensions come from a short list, so a path can't be forged (§9).</summary>
public sealed partial record MediaFile(MediaFolder Folder, string Id, string Ext)
{
    [GeneratedRegex("^[0-9a-f]{32}\\z")] private static partial Regex IdPattern();
    static readonly string[] Extensions = ["jpg", "png", "webp", "wav", "mp4", "m4a", "webm", "json"];

    public bool IsValid => IdPattern().IsMatch(Id) && Extensions.Contains(Ext) && Enum.IsDefined(Folder);
    public string FileName => Id + "." + Ext;
    public string FolderName => Folder == MediaFolder.Assets ? "assets" : "outputs";
    public static MediaFile New(MediaFolder folder, string ext) => new(folder, Guid.NewGuid().ToString("N"), ext);

    public static MediaFile? Parse(string folder, string fileName)
    {
        var dot = fileName.IndexOf('.');
        if (dot <= 0 || folder is not ("assets" or "outputs")) return null;
        var file = new MediaFile(folder == "assets" ? MediaFolder.Assets : MediaFolder.Outputs, fileName[..dot], fileName[(dot + 1)..]);
        return file.IsValid ? file : null;
    }

    public string ContentType => Ext switch
    {
        "jpg" => "image/jpeg",
        "png" => "image/png",
        "webp" => "image/webp",
        "wav" => "audio/wav",
        "mp4" => "video/mp4",
        "m4a" => "audio/mp4",
        "webm" => "video/webm",
        _ => "application/json",
    };

    public static string? ExtensionFor(string mimeType) => mimeType.Split(';')[0].Trim().ToLowerInvariant() switch
    {
        "image/jpeg" or "image/jpg" => "jpg",
        "image/png" => "png",
        "image/webp" => "webp",
        "audio/wav" or "audio/x-wav" or "audio/wave" => "wav",
        "video/mp4" => "mp4",
        _ => null,
    };

    /// <summary>Whether a file starts the way its extension says. Imported packages and provider replies are untrusted.</summary>
    public static bool MatchesContent(string ext, ReadOnlySpan<byte> head) => ext switch
    {
        "jpg" => head.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF]),
        "png" => head.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47]),
        "webp" => head.Length >= 12 && head.StartsWith("RIFF"u8) && head[8..].StartsWith("WEBP"u8),
        "wav" => head.Length >= 12 && head.StartsWith("RIFF"u8) && head[8..].StartsWith("WAVE"u8),
        "mp4" or "m4a" => head.Length >= 8 && head[4..].StartsWith("ftyp"u8),
        "webm" => head.StartsWith((ReadOnlySpan<byte>)[0x1A, 0x45, 0xDF, 0xA3]),
        _ => false,
    };
}
