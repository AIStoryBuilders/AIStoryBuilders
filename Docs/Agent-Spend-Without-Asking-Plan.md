# Let agents spend without the app's dialog: plan (AS)

Part code **AS**. Tasks AS-T1 to AS-T4. Decisions AS-D1 to AS-D11. Open questions AS Q1 to AS Q3.
Builds on [MC](Architecture.md#mc-74-paid-tool-via-mcp) (estimates, the MCP server) and [WM](Architecture.md#webmcp-in-the-browser-app-wm) (tool groups, `AgentGate`, the confirm dialog).
Read [AGENTS.md](../AGENTS.md) first; its hard rules apply.

## 1. Summary

When an AI agent calls a paid tool through the MCP server (Windows app) or WebMCP (browser app), the app shows **"An AI agent wants to spend money"** and blocks the call until the user clicks **Allow**. The owner wants agent spending to run **without any app dialog** when the user has opted in. The agent shows the estimate in its own chat and asks the user there.

The code can almost do this already: unticking **Ask me before anything that costs money** sets `McpSettings.ConfirmPaid = false`, and [`AgentGate.ConfirmPaidAsync`](../AIStoryBuildersV2.Shared/Mcp/AgentGate.cs#L70) then skips the dialog. This plan turns that hidden negative option into a clear opt-in, and adds three things:

| Add | Why |
|---|---|
| A clear **"Let agents spend money without asking me"** switch with a warning when turned on | The current wording doesn't make it obvious that this is how you turn off the dialog |
| A non-blocking **toast** in the app for each paid call it approves by itself; clicking it turns asking back on | Today, when `ConfirmPaid = false`, spending leaves no visible trace |
| An **instruction to the agent**, in tool descriptions and in each estimate, to confirm the estimate with the user in its chat | "The AI asks and gets confirmation" replaces the app's dialog |

## 2. Goals and non-goals

| # | Goal |
|---|---|
| G1 | With the switch on, a paid agent call never opens the **spend** dialog, in either app. Other prompts stay: the browser's file picker for `import_manuscript` ([McpToolCatalog.Media.cs](../AIStoryBuildersV2.Shared/Mcp/McpToolCatalog.Media.cs#L45)) and the delete dialog. |
| G2 | With the switch off (the default), behavior is exactly as today. |
| G3 | The user can see every paid call the app approves by itself, and can stop it in one click. |
| G4 | The agent is told to confirm the estimate with the user before it calls again. |
| G5 | Estimate ids, the "costs rose" check and single-use redemption stay as they are (MC-D4). |

| Non-goal | Reason |
|---|---|
| A spending cap or budget | The owner chose none; accepted risk [E-9](SecurityReview.md#accepted-risks-and-exclusions) stays |
| Prices in money | Estimates are counts only ([MC §2](Architecture.md#mc-2-goals-and-non-goals), SM22) |
| Changing delete confirmations | They have their own option ("Ask me before anything that deletes") |
| Letting the agent approve through a tool argument or a tool | It would undo SEC-030 and WM-D3 |
| Asking again for **Recreate** (replacing made media) | The owner chose no special case (AS-D7) |
| An agent activity log page | Out of scope; the app log already gets one line per call |

## 3. Decisions

| ID | Decision | Rejected alternative | Why |
|---|---|---|---|
| AS-D1 | Keep the stored field `McpSettings.ConfirmPaid`. The new switch shows its inverse (**on** = `ConfirmPaid == false`). | A new `AutoApprovePaid` field | Two fields could disagree. Saved settings and `FromJson` defaults keep working with no migration. |
| AS-D2 | The switch is off by default, and turning it on asks first (**Turn on** / **Keep asking**), like the delete option ([`SetConfirmDeleteAsync`](../AIStoryBuildersV2.Shared/Components/Settings/AgentSettingsPanel.razor#L133)) | Tie auto-approval to the **AI writing** and **Media** groups | Those groups are on by default, so spending without asking would become the default, which reverses WM-D2. Paid tools are also in **Files** and **Settings** ([`GroupOf`](../AIStoryBuildersV2.Shared/Mcp/McpToolCatalog.cs#L89)). |
| AS-D3 | Skip the dialog entirely; don't open it and click **Allow** in code | Open the dialog and auto-click it, or a countdown dialog | A dialog that closes itself flashes, takes the one-question semaphore and still needs the window. The owner asked never to need a dialog. |
| AS-D4 | For each paid call the app approves by itself, show a non-blocking toast in the open window. Clicking it turns asking back on. | Silent; or an activity page | It gives a visible trace (G3) and a one-click stop. If the click is accidental, the app just asks again, which is the safe side. |
| AS-D5 | Paid tool descriptions always say to confirm the estimate with the user. Each estimate also carries `confirmWithUser` while the switch is on. | Only the description; or only the estimate | Clients cache tool lists, so descriptions can't depend on a setting (the catalog is built once: [`_tools = new(Build)`](../AIStoryBuildersV2.Shared/Mcp/McpToolCatalog.cs#L36)). The estimate field is a fresh reminder at the moment it matters. The same approach as `DeleteConfirm` ([McpToolCatalog.cs](../AIStoryBuildersV2.Shared/Mcp/McpToolCatalog.cs#L78)). |
| AS-D6 | If no window is open, the **gate** doesn't refuse an auto-approved call: the toast is skipped and the log line is still written. Tools that need the window for their own work keep their existing errors (media jobs use `UiScope` to estimate and run). | Refuse with "Open the AI StoryBuilders window first." | Matches today's `ConfirmPaid = false` behavior, where the gate never touches the window. Owner's choice. |
| AS-D7 | No special case for `recreate: true` | Always ask before replacing made media | Owner's choice. SM15 (never replace a made file because a new attempt failed) is a separate rule in the media job and is unchanged. |
| AS-D8 | One rule for both apps, in `AgentGate` (Shared) | Windows MCP only | WM-D1 and WM-D3: one settings record, and limits enforced in Shared so neither host can go around them |
| AS-D9 | The toast does **not** take `AgentGate`'s one-question semaphore, and the gate does **not** await it (fire and forget, with every exception caught inside) | Queue it behind open questions; or await it | A delete dialog waiting 2 minutes must not delay a paid call that needs no answer. `UiScope.RunAsync` has no timeout ([UiScope.cs](../AIStoryBuildersV2.Shared/Mcp/UiScope.cs#L32)), so awaiting a busy dispatcher could stall the call. |
| AS-D10 | Settings changes from the toast and the switch go through a new `McpSettingsService.UpdateAsync(change)`, which serializes updates and applies the change to the latest stored value | `GetAsync` then `SaveAsync(s with …)` | Read-then-save can overwrite a change made meanwhile by the panel or another tab, and could silently turn auto-approval back on or undo group limits |
| AS-D11 | Each spend toast gets a unique `Payload` (a new `Guid`) | No payload | Radzen's `NotificationService.Notify` skips a message equal to one already shown **(verified by the reviewer against Radzen 12.1.9; re-check when Radzen is upgraded)**, so two identical calls would show one toast |

## 4. Current state

| What | Where | Notes |
|---|---|---|
| Setting | [`McpSettings`](../AIStoryBuildersV2.Shared/Mcp/McpSettings.cs#L26) | `ConfirmPaid = true` by default. `FromJson` gives defaults for missing fields. |
| Settings storage | [MauiMcpSettingsStore.cs](../AIStoryBuildersV2/Services/MauiMcpSettingsStore.cs) (Preferences key `asb.mcp.settings`); [BrowserWebMcpHost.cs](../AIStoryBuildersV2.Web/Services/BrowserWebMcpHost.cs) (localStorage) | No change needed |
| Cross-tab reload | [`McpSettingsService.ReloadAsync`](../AIStoryBuildersV2.Shared/Mcp/McpSettings.cs#L79), wired in [Program.cs](../AIStoryBuildersV2.Web/Program.cs) | A change in one tab applies in the others |
| Paid two-call flow | [`McpToolCatalog.Priced`](../AIStoryBuildersV2.Shared/Mcp/McpToolCatalog.cs#L165) | The first call returns `{ estimateId, expiresInSeconds, estimate }`. The second redeems, re-estimates, refuses if costs rose, calls `ConfirmPaidAsync`, then runs. |
| Paid description text | [`McpToolCatalog.Add`](../AIStoryBuildersV2.Shared/Mcp/McpToolCatalog.cs#L80) | Appends "Costs money: the first call returns an estimate…" |
| Gate | [`AgentGate.ConfirmPaidAsync`](../AIStoryBuildersV2.Shared/Mcp/AgentGate.cs#L70) | `if (ConfirmPaid) await AskAsync(...)`; otherwise does nothing |
| Asking in the window | [`AgentGate.InWindow`](../AIStoryBuildersV2.Shared/Mcp/AgentGate.cs#L88) | Throws `NeedsWindow` if no window; one question at a time (`SemaphoreSlim`); `RequestAttention()`; `UiScope.RunAsync` |
| Window access | [`UiScope`](../AIStoryBuildersV2.Shared/Mcp/UiScope.cs) | `IsOpen`, `RunAsync` (throws `McpToolException` with `NoWindow` / `WindowClosed`) |
| Prompt interface | [`IAgentPrompt`](../AIStoryBuildersV2.Shared/Mcp/AgentGate.cs#L18), scoped, registered in [ServiceCollectionExtensions.cs](../AIStoryBuildersV2.Shared/Hosting/ServiceCollectionExtensions.cs#L94) | Implemented by [`DialogAgentPrompt`](../AIStoryBuildersV2.Shared/Components/Agents/DialogAgentPrompt.cs) |
| Dialog | [AgentConfirmDialog.razor](../AIStoryBuildersV2.Shared/Components/Agents/AgentConfirmDialog.razor) | Unchanged by this plan |
| Settings UI | [AgentSettingsPanel.razor](../AIStoryBuildersV2.Shared/Components/Settings/AgentSettingsPanel.razor#L65) | "Safety" group: two checkboxes. Delete has a warn-on-untick dialog and a `@key` redraw trick. |
| Paid tools (16) | [McpToolCatalog.Ai.cs](../AIStoryBuildersV2.Shared/Mcp/McpToolCatalog.Ai.cs), [McpToolCatalog.Media.cs](../AIStoryBuildersV2.Shared/Mcp/McpToolCatalog.Media.cs), [McpToolCatalog.More.cs](../AIStoryBuildersV2.Shared/Mcp/McpToolCatalog.More.cs) | `ai_write_section`, `ai_detect_characters`, `ai_story_beats`, `ai_create_story`, `chat_send`, `import_manuscript`, `media_create`, `media_create_all`, `reload_story`, `ai_detect_character_attributes`, `settings_set_model`, `settings_test_connection`, `settings_verify_model`, `media_suggest_prompt`, `media_guess_sheets`, `media_guess_voices` |
| Logging | [`GatedFunction`](../AIStoryBuildersV2.Shared/Mcp/McpToolCatalog.cs#L103), [`Run`](../AIStoryBuildersV2.Shared/Mcp/McpToolCatalog.cs#L120) | Lines like `MCP\|{tool}\|refused`, `MCP\|{tool}\|ok\|{ms}ms`; never arguments (§9, SEC-006) |
| Toast pattern | [MediaUi.cs](../AIStoryBuildersV2.Shared/Components/StoryMedia/MediaUi.cs#L74) | `NotificationService.Notify(new NotificationMessage { … })`. Radzen 12.1.9 `NotificationMessage` has `Click`, `CloseOnClick`, `Duration`. |
| Tests | [AgentAccessTests.cs](../AIStoryBuildersV2.Tests/Mcp/AgentAccessTests.cs) | `FakePrompt`, `MemoryMcpSettings`, `OpenWindow()`, `Spending_asks_first_with_the_estimate`. `McpToolTests` saves `ConfirmPaid: false` by default ([line 35](../AIStoryBuildersV2.Tests/Mcp/McpToolTests.cs#L35)). |

Doc drift found (not caused by this plan): [Contracts.md WM §6](Contracts.md#wm-6-contracts) says `AgentGate.CheckAsync`/`ConfirmPaidAsync` return `Task<string?>`, but the code returns `Task` and throws `McpToolException`. AS-T4 corrects it.

## 5. Design

```mermaid
flowchart LR
  subgraph Hosts
    MCP["Windows MCP server"]
    WEB["WebMCP bridge (browser)"]
  end
  subgraph Shared
    CAT["McpToolCatalog.Priced"]
    GATE["AgentGate.ConfirmPaidAsync"]
    SET["McpSettingsService"]
    LOG["LogService"]
    UI["UiScope"]
    PROMPT["IAgentPrompt (scoped)"]
  end
  subgraph Window
    DLG["AgentConfirmDialog"]
    TOAST["Spend toast (NEW)"]
    PANEL["AgentSettingsPanel switch (CHANGED)"]
  end
  MCP --> CAT
  WEB --> CAT
  CAT --> GATE
  GATE --> SET
  GATE --> LOG
  GATE --> UI
  UI --> PROMPT
  PROMPT -- "ConfirmPaid = true" --> DLG
  PROMPT -- "ConfirmPaid = false" --> TOAST
  TOAST -- "click" --> SET
  PANEL --> SET
```

| Piece | Change |
|---|---|
| `AgentGate.ConfirmPaidAsync` | Unchanged when asking is on. When it is off: start `TellAsync` (log line, then toast) without awaiting it, and return. |
| `McpSettingsService.UpdateAsync` | New. Serialized read-change-save (AS-D10). |
| `AgentGate.AsksBeforeSpendingAsync()` | New. `Priced` uses it to add `confirmWithUser` to the estimate. |
| `IAgentPrompt.NotifySpendAsync` | New member. `DialogAgentPrompt` shows a Radzen toast. |
| `McpToolCatalog.Add` | The paid description also says to confirm the estimate with the user. |
| `McpToolCatalog.Priced` | The estimate response gets `confirmWithUser` while asking is off. |
| `AgentSettingsPanel` | Replaces the "Ask me before anything that costs money" checkbox with the opt-in switch and a warning on turning it on |

## 6. Contracts

### 6.1 `McpSettings` (unchanged shape)

```csharp
public sealed record McpSettings(bool Enabled = false, int Port = 47321, AgentToolGroups Groups = AgentToolGroups.All,
    bool ConfirmPaid = true, bool ConfirmDestructive = true);
// Switch "Let agents spend money without asking me" is ON  <=>  ConfirmPaid == false
```

| Key | Type | Default | Stored in |
|---|---|---|---|
| `ConfirmPaid` | bool | `true` (ask) | Windows: Preferences `asb.mcp.settings`; browser: localStorage `asb2:agents` |

New method on [`McpSettingsService`](../AIStoryBuildersV2.Shared/Mcp/McpSettings.cs#L60) (AS-D10):

```csharp
/// <summary>Applies <paramref name="change"/> to the latest stored settings, one update at a time, then saves.</summary>
/// <exception cref="ArgumentOutOfRangeException">The changed port is outside 1024–65535.</exception>
public async Task<McpSettings> UpdateAsync(Func<McpSettings, McpSettings> change);
```

| Rule | Detail |
|---|---|
| Serialized | A `SemaphoreSlim(1, 1)` around load, change and save |
| Latest value | Reload from `IMcpSettingsStore.LoadAsync()` inside the lock, so a change another tab saved is the base |
| Result | Saves through the existing `SaveAsync` path (validation, `_current`, `Changed`) |
| Cross-tab | Still last writer wins between tabs (localStorage has no locks). Because each update re-reads, only a change made in the same few milliseconds can be lost. Accepted. |
| Callers | Toast click: `UpdateAsync(s => s with { ConfirmPaid = true })`. Switch: `UpdateAsync(s => s with { ConfirmPaid = !on })`, called **after** the warning closes. Other panel controls may keep `SaveAsync`; moving them is optional. |

### 6.2 `IAgentPrompt` (one new member)

```csharp
public interface IAgentPrompt
{
    Task<AgentAnswer> ConfirmAsync(AgentQuestion question);
    Task<AgentFile?> PickFileAsync(string tool, IReadOnlyList<string> extensions, long maxBytes);

    /// <summary>Tells the user an agent's paid call is running without asking. Doesn't wait for the user.</summary>
    Task NotifySpendAsync(AgentQuestion question);   // NEW. question.CostsMoney is always true.
}
```

### 6.3 `AgentGate` (signatures)

```csharp
public sealed class AgentGate(McpSettingsService settings, UiScope ui, IHostCapabilities host, LogService log)   // + LogService
{
    public const string ConfirmWithUser =
        "The app won't ask the user. Show them this estimate and call again only if they agree.";

    /// <summary>True when the app asks before paid calls (ConfirmPaid).</summary>
    public async Task<bool> AsksBeforeSpendingAsync();                                   // NEW

    /// <exception cref="McpToolException">Asking is on and the user said no or didn't answer.</exception>
    public async Task ConfirmPaidAsync(string tool, JsonElement args, JsonElement estimate);   // behaviour extended

    /// <summary>Started, not awaited (AS-D9). Logs, then shows the toast. Catches every exception, including from the log.</summary>
    async Task TellAsync(AgentQuestion question);                                          // NEW, private
}
```

`ConfirmPaidAsync` when asking is off: `_ = TellAsync(question);` then return at once.

`TellAsync` rules:

| Case | Result |
|---|---|
| Always first | `log.WriteToLog($"MCP\|{tool}\|auto-approved")` inside the `try`. `LogService` calls its subscribers synchronously, and they can throw ([LogService.cs](../AIStoryBuildersV2.Shared/Stories/LogService.cs#L49)). |
| `ui.IsOpen` is false | Skip the toast |
| Show the toast | `ui.RunAsync(sp => sp.GetRequiredService<IAgentPrompt>().NotifySpendAsync(question))`, resolving the prompt from the **window's** provider as `InWindow` does ([AgentGate.cs](../AIStoryBuildersV2.Shared/Mcp/AgentGate.cs#L95)). Never keep the prompt in the singleton gate. |
| `RunAsync` throws `McpToolException` (window closed meanwhile) | Skip the toast |
| Any other exception | Try to log `MCP\|{tool}\|notice failed: {type}`, inside its own `try`; swallow |
| Layout changes (Library ↔ workspace) while the toast is on its way | The toast may be lost; the call has already run. Accepted. Both layouts render `UiScopeRegistrar` ([MainLayout.razor](../AIStoryBuildersV2.Shared/Layout/MainLayout.razor#L9), [WorkspaceLayout.razor](../AIStoryBuildersV2.Shared/Layout/WorkspaceLayout.razor#L9)). |
| Does it call `host.RequestAttention()`? | No: the app doesn't need an answer |
| Does it take `_one` (the semaphore)? | No (AS-D9) |

The `AgentQuestion` is built exactly as today (`[.. Facts(args), .. Facts(estimate)]`), so SEC-030's filtering applies to the toast too.

### 6.4 Paid tool description (appended text)

Before: `… Costs money: the first call returns an estimate and an estimateId; call again with the same arguments plus estimateId to run it.`

After: the same, plus ` Show the estimate to the user and call again only if they agree.`

`settings_set_model` is marked paid but switches to an already verified model at once, with no estimate and no gate ([McpToolCatalog.More.cs](../AIStoryBuildersV2.Shared/Mcp/McpToolCatalog.More.cs#L159)). That stays free: no question, no toast. The sentence still fits, because it applies only when an estimate comes back.

### 6.5 Estimate response

The catalog serializes with camelCase names and leaves out null properties ([`Json`](../AIStoryBuildersV2.Shared/Mcp/McpToolCatalog.cs#L70), based on `AIJsonUtilities.DefaultOptions`; confirmed by the reviewer). Shapes below follow that.

Asking on (default), as today:

```json
{ "estimateId": "e-<random>", "expiresInSeconds": 600,
  "estimate": { "model": "<model>", "inputTokens": 1200, "maxOutputTokens": 800, "calls": 1 } }
```

Asking off (switch on):

```json
{ "estimateId": "e-<random>", "expiresInSeconds": 600,
  "estimate": { "model": "<model>", "inputTokens": 1200, "maxOutputTokens": 800, "calls": 1 },
  "confirmWithUser": "The app won't ask the user. Show them this estimate and call again only if they agree." }
```

`confirmWithUser` must be **absent** while asking is on: pass `null`, and the serializer drops it. The AS-T1 test checks this through the bridge, which serializes the final result. Don't change the serializer options. The `estimate` shape differs per tool (media estimates have counts such as `sheetImages`, `speechCharacters`, `motionClips`); this plan doesn't change it.

### 6.6 UI strings

| Where | String |
|---|---|
| Safety switch label | Let agents spend money without asking me |
| Note under it | Your agent should show you each estimate in its chat instead. Paid calls still need an estimate first. |
| Warning title | Spend without asking |
| Warning text | Agents will be able to use your API keys for AI text, images, audio and video without asking you here. Turn this on? |
| Warning buttons | **Turn on** / **Keep asking** |
| Toast summary | An AI agent is spending |
| Toast detail | `{Words(tool)}: {up to 3 facts as "Label value", joined by " · "}`. Click to ask me first next time. |
| Toast severity / duration | Info / 8000 ms, `CloseOnClick = true`, `Payload = Guid.NewGuid()` (AS-D11) |
| Toast click | `Click = _ => _ = StopSpendingWithoutAskingAsync()`. Radzen's `Click` is `Action<NotificationMessage>`, so the method must not throw: it wraps `UpdateAsync` in `try`/`catch`, then notifies on the same `NotificationService`. |
| After click, saved | "Asking again" / "The app will ask you before agents spend money." (Success, 4000 ms), shown only after the save succeeds |
| After click, save failed | "Error" / the exception message (Error, 5000 ms), as the panel does |
| Log line | `MCP\|{tool}\|auto-approved` (no arguments) |

Sample toast detail: `Media create: Title The Lighthouse · Kind video · Chapter 1. Click to ask me first next time.`

## 7. Flows

### 7.1 Paid call with the switch on

```mermaid
sequenceDiagram
  autonumber
  participant A as Agent
  participant C as McpToolCatalog
  participant G as AgentGate
  participant W as Window
  participant U as User
  A->>C: paid tool, no estimateId
  C->>G: AsksBeforeSpendingAsync
  G-->>C: false
  C-->>A: estimate, estimateId, confirmWithUser
  A->>U: shows estimate in its chat
  U-->>A: agrees
  A->>C: same args plus estimateId
  C->>C: redeem, re-estimate, check costs
  C->>G: ConfirmPaidAsync
  G-)G: start TellAsync, log auto-approved
  G-->>C: go ahead, without waiting
  G-)W: NotifySpendAsync, if a window is open
  W-)U: toast
  C-->>A: result
```

### 7.2 Failure paths for the second call (switch on)

```mermaid
flowchart TD
  S["Second call with estimateId"] --> R{"TryRedeem ok?"}
  R -- "no: unknown, used, expired, args differ" --> E1["Error: get a new estimate"]
  R -- yes --> K{"Counts rose?"}
  K -- yes --> E2["Error: Costs changed: get a new estimate."]
  K -- no --> P{"ConfirmPaid?"}
  P -- "true" --> D["Dialog as today"]
  P -- "false" --> L["Start TellAsync, don't wait"]
  L --> RUN["Run the tool"]
  RUN --> F{"Tool fails?"}
  F -- yes --> E3["Error result, as today"]
  F -- no --> OK["Result"]
```

```mermaid
flowchart TD
  T["TellAsync starts"] --> LG["Log auto-approved"]
  LG -- throws --> SW["Swallow"]
  LG -- ok --> O{"Window open?"}
  O -- no --> DONE["Done, no toast"]
  O -- yes --> RA["UiScope.RunAsync: NotifySpendAsync"]
  RA -- "window closed" --> DONE
  RA -- "other error" --> LF["Try to log notice failed"]
  LF --> SW
  RA -- "dispatcher stalls" --> ST["Only this task waits; the call already ran"]
  RA -- ok --> TO["Toast shown"]
```

The agent declining in its own chat means it simply never makes the second call; the estimate id expires after 600 s.

### 7.3 Turning the switch on and off

```mermaid
flowchart TD
  A["User flips switch"] --> B{"Turning on?"}
  B -- no --> S1["UpdateAsync: ConfirmPaid = true"]
  B -- yes --> Q["Warning: Spend without asking"]
  Q -- "Keep asking or closed" --> K["Redraw switch as off (key bump)"]
  Q -- "Turn on" --> S2["UpdateAsync: ConfirmPaid = false"]
  S1 --> CH["McpSettingsService.Changed"]
  S2 --> CH
  S1 -- throws --> ER["Error toast, reload settings"]
  S2 -- throws --> ER
  CH --> NEXT["Next paid call uses the new value"]
```

### 7.4 Clicking the toast

```mermaid
flowchart TD
  T["User clicks spend toast"] --> U["UpdateAsync: ConfirmPaid = true"]
  U -- ok --> N["Toast: Asking again"]
  U -- throws --> E["Toast: error message, as the panel does"]
  N --> P["Panel redraws through Changed"]
```

A call already past the gate when the user clicks still runs; only later calls ask.

## 8. File-by-file changes

`S/` = `AIStoryBuildersV2.Shared/`.

| File | New/Modified | Change |
|---|---|---|
| [`S/Mcp/AgentGate.cs`](../AIStoryBuildersV2.Shared/Mcp/AgentGate.cs) | Modified | `IAgentPrompt.NotifySpendAsync`; `ConfirmWithUser` const; `AsksBeforeSpendingAsync`; `ConfirmPaidAsync` starts `TellAsync` without awaiting when asking is off; inject `LogService` |
| [`S/Mcp/McpSettings.cs`](../AIStoryBuildersV2.Shared/Mcp/McpSettings.cs) | Modified | `McpSettingsService.UpdateAsync` (§6.1) |
| [`S/Mcp/McpToolCatalog.cs`](../AIStoryBuildersV2.Shared/Mcp/McpToolCatalog.cs) | Modified | Paid description sentence (§6.4); `Priced` adds `confirmWithUser` (§6.5) |
| [`S/Components/Agents/DialogAgentPrompt.cs`](../AIStoryBuildersV2.Shared/Components/Agents/DialogAgentPrompt.cs) | Modified | Inject `NotificationService` and `McpSettingsService`; implement `NotifySpendAsync` (§6.6); click handler calls `UpdateAsync` inside `try`/`catch` |
| [`S/Components/Settings/AgentSettingsPanel.razor`](../AIStoryBuildersV2.Shared/Components/Settings/AgentSettingsPanel.razor) | Modified | Replace the paid checkbox with the switch, note and warning (§6.6); `@key` redraw like `deleteKey` |
| [`S/wwwroot/app.css`](../AIStoryBuildersV2.Shared/wwwroot/app.css) | Modified, only if needed | Reuse `.asb-agent-switch`; add nothing unless the layout needs it |
| [`AIStoryBuildersV2.Tests/Mcp/AgentAccessTests.cs`](../AIStoryBuildersV2.Tests/Mcp/AgentAccessTests.cs) | Modified | `FakePrompt.Notices`; tests in §10 |
| Any other `IAgentPrompt` implementation | Modified | Add `NotifySpendAsync`. Search `: IAgentPrompt` before AS-T1; today only `DialogAgentPrompt` and `FakePrompt` exist. |
| [UI-Behavior-Spec.md §21](UI-Behavior-Spec.md#21-ai-agents-both-apps) | Modified | Safety row, warning, toast |
| [User-Guide.md §14](User-Guide.md#14-connect-an-ai-agent) | Modified | "Choose what agents may do" bullet, toast, how to stop |
| [Contracts.md MC §6.4, MC §6.5, WM §6](Contracts.md#mc-64-mcp-settings) | Modified | Switch semantics, description text, `confirmWithUser`, `NotifySpendAsync`, and correct `AgentGate` return types |
| [Architecture.md MC §7.4, MC §9, WM §5.2, WM §7](Architecture.md#mc-74-paid-tool-via-mcp) | Modified | Flow 7.4 branch "asking is off → log, toast, run"; security text |
| [Decisions.md](Decisions.md) | Modified | New "AS" section with AS-D1 to AS-D11 and AS Q1 to AS Q3 |
| [Implementation-Tasks.md](Implementation-Tasks.md) | Modified | New "AS" section: §8, §12 (AS-T1 to AS-T4), §13 |
| [Development-And-Testing.md WM §9](Development-And-Testing.md#wm-9-test-plan-webmcp-and-the-shared-agent-limits) | Modified | New test rows; manual check |
| [SecurityReview.md E-9](SecurityReview.md#accepted-risks-and-exclusions) | Modified | Mention the switch, the toast and `confirmWithUser` |
| [Docs/README.md](README.md#parts-and-how-to-cite-them) | Modified | Add part **AS** row; link this plan |
| `Docs/images/user-guide/65-…`, `66-…` | Modified | Retake: the Safety group changes |

## 9. Security and privacy

| Concern | Handling |
|---|---|
| A prompt-injected agent spends without anyone noticing | Off by default; turning it on needs a warning click; a toast per call; MC-D4 estimate ids still bind tool and arguments, single-use, refused if counts rose; one media job at a time (unchanged) |
| The toast leaks secrets | It shows only `AgentQuestion` facts, which are schema arguments plus the estimate (SEC-030). No tool reads or returns a key (MC-D7). |
| Logs hold arguments | The new line is `MCP\|{tool}\|auto-approved` only (SEC-006 rules) |
| An agent turns the switch on | No tool can: in `Shared/Mcp`, only [`AgentGate`](../AIStoryBuildersV2.Shared/Mcp/AgentGate.cs#L30) and [`AgentToolBridge`](../AIStoryBuildersV2.Shared/Mcp/AgentToolBridge.cs#L10) take `McpSettingsService`, and neither tool body saves it. Keep it that way: no new tool may write `McpSettings`. |
| Browser: another tab turns it on | Same as today: `ReloadAsync` applies it everywhere; the toast appears in the tab that owns `UiScope` |
| A click on the toast is lost to a race | `UpdateAsync` serializes in-app updates and re-reads the store (AS-D10) |
| Accepted risk | E-9 (no spend cap) stays accepted. Update its text: the human gate is now the agent's chat when the switch is on. |

## 10. Test plan

Unit tests in [AgentAccessTests.cs](../AIStoryBuildersV2.Tests/Mcp/AgentAccessTests.cs). `FakePrompt` gets `public readonly List<AgentQuestion> Notices = [];`, `public bool ThrowOnNotify;` and `public TaskCompletionSource? HoldNotify;`. `NotifySpendAsync` records the question first, then throws or waits on `HoldNotify` when set. The test window (`OpenWindow()`) runs work inline, so a notice is recorded before the call returns.

| Test | Setup | Asserts |
|---|---|---|
| `Spending_without_asking_runs_and_tells_the_user` | `ConfirmPaid = false`, `OpenWindow()`, `ai_story_beats` through the **bridge** (`Invoke`) | First call's JSON has `confirmWithUser`. Second call runs (`chat.Requests` not empty). `_prompt.Asked` empty. One notice, with `CostsMoney` and an `Input tokens` fact. Two identical calls give two notices. |
| `Spending_without_asking_runs_with_no_window` | `ConfirmPaid = false`, no `OpenWindow()`, `ai_story_beats` | Runs; no notice; no `NeedsWindow` error |
| `Asking_on_keeps_the_estimate_plain` | Extend `Spending_asks_first_with_the_estimate`, through the bridge | First response has no `confirmWithUser` property |
| `Spending_without_asking_still_needs_a_fresh_estimate` | `ConfirmPaid = false` | No id → estimate only, nothing runs. Reusing an id → "Get a new estimate". |
| `A_stuck_or_failing_notice_does_not_stop_the_call` | `ConfirmPaid = false`, `OpenWindow()`; case 1 `HoldNotify` never completes; case 2 `ThrowOnNotify = true`; case 3 a `LogService` subscriber that throws | The call returns its result in every case |
| `A_spend_waits_for_no_open_question` | `ConfirmDestructive = true`, a delete question held open (a `FakePrompt` whose `ConfirmAsync` waits on a `TaskCompletionSource`), then a paid call with `ConfirmPaid = false` | The paid call finishes while the delete question is still open |
| `A_verified_model_change_stays_free` | Extend `Testing_a_model_costs_money_so_it_needs_an_estimate_and_asks` with `ConfirmPaid = false` | Switching to a verified model gives no question and no notice |
| `Paid_descriptions_tell_the_agent_to_ask` | Catalog | Every `Paid` tool's description contains the §6.4 sentence; no unpaid tool does |
| `Updates_apply_to_the_latest_settings` | `McpSettingsJsonTests` or a new class; `MemoryMcpSettings` changed behind the service's back, then `UpdateAsync(s => s with { ConfirmPaid = true })` | The store keeps the outside change **and** `ConfirmPaid = true`. Two parallel `UpdateAsync` calls changing different fields keep both. |

Not unit-tested, because the test host has no Radzen notification host or real window scope: toast rendering, `Payload` de-duplication, the click handler and layout switches. Manual checks M2, M3 and M5 cover them.

Manual (both apps, sample story, simulated or cheap provider). The agent-driven steps need a person with an MCP client or a WebMCP agent ([DE §5](Development-And-Testing.md#de-5-steps-that-need-a-person)); without one, drive the same tool calls from a script as [WM-T7](Implementation-Tasks.md#wm-12-implementation-tasks) did, and record that a real agent wasn't used.

| # | Step | Expected |
|---|---|---|
| M1 | Turn the switch on | Warning; **Keep asking** leaves it off; **Turn on** saves |
| M2 | From an agent, run `ai_story_beats` twice with the id | Agent shows the estimate in chat; no app dialog; toast appears |
| M3 | Click the toast | "Asking again"; asking is back on; next paid call shows the dialog |
| M4 | Browser: two tabs | Switch change in one shows in the other |
| M5 | Run the same paid call twice within 8 s | Two toasts |

## 11. Risks and mitigations

| Risk | Likelihood | Mitigation |
|---|---|---|
| The agent ignores `confirmWithUser` and spends at once | Medium | Off by default; the warning; the toast and one-click stop; estimate ids still need two calls; most MCP clients ask before each tool call |
| Many toasts during `media_create_all` | Low | It is one paid call, so one toast: `ConfirmPaidAsync` has a single caller, [`Priced`](../AIStoryBuildersV2.Shared/Mcp/McpToolCatalog.cs#L177), and the media job's own steps don't go through it |
| Users can't find the old "Ask me…" option | Low | Same place, same group; the User Guide is updated |
| The toast blocks on a busy dispatcher | Low | `TellAsync` isn't awaited (AS-D9); a test holds the notice forever and the call still returns |
| A thrown log subscriber stops the call | Low | The log line is written inside `TellAsync`'s `try` |
| Two identical toasts merge into one | Medium | Unique `Payload` (AS-D11); manual check M5 |
| `confirmWithUser` shows as `null` | Low | The AS-T1 test asserts the property is absent |
| Unrelated tests break because `IAgentPrompt` gains a member | Certain, small | Update `FakePrompt` in the same PR |

## 12. Implementation tasks

Each task is one PR. Run the three commands in [AGENTS.md](../AGENTS.md) before ticking.

- [x] **AS-T1 Gate, settings update and agent hint.** `McpSettingsService.UpdateAsync`; `IAgentPrompt.NotifySpendAsync`; `AgentGate` (`LogService`, `ConfirmWithUser`, `AsksBeforeSpendingAsync`, fire-and-forget `TellAsync`); paid description sentence; `confirmWithUser` in `Priced`; `FakePrompt` additions; a temporary `NotifySpendAsync` in `DialogAgentPrompt` that returns `Task.CompletedTask`; every unit test in §10. *Done when:* the new tests and all existing `AgentAccessTests`/`McpToolTests` pass, and with asking on, a paid call behaves exactly as before.
- [ ] **AS-T2 Settings switch.** Replace the paid checkbox in `AgentSettingsPanel` with the switch, note and warning; save through `UpdateAsync` after the warning; redraw on **Keep asking**. *Done when:* manual checks M1 and M4 pass in both apps, and the delete option behaves as before.
- [ ] **AS-T3 Spend toast.** `DialogAgentPrompt.NotifySpendAsync` shows the toast (§6.6) with a unique `Payload`; clicking it calls `UpdateAsync(s => s with { ConfirmPaid = true })` and shows "Asking again" or the error. *Done when:* manual checks M2, M3 and M5 pass in the Windows app and the browser app, and after M3 the switch from AS-T2 shows off.
- [ ] **AS-T4 Docs and screenshots.** Every doc row in §8, including the Contracts drift fix, the Decisions and Implementation-Tasks "AS" sections, and the README part row; retake screenshots 65 and 66. *Done when:* no doc still says only "Ask me before anything that costs money", and both screenshots show the new switch.

## 13. Acceptance criteria

| # | Criterion |
|---|---|
| AS1 | With default settings, a paid agent call shows the dialog exactly as before, in both apps. |
| AS2 | With the switch on, no paid agent call opens the spend dialog, in either app, and the gate doesn't refuse it for lack of a window. File pickers, delete dialogs and tools that need the window for their own work are unchanged. |
| AS3 | With the switch on and the window open, each approved paid call shows its own toast, and clicking it turns asking back on. A stuck or failing toast never delays or stops the call. |
| AS4 | Every call that enters the priced flow still needs a fresh, matching estimate id, and is refused if counts rose. Switching to a verified model stays free. |
| AS5 | Paid tool descriptions, and estimates while the switch is on, tell the agent to confirm with the user. |
| AS6 | Delete confirmations are unchanged. |
| AS7 | No log line, toast or result contains an API key or tool arguments beyond the schema facts already shown in the dialog. |
| AS8 | Docs and screenshots 65 and 66 match the new switch. |

## 14. Open questions

| # | Question | Default if unanswered |
|---|---|---|
| AS Q1 | Should the toast stay until closed (sticky) for media and video calls, which cost the most? | No: 8 s for all, like other info toasts |
| AS Q2 | Should the switch also apply to `chat_apply` proposals? They don't spend (the spend happened in `chat_send`) and aren't gated by `ConfirmPaid` today ([`CheckProposalAsync`](../AIStoryBuildersV2.Shared/Mcp/AgentGate.cs#L55)). | No change |
| AS Q3 | Should the switch be hidden when no group that has paid tools (AI writing, Media, Files, Settings) is ticked? | No: always shown; the gate already refuses tools in groups that are off |
