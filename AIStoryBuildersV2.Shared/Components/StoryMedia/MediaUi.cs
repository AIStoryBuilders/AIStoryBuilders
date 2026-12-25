using AIStoryBuildersV2.Shared.Media;
using AIStoryBuildersV2.Shared.Stories;
using Radzen;

namespace AIStoryBuildersV2.Shared.Components.StoryMedia;

/// <summary>
/// What every Create button does: count, confirm, run, report. It belongs to the web view, not to a tab, so a job and its
/// result message survive switching tabs.
/// </summary>
public sealed class MediaUi(MediaJobService jobs, MediaIndexService index, IMediaClientProvider clients, IMediaStore store, DialogService dialogs, NotificationService notify, LogService log)
{
    readonly Dictionary<string, string> _samples = [];

    public static string StyleName(ImageStyle style) => style switch { ImageStyle.Sketch => "Storyboard", ImageStyle.Cartoon => "Cartoon", _ => "Realistic" };
    public static readonly ImageStyle[] Styles = Enum.GetValues<ImageStyle>();

    public async Task CreateAsync(MediaJobRequest request, bool confirm = true)
    {
        if (jobs.Current is not null)
        {
            notify.Notify(NotificationSeverity.Warning, "Already creating", "Wait for it to finish, or stop it first.", 4000);
            return;
        }
        try
        {
            var estimate = await jobs.EstimateAsync(request);
            if (request.Kind is MediaJobKind.Images or MediaJobKind.Sheets && estimate.IsFree)
            {
                notify.Notify(NotificationSeverity.Info, "Nothing to create", estimate.Sections == 0 && request.Kind == MediaJobKind.Images ? "There is no text to work from." : "Everything is up to date.", 4000);
                return;
            }
            if (confirm)
            {
                var what = request.Kind switch { MediaJobKind.Audiobook => "audiobook", MediaJobKind.Video => "video", MediaJobKind.Everything => "all media", _ => "images" };
                var answer = await dialogs.OpenAsync<MediaConfirmDialog>($"Create {what}?", new Dictionary<string, object?> { ["Request"] = request, ["Estimate"] = estimate },
                    new DialogOptions { Width = "560px", CloseDialogOnEsc = true, ShowClose = true });
                if (answer is not true) return;
            }
            await RunAsync(request.Agreed(estimate));
        }
        catch (Exception ex) { Fail(ex); }
    }

    /// <summary>
    /// When the recorded speech needs more seconds of clips than agreed, it asks again with the real numbers (SM28). Only for what
    /// is missing: everything made so far is new, so making it again would be paid for twice.
    /// </summary>
    async Task RunAsync(MediaJobRequest request)
    {
        var result = await jobs.RunAsync(request);
        Tell(request, result);
        if (result.OverLimit) await CreateAsync(request with { Recreate = false });
    }

    /// <summary>Create all media: the dialog asks for the style and what to make, then it runs (Docs/Contracts.md, MC §6.2).</summary>
    public async Task CreateAllAsync(string title, MediaScope scope)
    {
        if (jobs.Current is not null)
        {
            notify.Notify(NotificationSeverity.Warning, "Already creating", "Wait for it to finish, or stop it first.", 4000);
            return;
        }
        try
        {
            var heading = scope.Chapters is [var one] ? $"Create all media for Chapter {one}" : "Create all media for the complete story";
            var request = await dialogs.OpenAsync<CreateAllMediaDialog>(heading, new Dictionary<string, object?> { ["Title"] = title, ["Scope"] = scope },
                new DialogOptions { Width = "560px", CloseDialogOnEsc = true, ShowClose = true }) as MediaJobRequest;
            if (request is null) return;
            await RunAsync(request);
        }
        catch (Exception ex) { Fail(ex); }
    }

