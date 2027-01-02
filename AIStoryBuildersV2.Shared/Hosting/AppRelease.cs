namespace AIStoryBuildersV2.Shared.Hosting;

/// <summary>
/// The product version people see. It is separate from <c>StoryStorageConstants.StybldFormatVersion</c>, which stays at V1's
/// 03.62.00 because it is written to every .stybld and compared by older apps (D6).
/// </summary>
public static class AppRelease
{
    public const string Version = "5.2.2";
}
