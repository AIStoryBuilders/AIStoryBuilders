using AIStoryBuildersV2.Shared.Mcp;
using Radzen;

namespace AIStoryBuildersV2.Shared.Components.Agents;

/// <summary>Asks the user in a dialog. An unanswered question closes by itself (<see cref="Wait"/>), so an agent isn't left hanging.</summary>
public sealed class DialogAgentPrompt(DialogService dialogs) : IAgentPrompt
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

    static DialogOptions Options => new() { Width = "520px", ShowClose = true, CloseDialogOnEsc = true, CloseDialogOnOverlayClick = false };
}
