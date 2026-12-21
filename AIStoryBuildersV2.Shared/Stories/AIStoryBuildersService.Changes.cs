namespace AIStoryBuildersV2.Shared.Stories;

/// <summary>What a change made outside the open view touched, so the view knows what to load again.</summary>
public enum StoryChangeKind { Story, Chapters, Sections, Characters, Locations, Timelines, KnowledgeBase, Deleted, Created }

public partial class AIStoryBuildersService
{
    /// <summary>Raised after a change made outside the UI, such as by an MCP client (Batch-Media-And-MCP-Plan §6.8).</summary>
    public event Action<string, StoryChangeKind>? StoryChanged;

    public void RaiseStoryChanged(string title, StoryChangeKind kind) => StoryChanged?.Invoke(title, kind);
}
