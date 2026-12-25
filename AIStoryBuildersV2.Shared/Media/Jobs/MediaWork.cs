using AIStoryBuildersV2.Shared.Stories;

namespace AIStoryBuildersV2.Shared.Media;

/// <summary>A story as it was when a job started, with the facts that prompts and hashes are built from.</summary>
public sealed class MediaWork
{
    public required Story Story { get; init; }
    public required MediaIndex Index { get; init; }
    public required IReadOnlyList<Section> Sections { get; init; }
    public string Title => Story.Title;
    /// <summary>The style images and clips are made in. The job's own, or the story's active style.</summary>
    public ImageStyle Style { get; init; }

    public sealed record Section(Chapter Chapter, Paragraph Paragraph, string Text, string Previous)
    {
        public int ChapterNumber => Chapter.Sequence;
        public int Sequence => Paragraph.Sequence;
        public string? Timeline => Blank(Paragraph.Timeline?.TimelineName);
        public string? Location => Blank(Paragraph.Location?.LocationName);
        public IReadOnlyList<string> Characters { get; } = [.. (Paragraph.Characters ?? []).Select(c => c.CharacterName?.Trim() ?? "").Where(n => n.Length > 0).Distinct()];
        static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
    }

    public static MediaWork Load(Story story, MediaIndex index, AIStoryBuildersService stories, ImageStyle? style = null)
    {
        var sections = new List<Section>();
        var previous = "";
        foreach (var chapter in story.Chapter.OrderBy(c => c.Sequence))
            foreach (var p in (chapter.Paragraph ?? []).OrderBy(p => p.Sequence))
            {
                var text = p.ParagraphContent ?? "";
                if (MediaHash.Normalize(text).Length == 0) continue;
                sections.Add(new(chapter, p, text, previous));
                previous = text;
            }
        return new() { Story = story, Index = index, Sections = sections, Style = style ?? index.ActiveStyle };
    }

    public ParagraphMedia? Entry(Section s) => Index.At(s.ChapterNumber, s.Sequence);

    // Facts

    public string FactsOf(SheetKey key) => key.Kind switch
    {
        MediaEntityKind.Character => CharacterFacts(key.Name, key.Timeline),
        MediaEntityKind.Location => string.Join(" ", (Story.Location?.FirstOrDefault(l => l.LocationName == key.Name)?.LocationDescription ?? [])
            .Where(d => Fits(d.Timeline?.TimelineName, key.Timeline)).Select(d => d.Description)),
        _ => Story.Timeline?.FirstOrDefault(t => t.TimelineName == key.Name)?.TimelineDescription ?? "",
    };

    /// <summary>Looks first, because that is what a picture needs.</summary>
    public string CharacterFacts(string name, string? timeline) =>
        string.Join(" ", (Story.Character?.FirstOrDefault(c => c.CharacterName == name)?.CharacterBackground ?? [])
            .Where(b => Fits(b.Timeline?.TimelineName, timeline)).OrderBy(b => b.Type == "Appearance" ? 0 : 1).Select(b => b.Description));

    static bool Fits(string? own, string? wanted) => string.IsNullOrEmpty(wanted) || string.IsNullOrEmpty(own) || own == wanted;

    public string StoryFacts => $"{Story.Title}. {Story.Style}. {Story.Synopsis}";

    public IEnumerable<SheetKey> AllSheetKeys() =>
    [
        .. (Story.Character ?? []).Select(c => new SheetKey(MediaEntityKind.Character, c.CharacterName)),
        .. (Story.Location ?? []).Select(l => new SheetKey(MediaEntityKind.Location, l.LocationName)),
        .. (Story.Timeline ?? []).Select(t => new SheetKey(MediaEntityKind.Timeline, t.TimelineName)),
    ];

    /// <summary>The sheets a section's image uses: its characters, its location, its timeline (§5.5).</summary>
    public IEnumerable<SheetKey> SheetsFor(Section s)
    {
        var known = AllSheetKeys().ToHashSet();
        var wanted = s.Characters.Select(c => new SheetKey(MediaEntityKind.Character, c)).ToList();
        if (s.Location is { } place) wanted.Add(new(MediaEntityKind.Location, place));
        if (s.Timeline is { } time) wanted.Add(new(MediaEntityKind.Timeline, time));
        foreach (var key in wanted.Where(known.Contains))
            yield return Index.SheetFor(key.Kind, key.Name, s.Timeline)?.Key ?? key;
    }

