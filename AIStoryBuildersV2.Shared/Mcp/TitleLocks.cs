using System.Collections.Concurrent;

namespace AIStoryBuildersV2.Shared.Mcp;

/// <summary>One MCP edit at a time per story (MC-D9). A caller that waits too long is told the story is busy.</summary>
public sealed class TitleLocks
{
    public static readonly TimeSpan DefaultWait = TimeSpan.FromSeconds(30);
    readonly ConcurrentDictionary<string, SemaphoreSlim> _locks = new(StringComparer.OrdinalIgnoreCase);

    public TimeSpan Wait { get; init; } = DefaultWait;

    /// <exception cref="McpToolException">The story stayed busy for longer than <see cref="Wait"/>.</exception>
    public async Task<IDisposable> TakeAsync(string title, CancellationToken ct = default)
    {
        var gate = _locks.GetOrAdd(title, _ => new SemaphoreSlim(1, 1));
        if (!await gate.WaitAsync(Wait, ct)) throw new McpToolException("Story busy, try again.");
        return new Release(gate);
    }

    sealed class Release(SemaphoreSlim gate) : IDisposable
    {
        int _done;
        public void Dispose() { if (Interlocked.Exchange(ref _done, 1) == 0) gate.Release(); }
    }
}

/// <summary>A message for the MCP caller. The catalog turns it into an error result.</summary>
public sealed class McpToolException(string message) : Exception(message);
