using System.Text.Json;
using AIStoryBuildersV2.Shared.Stories;

namespace AIStoryBuildersV2.Shared.Media;

/// <summary>A character, location or timeline was renamed, and its files and paragraphs are already updated (SM5).</summary>
public sealed record EntityRename(string Title, MediaEntityKind Kind, string OldName, string NewName);

/// <summary>Some section files could not be read, so matching media to sections would lose track of them (§5.3).</summary>
public sealed class SectionsUnreadableException() : IOException("Some sections could not be read. Try again in a moment.");

/// <summary>
/// Owns media.json for the open story. Every change runs through one lock: renames first, then the change, then the save.
/// Scoped, so it lives as long as the web view; StoryWorkspace injects it, so it exists while a story is open.
/// </summary>
public sealed class MediaIndexService : IDisposable
{
    readonly IMediaStore _store;
    readonly AIStoryBuildersService _stories;
    readonly LogService _log;
    readonly SemaphoreSlim _gate = new(1, 1);
    readonly Queue<EntityRename> _renames = new();
    MediaIndex? _index;
    bool _unsaved;

    public MediaIndexService(IMediaStore store, AIStoryBuildersService stories, LogService log)
    {
        (_store, _stories, _log) = (store, stories, log);
        _stories.EntityRenamed += OnRenamed;
    }

    /// <summary>The title of the story whose index changed.</summary>
    public event Action<string>? Changed;

    void OnRenamed(EntityRename rename)
    {
        lock (_renames) _renames.Enqueue(rename);
    }

    /// <summary>The index, matched to the story's current sections.</summary>
    public async Task<MediaIndex> ReconcileAsync(Story story, CancellationToken ct = default)
    {
        var changed = false;
        var index = await LockedAsync(story.Title, async index =>
        {
            var paragraphs = ReadParagraphs(story, out var unreadable);
            if (unreadable) return index;
            changed = MediaReconciler.Reconcile(index, paragraphs).Changed || _unsaved;
            if (changed) await SaveAsync(index, null, ct);
            return index;
        }, ct);
        if (changed) Changed?.Invoke(story.Title);
        return index;
    }

    /// <summary>As <see cref="ReconcileAsync"/>, but refuses when a section can't be read. Jobs use it before they spend money.</summary>
    public async Task<MediaIndex> ReconcileStrictAsync(Story story, CancellationToken ct = default)
    {
        ReadParagraphs(story, out var unreadable);
        if (unreadable) throw new SectionsUnreadableException();
        return await ReconcileAsync(story, ct);
    }

    /// <summary>Changes the index and saves it.</summary>
    public async Task UpdateAsync(string title, Action<MediaIndex> change, CancellationToken ct = default)
    {
        await LockedAsync(title, async index =>
        {
            change(index);
            await SaveAsync(index, change, ct);
            return index;
        }, ct);
        Changed?.Invoke(title);
    }

    /// <summary>Stores a new file, then points the index at it. The old file stays until "Delete unused files".</summary>
    public async Task AddAssetAsync(string title, string owner, MediaBytes media, string inputHash, double? seconds,
                                    Func<MediaIndex, MediaSlot> slot, CancellationToken ct = default)
    {
        var ext = MediaFile.ExtensionFor(media.MimeType) ?? throw new InvalidDataException("The provider returned an unsupported file type.");
        if (!MediaFile.MatchesContent(ext, media.Data)) throw new InvalidDataException("The provider returned a damaged file.");
        // It has been paid for by now, so a cancel must not lose it.
        var file = MediaFile.New(MediaFolder.Assets, ext);
        await _store.WriteAsync(title, file, new MemoryStream(media.Data), CancellationToken.None);
        var note = JsonSerializer.SerializeToUtf8Bytes(new AssetNote(owner, inputHash, ext, seconds), MediaJson.Compact);
        await _store.WriteAsync(title, file with { Ext = "json" }, new MemoryStream(note), CancellationToken.None);
        await UpdateAsync(title, i =>
        {
            var s = slot(i);
            (s.AssetId, s.Ext, s.InputHash, s.Seconds, s.LastError) = (file.Id, ext, inputHash, seconds, null);
        }, CancellationToken.None);
    }

