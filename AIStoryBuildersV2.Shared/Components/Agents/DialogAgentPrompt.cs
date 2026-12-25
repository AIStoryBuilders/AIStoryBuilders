using AIStoryBuildersV2.Shared.Mcp;
using Radzen;

namespace AIStoryBuildersV2.Shared.Components.Agents;

/// <summary>Asks the user in a dialog. An unanswered question closes by itself (<see cref="Wait"/>), so an agent isn't left hanging.</summary>
public sealed class DialogAgentPrompt(DialogService dialogs, NotificationService notify, McpSettingsService settings, LogService log) : IAgentPrompt
{
    public static readonly TimeSpan Wait = TimeSpan.FromMinutes(2);

    public async Task<AgentAnswer> ConfirmAsync(AgentQuestion question)
    {
        object? answer = await dialogs.OpenAsync<AgentConfirmDialog>(question.CostsMoney ? "An AI agent wants to spend money" : "An AI agent wants to delete",
            new() { [nameof(AgentConfirmDialog.Question)] = question }, Options);
        return answer is AgentAnswer a ? a : AgentAnswer.No;
    }

    public async Task<AgentFile?> PickFileAsync(string tool, IReadOnlyList<string> extensions, long maxBytes)
    {
        object? file = await dialogs.OpenAsync<AgentFileDialog>("An AI agent wants to open a file",
            new() { [nameof(AgentFileDialog.Tool)] = tool, [nameof(AgentFileDialog.Extensions)] = extensions, [nameof(AgentFileDialog.MaxBytes)] = maxBytes }, Options);
        return file as AgentFile;
    }

    /// <summary>A toast for a paid call the app let through without asking (AS-D4). Clicking it turns asking back on.</summary>
    public Task NotifySpendAsync(AgentQuestion question)
    {
        var facts = string.Join(" · ", question.Facts.Take(3).Select(f => $"{f.Key} {f.Value}"));
        notify.Notify(new NotificationMessage
        {
            Severity = NotificationSeverity.Info,
            Summary = "An AI agent is spending",
            Detail = $"{AgentGate.Words(question.Tool)}{(facts.Length > 0 ? ": " + facts : "")}. Click to ask me first next time.",
            Duration = 8000,
            CloseOnClick = true,
            // Radzen skips a message equal to one already shown; each call gets its own toast (AS-D11).
            Payload = Guid.NewGuid(),
            Click = message => { _ = AskAgainAsync(); },
        });
        return Task.CompletedTask;
    }

    /// <summary>Radzen's Click is an Action, so this never throws.</summary>
    async Task AskAgainAsync()
    {
        try
        {
            await settings.UpdateAsync(s => s with { ConfirmPaid = true });
            notify.Notify(NotificationSeverity.Success, "Asking again", "The app will ask you before agents spend money.", 4000);
        }
        catch (Exception ex)
        {
            log.WriteToLog($"Agents: {ex.GetType().Name}: {ex.Message}");
            notify.Notify(NotificationSeverity.Error, "Error", ex.Message, 5000);
        }
    }

    static DialogOptions Options => new() { Width = "520px", ShowClose = true, CloseDialogOnEsc = true, CloseDialogOnOverlayClick = false };
}