    void Tell(MediaJobRequest request, MediaJobResult result)
    {
        var parts = new List<string>();
        if (result.Made > 0) parts.Add($"{result.Made} made");
        if (result.Skipped > 0) parts.Add($"{result.Skipped} already up to date");
        if (result.Refused > 0) parts.Add($"{result.Refused} declined by the provider");
        if (result.Failed > 0) parts.Add($"{result.Failed} failed");
        var detail = string.Join(" ", new[] { result.StoppedReason, parts.Count > 0 ? string.Join(", ", parts) + "." : null }.Concat(result.Notes).Where(s => !string.IsNullOrEmpty(s)));
        var nothing = request.Kind is MediaJobKind.Images or MediaJobKind.Sheets && result.Made == 0 && result.Refused + result.Failed > 0;
        var clean = result is { Completed: true, Refused: 0, Failed: 0, Notes.Count: 0 };
        notify.Notify(new NotificationMessage
        {
            Severity = clean ? NotificationSeverity.Success : result.Completed ? NotificationSeverity.Warning : NotificationSeverity.Error,
            Summary = result.Completed && nothing ? "Nothing was made" : result.Completed ? request.Kind switch { MediaJobKind.Audiobook => "Audiobook ready", MediaJobKind.Video => "Video ready", MediaJobKind.Everything => "Media ready", _ => "Images ready" } : "Not finished",
            Detail = detail,
            Duration = clean ? 5000 : 20000,
        });
    }

    public void Fail(Exception ex)
    {
        log.WriteToLog($"Media: {ex.GetType().Name}: {ex.Message}");
        notify.Notify(NotificationSeverity.Error, "Error", ex is AIStoryBuildersV2.Shared.Knowledge.StorageQuotaExceededException ? "Your latest changes could not be saved, so nothing was created." : ex.Message, 8000);
    }

    /// <summary>Tells the author when the AI helped only in part.</summary>
    public void Tell<T>(AssistResult<T> result, string done)
    {
        if (result.Ok) notify.Notify(NotificationSeverity.Success, "Done", done, 4000);
        else notify.Notify(NotificationSeverity.Warning, result.Status == AssistStatus.NoChatModel ? "No AI model" : "The AI didn't help", result.Message ?? "Your own descriptions were used.", 8000);
    }

    /// <summary>One fixed sentence in a voice, as a data address. Kept for the session, so playing it again is free.</summary>
    public async Task<string?> SampleAsync(string voiceId)
    {
        try
        {
            if (await clients.GetSpeechAsync() is not { } speech) return null;
            var key = speech.Signature + "\n" + voiceId;
            if (_samples.TryGetValue(key, out var known)) return known;
            var said = await speech.SpeakAsync(new(voiceId, "The lamp was lit, and the sea went quiet for a while.", null, null), CancellationToken.None);
            if (said.Value is { } sound) return _samples[key] = "data:audio/wav;base64," + Convert.ToBase64String(sound.Audio.Data);
            notify.Notify(NotificationSeverity.Error, "Error", said.Message ?? "The voice could not be played.", 6000);
        }
        catch (Exception ex) { Fail(ex); }
        return null;
    }

    public Task PlayAsync(string title, MediaFile file, string name) => dialogs.OpenAsync<MediaPlayerDialog>(name,
        new Dictionary<string, object?> { ["Title"] = title, ["File"] = file },
        new DialogOptions { Width = file.Ext is "wav" or "m4a" ? "480px" : "min(960px, 94vw)", CloseDialogOnEsc = true, ShowClose = true });

    public async Task SaveCopyAsync(string title, MediaOutput output)
    {
        try
        {
            if (await store.SaveCopyAsync(title, output.File, output.FileName)) notify.Notify(NotificationSeverity.Success, "Saved", "The file was saved successfully.", 4000);
        }
        catch (Exception ex) { Fail(ex); }
    }

    /// <summary>Stops a running job for the story, then deletes its media. Call before the story itself is deleted.</summary>
    public async Task StopForAsync(string title)
    {
        if (jobs.Current?.Request.Title == title) await jobs.CancelAsync();
    }

    public async Task DeleteStoryMediaAsync(string title)
    {
        try { await index.DeleteStoryMediaAsync(title); }
        catch (Exception ex) { log.WriteToLog($"Media: the files of {title} could not all be deleted: {ex.Message}"); }
    }
}
