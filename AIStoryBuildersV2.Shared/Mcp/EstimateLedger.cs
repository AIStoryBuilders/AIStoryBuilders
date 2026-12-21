using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AIStoryBuildersV2.Shared.Mcp;

/// <summary>
/// Paid MCP tools need an estimate first (MC-D4). An id is tied to the tool and its arguments, works once and lasts
/// ten minutes (Batch-Media-And-MCP-Plan §6.6).
/// </summary>
public sealed class EstimateLedger(TimeProvider? clock = null)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    public const string IdArgument = "estimateId";
    readonly TimeProvider _clock = clock ?? TimeProvider.System;
    readonly ConcurrentDictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    sealed record Entry(string Tool, string Hash, DateTimeOffset Expires, IReadOnlyDictionary<string, long> Counts);

    public static string RedeemError(string tool) => $"Get a new estimate: call {tool} again without estimateId.";
    public const string CostsChanged = "Costs changed: get a new estimate.";

    /// <summary>Remembers an estimate and returns its id.</summary>
    public string Issue(string tool, JsonElement args, IReadOnlyDictionary<string, long> counts)
    {
        Sweep();
        var id = "e-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();
        _entries[id] = new(tool, Hash(args), _clock.GetUtcNow() + Lifetime, counts);
        return id;
    }

    /// <summary>Uses up the id. False when it is unknown, used, expired, for another tool or other arguments.</summary>
    public bool TryRedeem(string tool, JsonElement args, string? id, out IReadOnlyDictionary<string, long> counts)
    {
        counts = new Dictionary<string, long>();
        if (string.IsNullOrEmpty(id) || !_entries.TryRemove(id, out var entry)) return false;
        if (entry.Tool != tool || entry.Hash != Hash(args) || entry.Expires < _clock.GetUtcNow()) return false;
        counts = entry.Counts;
        return true;
    }

    /// <summary>True when any count went up since the estimate (the story, keys or another job may have changed).</summary>
    public static bool Rose(IReadOnlyDictionary<string, long> before, IReadOnlyDictionary<string, long> now) =>
        now.Any(n => n.Value > before.GetValueOrDefault(n.Key));

    void Sweep()
    {
        var now = _clock.GetUtcNow();
        foreach (var (id, e) in _entries) if (e.Expires < now) _entries.TryRemove(id, out _);
    }

    /// <summary>The arguments without the id, with keys sorted, so the order a client sends them in doesn't matter.</summary>
    static string Hash(JsonElement args)
    {
        var node = JsonNode.Parse(args.ValueKind == JsonValueKind.Undefined ? "{}" : args.GetRawText()) as JsonObject ?? [];
        var sorted = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (key, value) in node) if (key != IdArgument) sorted[key] = value?.ToJsonString() ?? "null";
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(sorted))));
    }
}
