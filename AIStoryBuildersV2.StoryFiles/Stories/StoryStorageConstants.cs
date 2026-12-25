namespace AIStoryBuildersV2.Shared.Stories;

public static class StoryStorageConstants
{
    public const string KeyPrefix = "asb2:";
    public const string StoriesIndexKey = KeyPrefix + "stories";
    public static string ZipKey(string title) => KeyPrefix + "story:" + title;
    public const string LogKey = KeyPrefix + "log";
    public const string SettingsKey = KeyPrefix + "settings";
    public const string BrowserGuidKey = KeyPrefix + "guid";
    public const int SaveDebounceMs = 1500;
    public const long AssumedQuotaBytes = 5_000_000;
    public const double WarnAtFraction = 0.8;
    public const long MaxStybldImportBytes = 50L * 1024 * 1024;
    public const long MaxManuscriptImportBytes = 50L * 1024 * 1024;

    /// <summary>The fixed format version written to .stybld manifests (D6). It is V1's version.</summary>
    public const string StybldFormatVersion = "03.62.00";
    public const string KnowledgeBaseFolderName = "KnowledgeBase";
}
