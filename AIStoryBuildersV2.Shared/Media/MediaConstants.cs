using AIStoryBuildersV2.Shared.Stories;

namespace AIStoryBuildersV2.Shared.Media;

/// <summary>Fixed values of the story media feature (Docs/Contracts.md, SM §6.1).</summary>
public static class MediaConstants
{
    public const int IndexVersion = 1;
    public const string PackageExtension = ".stybldmedia";

    /// <summary>50000 under V1's and 4.0's version gate, which accepts at most 36200. Earlier versions therefore refuse it (SM1).</summary>
    public const string PackageManifestVersion = "05.00.00";
    public const string PackageFormat = "stybldmedia";
    public const int PackageFormatVersion = 1;

    /// <summary>A sibling of the stories root, so nothing is ever added to a story folder (SM2, SM3).</summary>
    public const string DesktopRootFolder = "AIStoryBuildersMedia";
    public const string UrlPrefix = "/_asb-media/";
    public const string BrowserSettingsKey = StoryStorageConstants.KeyPrefix + "media-settings";

    public const double EditSimilarity = 0.35;
    public const int MaxPromptChars = 2000;
    public const int MaxSheetDescriptionChars = 1500;
    public const int ImageConcurrency = 2;
    public const int SpeechConcurrency = 2;
    public const int AssistConcurrency = 4;
    public const int MaxFailuresInARow = 3;
    public const int RequestTimeoutMinutes = 10;
    public const int Max429Waits = 3;
    public const int MaxRetryAfterSeconds = 60;

    /// <summary>ElevenLabs works on at most two lip syncs of a workspace at once.</summary>
    public const int LipSyncConcurrency = 2;
    public const int LipSyncTimeoutMinutes = 30;
    /// <summary>How often looking at a lip sync, or downloading it, may go wrong before giving up. Both are free.</summary>
    public const int LipSyncLostLooks = 5;
    public const int MinClipSeconds = 3;
    public const int MaxClipSeconds = 10;

    /// <summary>The highest clip number read back from a file's owner. Not a limit on spending: the confirmed seconds are (SM28).</summary>
    public const int MaxClipParts = 500;
}
