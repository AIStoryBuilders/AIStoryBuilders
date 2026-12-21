using System.Text.Json;
using AIStoryBuildersV2.Shared.AI;
using AIStoryBuildersV2.Shared.Settings;
using Newtonsoft.Json.Linq;

namespace AIStoryBuildersV2.Shared.Media;

public enum AssistStatus { Ok, NoChatModel, NoAnswer, Failed }
public sealed record AssistResult<T>(AssistStatus Status, T? Value, string? Message = null)
{
    public bool Ok => Status == AssistStatus.Ok;
}

public sealed record SheetSubject(SheetKey Key, string KnownFacts);
public sealed record SheetGuess(SheetKey Key, string Description);
public sealed record VoiceGuess(string Speaker, VoiceInfo Voice);

/// <summary>
/// The text work around media, done by the user's own chat model (Docs/Contracts.md, SM §6.6). Answers are checked against the names,
/// voices and numbers that were sent, so a wrong or manipulated answer can only be ignored.
/// </summary>
public sealed class MediaTextAssistant(IChatClientProvider clients, IAppSettingsService settings, LogService log)
{
    public const string Narrator = "Narrator";
    const int MaxVoices = 60;
    static readonly PromptTemplateService Templates = new();

    public async Task<bool> IsAvailableAsync() => (await clients.GetClientAsync()).Ok;

    public Task<AssistResult<string>> SuggestImagePromptAsync(string paragraph, string characters, string location, string timeline, string previous, CancellationToken ct) =>
        AskAsync("SuggestImagePrompt", PromptTemplateService.Templates.SuggestImagePrompt_System, PromptTemplateService.Templates.SuggestImagePrompt_User,
            new() { ["Characters"] = characters, ["Location"] = location, ["Timeline"] = timeline, ["Previous"] = Cut(previous, 1500), ["Paragraph"] = paragraph },
            token => Cut(((string?)token["prompt"])?.Trim() ?? "", MediaConstants.MaxPromptChars) is { Length: > 0 } prompt ? prompt : null, ct);

    public async Task<AssistResult<IReadOnlyList<SheetGuess>>> GuessSheetsAsync(string story, IReadOnlyList<SheetSubject> subjects, CancellationToken ct)
    {
        var all = new List<SheetGuess>();
        foreach (var batch in subjects.Chunk(15))
        {
            var entities = JsonSerializer.Serialize(batch.Select(s => new { kind = KindName(s.Key.Kind), name = s.Key.Name, known = Cut(s.KnownFacts, 800) }), MediaJson.Compact);
            var result = await AskAsync<List<SheetGuess>>("GuessSheets", PromptTemplateService.Templates.GuessSheets_System, PromptTemplateService.Templates.GuessSheets_User,
                new() { ["Story"] = Cut(story, 2000), ["Entities"] = entities },
                token => NullIfEmpty([.. Items(token, "sheets").Select(x => (Subject: batch.FirstOrDefault(b => Same(b.Key.Name, x["name"]) && Same(KindName(b.Key.Kind), x["kind"])), Text: ((string?)x["description"])?.Trim()))
                    .Where(x => x.Subject is not null && !string.IsNullOrEmpty(x.Text)).DistinctBy(x => x.Subject!.Key)
                    .Select(x => new SheetGuess(x.Subject!.Key, Cut(x.Text!, MediaConstants.MaxSheetDescriptionChars)))]), ct);
            if (!result.Ok) return new(all.Count > 0 ? AssistStatus.Ok : result.Status, all, result.Message);
            all.AddRange(result.Value!);
        }
        return new(AssistStatus.Ok, all);
    }