    /// <summary>Gives unplaced media to a section. Only empty places are filled; anything left stays unplaced.</summary>
    public Task ReattachAsync(string title, string unplacedKey, CurrentParagraph target, CancellationToken ct = default) => UpdateAsync(title, index =>
    {
        if (index.Paragraphs.FirstOrDefault(p => p.Key == unplacedKey && !p.Placed) is not { } lost) return;
        if (index.At(target.Chapter, target.Sequence) is not { } to)
        {
            (lost.Placed, lost.Chapter, lost.Sequence) = (true, target.Chapter, target.Sequence);
            (lost.TextHash, lost.SourceText) = (MediaHash.OfText(target.Text), target.Text);
            return;
        }
        // A section that already has a picture swaps with the unplaced one, so the author gets what they asked for and nothing is lost.
        foreach (var style in lost.Images.Where(x => x.Value.AssetId is not null).Select(x => x.Key).ToList())
        {
            Swap(lost.Images, to.Images, style);
            Swap(lost.Clips, to.Clips, style);
            SwapParts(lost.MoreClips, to.MoreClips, style);
            SwapParts(lost.LipSync, to.LipSync, style);
            SwapParts(lost.LipReplies, to.LipReplies, style);
        }
        if (lost.Prompt is not null) (to.Prompt, lost.Prompt) = (lost.Prompt, to.Prompt);
        if (to.Speech?.AssetId is null && lost.Speech is not null) (to.Speech, to.Timing, lost.Speech, lost.Timing) = (lost.Speech, lost.Timing, null, null);
        // What waits now belongs to the section it was taken from, so the author sees that section's words beside it.
        if (lost.Images.Values.Any(s => s.AssetId is not null)) (lost.TextHash, lost.SourceText, lost.Script) = (to.TextHash, to.SourceText, null);
        if (!lost.HasMedia) index.Paragraphs.Remove(lost);
    }, ct);

    static void SwapParts<T>(Dictionary<ImageStyle, T> a, Dictionary<ImageStyle, T> b, ImageStyle style) where T : class, System.Collections.ICollection
    {
        var (x, y) = (a.GetValueOrDefault(style), b.GetValueOrDefault(style));
        if (y is { Count: > 0 }) a[style] = y; else a.Remove(style);
        if (x is { Count: > 0 }) b[style] = x; else b.Remove(style);
    }

    static void Swap(Dictionary<ImageStyle, MediaSlot> a, Dictionary<ImageStyle, MediaSlot> b, ImageStyle style)
    {
        var (x, y) = (a.GetValueOrDefault(style), b.GetValueOrDefault(style));
        if (y?.AssetId is not null) a[style] = y; else a.Remove(style);
        if (x?.AssetId is not null) b[style] = x; else b.Remove(style);
    }

