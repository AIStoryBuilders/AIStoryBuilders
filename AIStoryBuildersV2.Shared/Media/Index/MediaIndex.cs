using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AIStoryBuildersV2.Shared.Media;

public enum ImageStyle { Sketch, Cartoon, Realistic }
public enum MediaEntityKind { Character, Location, Timeline }
public enum MediaOrigin { User, Guessed }
public enum MediaFailureState { Refused, Failed }
public enum MediaOutputKind { Audiobook, Video }

/// <summary>media.json: everything the app knows about a story's media (Docs/File-Formats.md, SM §6.3). Unknown properties survive a save.</summary>
public sealed class MediaIndex
{
    public int Version { get; set; } = MediaConstants.IndexVersion;
    public int Revision { get; set; }
    public string Title { get; set; } = "";
    public ImageStyle ActiveStyle { get; set; } = ImageStyle.Sketch;
    public VoiceChoice? NarratorVoice { get; set; }

    /// <summary>The narrators chosen for other providers, so trying one out and going back keeps the cast.</summary>
    public List<VoiceChoice> OtherNarratorVoices { get; set; } = [];

    /// <summary>One entry for each character and provider.</summary>
    public List<CharacterVoice> Voices { get; set; } = [];
    public List<MediaSheet> Sheets { get; set; } = [];
    public List<ParagraphMedia> Paragraphs { get; set; } = [];
    public List<MediaOutput> Outputs { get; set; } = [];
    [JsonExtensionData] public Dictionary<string, JsonElement>? Extra { get; set; }

    [JsonIgnore] public bool IsEmpty => Sheets.Count == 0 && Outputs.Count == 0 && Paragraphs.All(p => !p.HasMedia);

    public ParagraphMedia? At(int chapter, int sequence) => Paragraphs.FirstOrDefault(p => p.Placed && p.Chapter == chapter && p.Sequence == sequence);

    /// <summary>The voice chosen with this provider. null as the character is the narrator.</summary>
    public VoiceChoice? Voice(string? character, string provider) => character is not null
        ? Voices.FirstOrDefault(v => v.Character == character && v.Voice?.Provider == provider)?.Voice
        : NarratorVoice?.Provider == provider ? NarratorVoice : OtherNarratorVoices.FirstOrDefault(v => v.Provider == provider);

    /// <summary>Changes only this provider's choice.</summary>
    public void SetVoice(string? character, string provider, VoiceChoice? voice)
    {
        if (character is not null)
        {
            Voices.RemoveAll(v => v.Character == character && (v.Voice is null || v.Voice.Provider == provider));
            if (voice is not null) Voices.Add(new() { Character = character, Voice = voice });
            return;
        }
        if (NarratorVoice is { } old && old.Provider != provider)
        {
            OtherNarratorVoices.RemoveAll(v => v.Provider == old.Provider);
            OtherNarratorVoices.Add(old);
        }
        OtherNarratorVoices.RemoveAll(v => v.Provider == provider);
        NarratorVoice = voice;
    }

    public MediaSheet? Sheet(SheetKey key) => Sheets.FirstOrDefault(s => s.Key == key);

    /// <summary>The sheet for a timeline, else the default one (§5.5).</summary>
    public MediaSheet? SheetFor(MediaEntityKind kind, string name, string? timeline) =>
        (string.IsNullOrEmpty(timeline) ? null : Sheet(new(kind, name, timeline))) ?? Sheet(new(kind, name));

    /// <summary>Every slot that can point at a file in assets/, with the name written beside that file.</summary>
    public IEnumerable<(string Owner, MediaSlot Slot)> Slots()
    {
        foreach (var s in Sheets)
            foreach (var (style, slot) in s.Images) yield return (Owners.Sheet(s.Key, style), slot);
        foreach (var p in Paragraphs)
        {
            foreach (var (style, slot) in p.Images) yield return (Owners.Image(p.Key, style), slot);
            foreach (var (style, slot) in p.Clips) yield return (Owners.Clip(p.Key, style), slot);
            foreach (var (style, slots) in p.MoreClips)
                for (var i = 0; i < slots.Count; i++) yield return (Owners.Clip(p.Key, style, i + 1), slots[i]);
            if (p.Speech is { } speech) yield return (Owners.Speech(p.Key), speech);
        }
    }

    /// <summary>Names written beside each asset, so a file the index missed can be adopted after a crash (§6.5).</summary>
    public static class Owners
    {
        static string Join(params string?[] parts) => JsonSerializer.Serialize(parts, MediaJson.Compact);
        public static string Sheet(SheetKey k, ImageStyle style) => Join("sheet", k.Kind.ToString(), k.Name, k.Timeline ?? "", style.ToString());
        public static string Image(string key, ImageStyle style) => Join("image", key, style.ToString());
        /// <param name="part">0 is the first clip; later parts of a long section are 1, 2, …</param>
        public static string Clip(string key, ImageStyle style, int part = 0) =>
            part == 0 ? Join("clip", key, style.ToString()) : Join("clip", key, style.ToString(), part.ToString(System.Globalization.CultureInfo.InvariantCulture));
        public static string Speech(string key) => Join("speech", key);
    }
}