    // Hashes and prompts (§6.4, §6.6)

    public static string StyleLine(ImageStyle style) => style switch
    {
        ImageStyle.Sketch => "Black and white pencil storyboard sketch, loose lines, simple shading, film framing.",
        ImageStyle.Cartoon => "Colourful cartoon illustration, clean outlines, flat shading, expressive faces.",
        _ => "Photorealistic cinematic still, natural light, shallow depth of field.",
    };

    public static string SheetPrompt(MediaSheet sheet, ImageStyle style) => StyleLine(style) + " " + (sheet.Kind switch
    {
        MediaEntityKind.Character => $"Character reference sheet of one person, {sheet.Name}: full body, front view and side view, plain background.",
        MediaEntityKind.Location => $"Reference picture of a place, {sheet.Name}: wide view, no people.",
        _ => $"Reference picture that shows the look of a time, {sheet.Name}: typical scene with its light, weather, clothes and objects.",
    }) + " " + sheet.Description + " No text, captions or watermarks.";

    /// <summary>
    /// Without these limits a real model cut to a second shot, and coloured in a black and white sketch halfway. The wording isn't
    /// part of <see cref="ClipHash"/>, so changing it doesn't make anyone pay for their clips again.
    /// </summary>
    /// <param name="shot">When each person speaks. Never what they say: the model would act out its own reading of the words (SM27).</param>
    /// <param name="action">What happens in a shot without speech, for a section told in several clips.</param>
    /// <param name="continues">The picture is the last frame of the clip before it, not the section's own.</param>
    public static string MotionPrompt(string prompt, ImageStyle style, Shot? shot = null, string action = "", bool continues = false)
    {
        var text = (continues
                ? "This picture is the last frame of the previous clip. Continue from it as one continuous shot: no cuts, no jump back, no new camera angle. "
                : "Animate this exact picture as one continuous shot: no cuts, no new camera angle. Gentle, natural movement of what is already in the picture. ")
            + "The camera is locked on a tripod: no zoom, no push in, no pan, no reframing. Everything in the background stays at the same place and size, and nobody leaves the frame. "
            + "Every frame keeps the picture's drawing style, colours, people, faces and clothes."
            + (style == ImageStyle.Sketch ? " It is a black and white pencil drawing from the first frame to the last, in shades of grey only, with no colour at any time." : "")
            + (WithoutQuotes(prompt) is { Length: > 0 } p ? " The scene: " + p : "");
        if (shot is { HasDialogue: true })
            foreach (var cue in shot.Cues)
            {
                var from = Math.Max(cue.Start - shot.Start, 0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
                var to = Math.Min(cue.End - shot.Start, shot.Seconds).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
                text += $" From {from}s to {to}s, " + (cue.Quote is null
                    ? "nobody talks and all lips stay closed." + Action(cue.Text)
                    : $"{cue.Speaker ?? "the person speaking"} talks quietly with natural mouth movement; everyone else listens with closed lips.");
            }
        else text += " Nobody talks and all lips stay closed." + Action(shot is { Cues.Count: > 0 } ? string.Join(' ', shot.Cues.Select(c => c.Text)) : action);
        return text + " No audible words, no music, no on-screen text.";

        static string Action(string text) => WithoutQuotes(text) is { Length: > 0 } a ? " Action: " + a + (char.IsPunctuation(a[^1]) ? "" : ".") : "";
    }

    /// <summary>The text without anything between quotation marks. Empty when no words are left.</summary>
    static string WithoutQuotes(string text)
    {
        var rest = string.Join(' ', DialogueSplitter.Split(text).Where(p => p.Quote is null).SelectMany(p => p.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));
        return rest.Any(char.IsLetterOrDigit) ? rest : "";
    }

    /// <summary>Splits a passage into <paramref name="count"/> consecutive parts of about equal length, at sentence ends where it can.</summary>
    public static IReadOnlyList<string> Beats(string text, int count)
    {
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (count <= 1 || words.Length == 0) return [string.Join(' ', words)];
        var sentences = System.Text.RegularExpressions.Regex.Split(string.Join(' ', words), @"(?<=[.!?…][""”’']?)\s+").Where(x => x.Length > 0).ToList();
        // Too few sentences to share out: split by words instead.
        var units = sentences.Count >= count ? sentences : [.. words];
        var total = units.Sum(u => u.Split(' ').Length);
        var beats = new List<string>();
        var current = new List<string>();
        var done = 0;
        for (var i = 0; i < units.Count; i++)
        {
            current.Add(units[i]);
            done += units[i].Split(' ').Length;
            var left = units.Count - i - 1;
            var needed = count - beats.Count - 1;
            if (needed > 0 && (done >= total * (beats.Count + 1) / (double)count || left == needed))
            {
                beats.Add(string.Join(' ', current));
                current.Clear();
            }
        }
        beats.Add(string.Join(' ', current));
        return beats;
    }

    public static string SheetHash(IImageClient client, MediaSheet sheet, ImageStyle style) =>
        MediaHash.Of("sheet", client.Signature, style.ToString(), sheet.Kind.ToString(), sheet.Name, sheet.Description);

    /// <summary>Which sheets go along as pictures; the rest are described in words.</summary>
    public (List<MediaSheet> Pictures, List<MediaSheet> Words) References(Section s, IImageClient client)
    {
        var (pictures, words, people) = (new List<MediaSheet>(), new List<MediaSheet>(), 0);
        foreach (var sheet in SheetsFor(s).Select(Index.Sheet).OfType<MediaSheet>())
        {
            var fits = sheet.Images.GetValueOrDefault(Style)?.AssetId is not null && pictures.Count < client.MaxReferences
                       && (sheet.Kind != MediaEntityKind.Character || people < client.MaxCharacterReferences);
            (fits ? pictures : words).Add(sheet);
            if (fits && sheet.Kind == MediaEntityKind.Character) people++;
        }
        return (pictures, [.. words.Where(w => w.Description.Length > 0)]);
    }

    public string ImagePrompt(string prompt, List<MediaSheet> pictures, List<MediaSheet> words)
    {
        var text = StyleLine(Style) + " " + prompt.Trim();
        if (pictures.Count > 0) text += " Match these references: " + string.Join(", ", pictures.Select((p, i) => $"image {i + 1} is {p.Name}")) + ".";
        if (words.Count > 0) text += " " + string.Join(" ", words.Select(w => $"{w.Name}: {w.Description}"));
        return text + " No text, captions or watermarks.";
    }

    public string ImageHash(Section s, string prompt, IImageClient client)
    {
        var (pictures, words) = References(s, client);
        return MediaHash.Of(["image", client.Signature, Style.ToString(), prompt.Trim(),
            .. pictures.Select(p => p.Images[Style].AssetId), "|", .. words.Select(w => w.Name + w.Description)]);
    }

    /// <summary>A prompt the author wrote stays. A guessed one is written again when its section changed.</summary>
    public bool NeedsPrompt(Section s) => Entry(s)?.Prompt is not { Text.Length: > 0 } p || (p.Origin == MediaOrigin.Guessed && p.TextHash != MediaHash.OfText(s.Text));

    // Speech (§5.6)

    public VoiceChoice? VoiceOf(string? character, string provider)
    {
        var narrator = Index.Voice(null, provider);
        return character is null ? narrator : Index.Voice(character, provider) ?? narrator;
    }

    public bool NeedsSpeakers(Section s) =>
        s.Characters.Count > 0 && DialogueSplitter.Split(s.Text).Any(p => p.Quote is not null) && Entry(s)?.Script?.TextHash != MediaHash.OfText(s.Text);

    /// <summary>The section's narration and quotes in order, each quote with its speaker where one is known.</summary>
    public List<SpokenLine> Lines(Section s)
    {
        var script = Entry(s)?.Script is { } known && known.TextHash == MediaHash.OfText(s.Text) ? known.Speakers : [];
        return [.. DialogueSplitter.Split(s.Text).Select(p => new SpokenLine(p.Quote is { } n ? script.GetValueOrDefault(n) : null, p.Quote, p.Text))];
    }

    /// <summary>What to say and in which voice, with neighbours in the same voice joined. Empty when there is no narrator voice.</summary>
    public List<SpokenPiece> SpokenParts(Section s, string provider)
    {
        var pieces = new List<SpokenPiece>();
        foreach (var line in Lines(s))
        {
            if (VoiceOf(line.Speaker, provider) is not { } voice) return [];
            if (pieces.Count > 0 && pieces[^1].Voice.VoiceId == voice.VoiceId) pieces[^1] = new(voice, [.. pieces[^1].Lines, line]);
            else pieces.Add(new(voice, [line]));
        }
        // A lone comma or space between two quotes isn't worth a request.
        return [.. pieces.Where(p => p.Text.Any(char.IsLetterOrDigit))];
    }

    /// <summary>Only the voices and their words, so better times never make anyone pay for their speech again.</summary>
    public static string SpeechHash(ISpeechClient client, List<SpokenPiece> parts) =>
        MediaHash.Of(["speech", client.Signature, .. parts.SelectMany(p => new[] { p.Voice.VoiceId, MediaHash.Normalize(p.Text) })]);

    /// <param name="action">What this clip shows, when a section without speech takes several clips.</param>
    /// <param name="startId">The clip whose last frame this one starts from, so a remade earlier clip makes the later ones stale.</param>
    public static string ClipHash(IMotionClient client, string imageId, string prompt, Shot shot, int part = 0, int parts = 1, string action = "", string startId = "")
    {
        static string N(double n) => n.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        var seconds = shot.RequestSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
        // The first two are the hashes clips had before shots followed the speech. Nothing changed for these, so they stay as they are.
        if (parts == 1 && !shot.HasDialogue) return MediaHash.Of("clip", client.Signature, imageId, seconds, prompt);
        if (shot.Cues.Count == 0)
            return MediaHash.Of("clip", client.Signature, imageId, seconds, prompt,
                $"{part.ToString(System.Globalization.CultureInfo.InvariantCulture)}/{parts.ToString(System.Globalization.CultureInfo.InvariantCulture)}", MediaHash.Normalize(action), startId);
        return MediaHash.Of(["shot", client.Signature, imageId, seconds, prompt, N(shot.Start), N(shot.Seconds), startId,
            .. shot.Cues.SelectMany(c => new[] { c.Quote is null ? "" : "says " + c.Speaker, N(c.Start), N(c.End), c.Quote is null ? MediaHash.Normalize(c.Text) : "" })]);
    }

    /// <summary>
    /// A lip sync belongs to one clip and one recording. The provider's model isn't part of it, so what is paid for is still shown
    /// after lip sync is turned off.
    /// </summary>
    public static string LipHash(string clipId, string speechId, Shot shot)
    {
        static string N(double n) => n.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        return MediaHash.Of(["lips", clipId, speechId, N(shot.Start), N(shot.Seconds), .. shot.LipCues.SelectMany(c => new[] { N(c.Start), N(c.End) })]);
    }

    /// <param name="syncedId">The lip synced clip the piece is cut from: in that one the main speaker is silent.</param>
    public static string ReplyHash(string syncedId, string speechId, LipReply reply)
    {
        static string N(double n) => n.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        return MediaHash.Of(["reply", syncedId, speechId, N(reply.Start), N(reply.Seconds), N(reply.Cue.Start), N(reply.Cue.End)]);
    }

    /// <summary>
    /// A made clip that still fits its shot. When a new one was asked for and not made, the old file is kept (SM6), but it was
    /// made for another moment, so the still image is shown instead.
    /// </summary>
    public static MediaSlot? Fitting(MediaSlot? clip) =>
        clip?.AssetId is null || (clip.LastError is { } e && e.InputHash != clip.InputHash) ? null : clip;

    /// <summary>false for something declined with the same inputs: asking again would only be declined, and maybe charged, again.</summary>
    public static bool ShouldMake(MediaSlot? slot, string hash, bool recreate) =>
        recreate || (slot?.IsCurrent(hash) != true && !(slot?.LastError is { State: MediaFailureState.Refused } e && e.InputHash == hash));
}