    /// <param name="speakers">Name and what is known about them. Include <see cref="Narrator"/> to choose its voice too.</param>
    public async Task<AssistResult<IReadOnlyList<VoiceGuess>>> GuessVoicesAsync(IReadOnlyList<(string Name, string Facts)> speakers, IReadOnlyList<VoiceInfo> voices, CancellationToken ct)
    {
        var offered = voices.Take(MaxVoices).ToList();
        var result = await AskAsync<List<VoiceGuess>>("GuessVoices", PromptTemplateService.Templates.GuessVoices_System, PromptTemplateService.Templates.GuessVoices_User,
            new()
            {
                ["Voices"] = JsonSerializer.Serialize(offered.Select(v => new { id = v.VoiceId, about = v.Label }), MediaJson.Compact),
                ["Speakers"] = JsonSerializer.Serialize(speakers.Select(s => new { speaker = s.Name, known = Cut(s.Facts, 400) }), MediaJson.Compact),
            },
            token => NullIfEmpty([.. Items(token, "voices").Select(x => (Speaker: speakers.FirstOrDefault(s => Same(s.Name, x["speaker"])).Name, Voice: offered.FirstOrDefault(v => v.VoiceId == (string?)x["voiceId"])))
                .Where(x => x.Speaker is not null && x.Voice is not null).DistinctBy(x => x.Speaker).Select(x => new VoiceGuess(x.Speaker, x.Voice!))]), ct);
        return new(result.Status, result.Value, result.Message);
    }

    /// <returns>Quote number to character name. Quotes the model left out, or gave to someone unknown, are missing: the narrator reads them.</returns>
    public Task<AssistResult<Dictionary<int, string>>> AssignSpeakersAsync(NumberedParagraph paragraph, IReadOnlyList<string> characters, CancellationToken ct) =>
        AskAsync<Dictionary<int, string>>("AssignSpeakers", PromptTemplateService.Templates.AssignSpeakers_System, PromptTemplateService.Templates.AssignSpeakers_User,
            new() { ["Characters"] = JsonSerializer.Serialize(characters, MediaJson.Compact), ["Paragraph"] = paragraph.Text },
            token => !HasList(token, "speakers") ? null : Items(token, "speakers").Select(x => (Quote: int.TryParse((string?)x["quote"], out var n) ? n : 0, Name: characters.FirstOrDefault(c => Same(c, x["name"]))))
                .Where(x => paragraph.Quotes.ContainsKey(x.Quote) && x.Name is not null).DistinctBy(x => x.Quote).ToDictionary(x => x.Quote, x => x.Name!), ct);

    async Task<AssistResult<T>> AskAsync<T>(string name, string system, string user, Dictionary<string, string> values, Func<JToken, T?> map, CancellationToken ct) where T : class
    {
        var client = await clients.GetClientAsync();
        if (!client.Ok) return new(AssistStatus.NoChatModel, null, client.Reason);
        var current = await settings.GetAsync();
        try
        {
            var answer = await LlmCallHelper.CallLlmWithRetry<Box<T>>(client.Client, Templates.BuildMessages(system, user, values),
                ChatOptionsFactory.CreateJsonOptions(current.Provider, current.Model), token => new(map(token)), log, ct);
            return answer?.Value is { } value ? new(AssistStatus.Ok, value) : new(AssistStatus.NoAnswer, null, "The AI gave no usable answer.");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            log.WriteToLog($"Media: {name} failed ({ex.GetType().Name}).");
            return new(AssistStatus.Failed, null, AppSettingsService.DescribeError(ex, null, false));
        }
    }

    sealed record Box<T>(T? Value);

    /// <summary>Models answer with {"name":[…]} or, sometimes, with the bare list.</summary>
    static IEnumerable<JObject> Items(JToken token, string name) => ((token is JObject o ? o[name] : token) as JArray)?.OfType<JObject>() ?? [];
    static bool HasList(JToken token, string name) => token is JArray || (token as JObject)?[name] is JArray;

    /// <summary>An answer with nothing usable in it is no answer, so the author is told.</summary>
    static List<T>? NullIfEmpty<T>(List<T> list) => list.Count == 0 ? null : list;
    static bool Same(string a, JToken? b) => string.Equals(a, ((string?)b)?.Trim(), StringComparison.OrdinalIgnoreCase);
    static string KindName(MediaEntityKind kind) => kind.ToString().ToLowerInvariant();
    static string Cut(string text, int max) => text.Length <= max ? text : text[..max];
}