/// <param name="Timeline">null is the default sheet.</param>
public sealed record SheetKey(MediaEntityKind Kind, string Name, string? Timeline = null);

public sealed record VoiceChoice(string Provider, string VoiceId, string Name, MediaOrigin Origin);

public sealed class CharacterVoice
{
    public string Character { get; set; } = "";
    public VoiceChoice? Voice { get; set; }
}

/// <summary>One made file. A failed attempt sets <see cref="LastError"/> and never replaces the file (SM6, G9).</summary>
public sealed class MediaSlot
{
    public string? AssetId { get; set; }
    public string? Ext { get; set; }
    public string? InputHash { get; set; }
    public double? Seconds { get; set; }
    public MediaFailure? LastError { get; set; }

    [JsonIgnore] public MediaFile? File => AssetId is { } id && Ext is { } ext ? new(MediaFolder.Assets, id, ext) : null;
    public bool IsCurrent(string hash) => AssetId is not null && InputHash == hash;
}

public sealed record MediaFailure(MediaFailureState State, string InputHash, string Error);

public sealed class MediaSheet
{
    public MediaEntityKind Kind { get; set; }
    public string Name { get; set; } = "";
    public string? Timeline { get; set; }
    public string Description { get; set; } = "";
    public MediaOrigin Origin { get; set; }
    public Dictionary<ImageStyle, MediaSlot> Images { get; set; } = [];
    [JsonIgnore] public SheetKey Key => new(Kind, Name, string.IsNullOrEmpty(Timeline) ? null : Timeline);
}

public sealed class ParagraphPrompt
{
    public string Text { get; set; } = "";
    public MediaOrigin Origin { get; set; }

    /// <summary>The paragraph's text hash when the prompt was written.</summary>
    public string TextHash { get; set; } = "";
}

public sealed class SpeakerScript
{
    public string TextHash { get; set; } = "";
    public bool Edited { get; set; }

    /// <summary>Quote number to character name. A missing number is the narrator.</summary>
    public Dictionary<int, string> Speakers { get; set; } = [];
}

public sealed class ParagraphMedia
{
    public string Key { get; set; } = Guid.NewGuid().ToString("N");
    public int Chapter { get; set; }
    public int Sequence { get; set; }

    /// <summary>false: the paragraph is gone, and the media waits under Unplaced (SM6).</summary>
    public bool Placed { get; set; } = true;
    public string TextHash { get; set; } = "";
    public string SourceText { get; set; } = "";
    public ParagraphPrompt? Prompt { get; set; }
    public Dictionary<ImageStyle, MediaSlot> Images { get; set; } = [];
    public SpeakerScript? Script { get; set; }
    public MediaSlot? Speech { get; set; }
    public Dictionary<ImageStyle, MediaSlot> Clips { get; set; } = [];

    /// <summary>The second and later clips of a section longer than one clip can be. The first stays in <see cref="Clips"/>.</summary>
    public Dictionary<ImageStyle, List<MediaSlot>> MoreClips { get; set; } = [];

    /// <summary>The slot for one part of a style's clips; null when it was never made.</summary>
    public MediaSlot? ClipPart(ImageStyle style, int part) => part == 0 ? Clips.GetValueOrDefault(style)
        : MoreClips.GetValueOrDefault(style) is { } more && part - 1 < more.Count ? more[part - 1] : null;

    /// <summary>The slot for one part, made when missing.</summary>
    public MediaSlot ClipSlot(ImageStyle style, int part)
    {
        if (part == 0) return Clips.TryGetValue(style, out var first) ? first : Clips[style] = new();
        if (!MoreClips.TryGetValue(style, out var more)) MoreClips[style] = more = [];
        while (more.Count < part) more.Add(new());
        return more[part - 1];
    }

    [JsonIgnore] public bool HasMedia => Images.Values.Concat(Clips.Values).Concat(MoreClips.Values.SelectMany(m => m)).Any(s => s.AssetId is not null) || Speech?.AssetId is not null;
    [JsonIgnore] public bool HasAnything => HasMedia || Prompt is { Origin: MediaOrigin.User } || Script is { Edited: true };
    [JsonIgnore] public bool TextChanged => Prompt is { } p && p.TextHash != TextHash;
}

public sealed class MediaOutput
{
    public string Id { get; set; } = "";
    public MediaOutputKind Kind { get; set; }
    public string FileName { get; set; } = "";
    public string Ext { get; set; } = "";
    public double Seconds { get; set; }
    public long Bytes { get; set; }
    public DateTimeOffset CreatedUtc { get; set; }
    /// <summary>Set by Create all media, for example "everything:c2:Cartoon:audio". A newer file in the same group replaces an older one.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public string? Group { get; set; }
    [JsonIgnore] public MediaFile File => new(MediaFolder.Outputs, Id, Ext);
}

public static class MediaJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DictionaryKeyPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };
    public static readonly JsonSerializerOptions Compact = new(Options) { WriteIndented = false };
}