    public async Task DeleteStoryMediaAsync(string title, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_index?.Title == title) (_index, _unsaved) = (null, false);
            await _store.DeleteStoryAsync(title, ct);
        }
        finally { _gate.Release(); }
        Changed?.Invoke(title);
    }

    /// <summary>Forgets the cached index, for example after an import wrote a new one.</summary>
    public void Forget() => _index = null;

    /// <summary>Files nothing points at: replaced images and the notes beside them.</summary>
    public Task<IReadOnlyList<MediaFileInfo>> FindUnusedAsync(string title, CancellationToken ct = default) =>
        LockedAsync(title, async index =>
        {
            var used = index.Slots().Select(s => s.Slot.AssetId).Concat(index.Outputs.Select(o => o.Id)).OfType<string>().ToHashSet();
            return (IReadOnlyList<MediaFileInfo>)(await _store.ListAsync(title, ct)).Where(f => !used.Contains(f.File.Id)).ToList();
        }, ct);

    /// <summary>Every section with its text, in story order.</summary>
    public List<CurrentParagraph> ReadParagraphs(Story story, out bool unreadable)
    {
        unreadable = false;
        var result = new List<CurrentParagraph>();
        foreach (var chapter in _stories.GetChapters(story))
        {
            unreadable |= _stories.HasUnreadableParagraphs(chapter);
            result.AddRange(_stories.GetParagraphs(chapter).Select(p => new CurrentParagraph(chapter.Sequence, p.Sequence, p.ParagraphContent ?? "")));
        }
        return result;
    }

    async Task<T> LockedAsync<T>(string title, Func<MediaIndex, Task<T>> action, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_index?.Title != title)
            {
                _unsaved = false;
                _index = await LoadAsync(title, ct);
            }
            ApplyRenames(_index);
            return await action(_index);
        }
        finally { _gate.Release(); }
    }

    void ApplyRenames(MediaIndex index)
    {
        lock (_renames)
        {
            while (_renames.TryDequeue(out var r))
            {
                if (r.Title != index.Title) continue;
                Apply(index, r);
                _unsaved = true;
            }
        }
    }

    /// <summary>
    /// Follows a rename. A character's name also changes in the stored text, so images aren't flagged. Speech that says the
    /// name is out of date afterwards, correctly: the words changed.
    /// </summary>
    internal static void Apply(MediaIndex index, EntityRename r)
    {
        foreach (var s in index.Sheets)
        {
            if (s.Kind == r.Kind && s.Name == r.OldName) s.Name = r.NewName;
            if (r.Kind == MediaEntityKind.Timeline && s.Timeline == r.OldName) s.Timeline = r.NewName;
        }
        if (r.Kind != MediaEntityKind.Character) return;
        foreach (var v in index.Voices.Where(v => v.Character == r.OldName)) v.Character = r.NewName;
        foreach (var p in index.Paragraphs)
        {
            var before = p.TextHash;
            p.SourceText = AIStoryBuildersService.ReplaceCharacterNameInProse(p.SourceText, r.OldName, r.NewName);
            p.TextHash = MediaHash.OfText(p.SourceText);
            // The image already shows this prompt's scene, so its text stays and only the hash follows.
            if (p.Prompt?.TextHash == before) p.Prompt.TextHash = p.TextHash;
            if (p.Script is not { } script) continue;
            if (script.TextHash == before) script.TextHash = p.TextHash;
            foreach (var n in script.Speakers.Where(s => s.Value == r.OldName).Select(s => s.Key).ToList()) script.Speakers[n] = r.NewName;
        }
    }

    async Task<MediaIndex> LoadAsync(string title, CancellationToken ct)
    {
        var index = Parse(await _store.ReadIndexAsync(title, ct), title);
        await AdoptAsync(index, ct);
        return index;
    }

    MediaIndex Parse(string? json, string title)
    {
        MediaIndex? index = null;
        try { index = json is null ? null : JsonSerializer.Deserialize<MediaIndex>(json, MediaJson.Options); }
        catch (JsonException) { _log.WriteToLog("Media: media.json can't be read; starting a new one."); }
        index ??= new();
        index.Title = title;
        return index;
    }

    /// <summary>Links files that were stored, and paid for, but whose index save never happened.</summary>
    async Task AdoptAsync(MediaIndex index, CancellationToken ct)
    {
        var files = await _store.ListAsync(index.Title, ct);
        var used = index.Slots().Select(s => s.Slot.AssetId).OfType<string>().ToHashSet();
        foreach (var note in files.Where(f => f.File is { Ext: "json", Folder: MediaFolder.Assets } && !used.Contains(f.File.Id)))
        {
            try
            {
                await using var stream = await _store.OpenReadAsync(index.Title, note.File, ct);
                if (await JsonSerializer.DeserializeAsync<AssetNote>(stream, MediaJson.Options, ct) is not { } n) continue;
                if (!files.Any(f => f.File.Id == note.File.Id && f.File.Ext == n.Ext)) continue;
                if (FindOrCreateSlot(index, n.Owner) is not { AssetId: null } slot) continue;
                (slot.AssetId, slot.Ext, slot.InputHash, slot.Seconds, slot.LastError) = (note.File.Id, n.Ext, n.InputHash, n.Seconds, null);
                _unsaved = true;
            }
            catch (Exception ex) when (ex is JsonException or IOException) { /* An unreadable note only means the file stays unused. */ }
        }
    }

    /// <summary>The slot an owner name refers to. Its sheet or section must still be in the index.</summary>
    static MediaSlot? FindOrCreateSlot(MediaIndex index, string owner)
    {
        if (index.Slots().FirstOrDefault(s => s.Owner == owner).Slot is { } found) return found;
        var parts = JsonSerializer.Deserialize<string[]>(owner, MediaJson.Options) ?? [];
        if (parts is ["sheet", ..])
        {
            foreach (var sheet in index.Sheets)
                foreach (var style in Enum.GetValues<ImageStyle>())
                    if (MediaIndex.Owners.Sheet(sheet.Key, style) == owner) return sheet.Images[style] = new();
            return null;
        }
        if (parts.Length < 2 || index.Paragraphs.FirstOrDefault(p => p.Key == parts[1]) is not { } entry) return null;
        return parts switch
        {
            ["speech", _] => entry.Speech = new(),
            ["image", _, var s] when Enum.TryParse<ImageStyle>(s, out var style) => entry.Images[style] = new(),
            ["clip", _, var s] when Enum.TryParse<ImageStyle>(s, out var style) => entry.Clips[style] = new(),
            ["clip", _, var s, var n] when Enum.TryParse<ImageStyle>(s, out var style) && int.TryParse(n, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var part) && part is > 0 and <= MediaConstants.MaxClipParts
                => entry.ClipSlot(style, part),
            ["lips", _, var s, var n] when Enum.TryParse<ImageStyle>(s, out var style) && int.TryParse(n, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var part) && part is >= 0 and <= MediaConstants.MaxClipParts
                => entry.LipSlot(style, part),
            ["reply", _, var s, var at] when Enum.TryParse<ImageStyle>(s, out var style) => entry.LipReplySlot(style, at),
            _ => null,
        };
    }

    async Task SaveAsync(MediaIndex index, Action<MediaIndex>? change, CancellationToken ct)
    {
        _unsaved = true;
        if (await _store.ReadIndexAsync(index.Title, ct) is { } stored && Parse(stored, index.Title) is var other && other.Revision > index.Revision)
        {
            // Another browser tab saved first: take its version and make the same change again.
            if (change is null) index.Revision = other.Revision;
            else
            {
                change(other);
                index = _index = other;
            }
        }
        index.Revision++;
        await _store.WriteIndexAsync(index.Title, JsonSerializer.Serialize(index, MediaJson.Options), ct);
        _unsaved = false;
    }

    public void Dispose() => _stories.EntityRenamed -= OnRenamed;

    internal sealed record AssetNote(string Owner, string InputHash, string Ext, double? Seconds);
}
