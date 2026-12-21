# WebMCP in the browser app (WM)

Status: plan, not started. Prefix: **WM**. When work starts, copy WM 8, WM 12 and WM 13 into [Implementation-Tasks.md](Implementation-Tasks.md) the same way as the MC sections, and link this file from [AGENTS.md](../AGENTS.md).

## WM 1. Goal
The browser (WebAssembly) app gets the same AI agent access that the Windows app has through its MCP server ([MC](Implementation-Tasks.md#create-all-media-and-the-mcp-server-mc)). It uses **WebMCP**, so no server is needed. The page registers the same tools with the browser through `navigator.modelContext`, and an AI agent running in that browser can call them while the tab is open.

The user turns it on with one switch in Settings and can choose which groups of tools agents may use. It is off by default.

## WM 2. Background
- WebMCP is a proposed web standard from the W3C Web Machine Learning Community Group. A page calls `navigator.modelContext.registerTool({ name, description, inputSchema, execute })` (or `provideContext({ tools })`), and an agent in the same browser can list and call those tools. Tools run in the page, with the page's own data and sign-ins.
- Browser support is early and may sit behind a flag. The exact API name and shape must be checked in WM-T1 before any other work. Until then, the names in this plan are placeholders.
- Agents that can call WebMCP tools include a browser's built-in assistant, or an extension that bridges WebMCP to an MCP client. Desktop MCP clients can't reach a browser tab directly.
- The Windows app keeps its MCP server unchanged. Both apps use one tool catalog in Shared.

## WM 3. Scope
In scope:
- Registering every tool from `McpToolCatalog` through WebMCP in the browser app.
- A Settings panel to turn it on, pick tool groups, require confirmation for paid and destructive tools, and see status.
- Detecting when the browser doesn't support WebMCP, and saying so plainly.
- Tests, a security review entry, and updated documentation and screenshots for **both** apps (WM 10).

Out of scope:
- WebMCP in the Windows app. Its web view would only reach agents inside that web view, and it already has the MCP server.
- Any new tools. The tool list stays the one in [MC §6.5](Contracts.md#mc-65-mcp-tools) plus the tools added since.
- Shipping or recommending a particular browser extension.

## WM 4. Rules carried over
These rules from [AGENTS.md](../AGENTS.md) and the MC plan apply unchanged:
- The logic goes in Shared. The browser host adds only the JavaScript bridge, the settings store and capability flags.
- No tool reads, sets or returns an API key (MC-D7).
- Paid tools need a fresh estimate id (two steps, valid 600 s, single use). Paid calls are never retried except on HTTP 429.
- No CDN scripts. The bridge is a local file in `wwwroot/js`.
- No sync-over-async. Every bridge call is async from JavaScript to .NET.
- No keys, hostnames or personal data in code, tests, logs, docs or commits. Use placeholders such as `<server>`.
- Shared services are registered in `ServiceCollectionExtensions`, and host services in the Web project's `Program.cs`.

## WM 5. Design

### WM 5.1 Pieces
| Piece | Where | Job |
|---|---|---|
| `McpToolCatalog` | Shared (exists) | Same tools, descriptions, JSON schemas, paid and destructive flags. |
| `IAgentToolBridge` / `AgentToolBridgeService` | Shared (new) | Turns catalog tools into a host-neutral list (name, description, schema, flags), calls a tool by name with JSON input, and applies the WebMCP settings (groups, confirmation). |
| `WebMcpSettings`, `IWebMcpSettingsStore` | Shared (new) | `Enabled`, `Groups`, `ConfirmPaid`, `ConfirmDestructive`. A no-op store is the default. |
| `IWebMcpStatus` | Shared (new) | `Unsupported`, `Off`, `Registered (n tools)`, `Failed`, plus a `Changed` event. |
| `WebMcpSettingsPanel.razor` | Shared (new) | The Settings panel (WM 5.3). Shown when `Host.SupportsWebMcp`. |
| `webmcp-bridge.js` | `AIStoryBuildersV2.Web/wwwroot/js` (new) | Feature-detects `navigator.modelContext`, registers and unregisters tools, and forwards `execute` to .NET through `DotNet.invokeMethodAsync`. |
| `BrowserWebMcpHost` | `AIStoryBuildersV2.Web/Services` (new) | Implements `IWebMcpStatus`, owns the `DotNetObjectReference`, and registers or unregisters on settings change. |
| `LocalStorageWebMcpSettingsStore` | `AIStoryBuildersV2.Web/Services` (new) | Saves settings with the existing `LocalStorageKeyValueStore`. |
| `BrowserHostCapabilities` | Web (modified) | `SupportsWebMcp => true`. The MAUI host returns false. |

### WM 5.2 Flow
1. At startup, if `Enabled` is set, `BrowserWebMcpHost` asks the bridge whether WebMCP is available. If not, the status is `Unsupported` and nothing else happens.
2. It gets the filtered tool list from `AgentToolBridgeService` and passes it to `webmcp-bridge.js`, which registers each tool.
3. When an agent calls a tool, `execute(input)` calls `[JSInvokable] InvokeToolAsync(name, json)`. That runs the same `AIFunction` that the Windows MCP server runs and returns the same JSON text.
4. If the tool is paid or destructive and confirmation is on, the app shows its own confirmation dialog first, with the tool name, story and estimate. Where the browser offers its own WebMCP user-interaction prompt, that may be used as well. A refusal returns "The user declined." to the agent.
5. Turning the switch off, or changing groups, unregisters all tools and registers the new set. Closing or reloading the tab removes them, and they are registered again on load if `Enabled` is set.
6. Changes made by tools raise `StoryChanged`, so the open page refreshes, as in the Windows app ([MC §6.8](Contracts.md#mc-68-storychanged)).
7. In the browser, the media tools don't need "the window open", because the page *is* the window. `UiScope` is always set while the app is running.

### WM 5.3 Settings panel: easy to turn on and configure
The Settings page gets an **AI agents in this browser** panel, in the same place where the Windows app shows its MCP server panel.

- **One switch:** "Let AI agents in this browser use AI StoryBuilders". It is off by default. Turning it on registers the tools at once. There's no Save button for the switch.
- **Status line** under the switch:
  - "Ready: 109 tools available to agents in this browser."
  - "Off."
  - "This browser doesn't support WebMCP yet." with a short note on which browsers do and a link to the User Guide section.
  - "Couldn't register tools: `<error>`."
- **Tool groups**, as checkboxes, all on by default: Read stories, Edit stories, AI writing (paid), Media (paid), Knowledge base, Settings, Import and export, Delete (destructive). An agent sees only the ticked groups.
- **Safety options:**
  - "Ask me before anything that costs money." On by default.
  - "Ask me before anything that deletes." On by default, and it can't be turned off while Delete is ticked unless the user confirms a warning.
- **Test button:** "Check from this page". It runs `app_info` through the same path and shows the result, so the user knows registration works without an agent.
- **Notes**, matching the Windows wording: agents can read and change stories and spend on the user's API keys. Keys are never shown to them. The tools exist only while this tab is open.
- **First-time hint:** when the browser supports WebMCP and the switch is off, the panel shows a one-line hint. Nothing is turned on automatically.

### WM 5.4 Choices to make in WM-T1
- `registerTool` per tool, or `provideContext` with the full list. Pick whichever the shipped API supports, and keep one place in the bridge to change it.
- Whether the browser's own confirmation prompt can be used, or only the app's own dialog.
- The size limit for results. The export and media tools return paths and counts, not file bytes, which is the same as on the Windows app.

## WM 6. Contracts
```csharp
// Shared/Mcp/WebMcpSettings.cs
public sealed record WebMcpSettings(
    bool Enabled = false,
    IReadOnlySet<string>? Groups = null,   // null = all groups
    bool ConfirmPaid = true,
    bool ConfirmDestructive = true);

public interface IWebMcpSettingsStore
{
    Task<WebMcpSettings> GetAsync(CancellationToken ct = default);
    Task SaveAsync(WebMcpSettings settings, CancellationToken ct = default);
}

public enum WebMcpState { Unsupported, Off, Registered, Failed }

public interface IWebMcpStatus
{
    WebMcpState State { get; }
    int ToolCount { get; }
    string? Error { get; }
    event Action? Changed;
}

// Shared/Mcp/AgentToolBridgeService.cs
public sealed record AgentToolInfo(string Name, string Description, string InputSchemaJson,
    string Group, bool Paid, bool Destructive);

public interface IAgentToolBridge
{
    IReadOnlyList<AgentToolInfo> List(WebMcpSettings settings);
    Task<string> InvokeAsync(string name, string inputJson, CancellationToken ct = default);
}
```
- `IHostCapabilities` gets `bool SupportsWebMcp { get; }`.
- Each tool in `McpToolCatalog` gets a group name (it already has the paid and destructive flags).
- The bridge's JavaScript module exposes `isSupported()`, `register(tools, dotnetRef)` and `unregisterAll()`.

## WM 7. Security and privacy
- **Who can call the tools:** any agent running in the same browser profile that the browser gives WebMCP access to. This is wider than the Windows server's loopback-only access. The Settings note and the User Guide say so.
- **Off by default.** Nothing is registered until the user turns it on.
- **Keys are never exposed.** This is the same rule and the same test as MC-D7.
- **Confirmation** for paid and destructive tools is on by default and is enforced in Shared, not in JavaScript.
- **Estimate ids** are still required for paid tools. Confirmation is added on top of them, not used instead of them.
- **Delete:** a story that an agent deletes is exported first, as on the Windows app.
- **Logging:** tool name, result status and duration only. No inputs that could hold story text or personal data.
- **Content Security Policy:** the bridge is a local script, with no `eval` and no remote code.
- **SecurityReview.md** gets a WebMCP entry covering the points above.

## WM 8. File-by-file changes
| File | New/Modified | Change |
|---|---|---|
| `S/Mcp/WebMcpSettings.cs` | New | Settings, store interface, no-op store, status interface (WM 6) |
| `S/Mcp/AgentToolBridgeService.cs` | New | List and invoke catalog tools; groups; confirmation |
| [S/Mcp/McpToolCatalog.cs](../AIStoryBuildersV2.Shared/Mcp/McpToolCatalog.cs) and partials | Modified | Group name per tool |
| [S/Hosting/HostContracts.cs](../AIStoryBuildersV2.Shared/Hosting/HostContracts.cs) | Modified | `SupportsWebMcp` |
| [S/Hosting/ServiceCollectionExtensions.cs](../AIStoryBuildersV2.Shared/Hosting/ServiceCollectionExtensions.cs) | Modified | Register bridge service, settings service, no-op store and status |
| `S/Components/Settings/WebMcpSettingsPanel.razor` | New | Panel (WM 5.3) |
| `S/Components/Mcp/AgentConfirmDialog.razor` | New | Confirmation dialog for paid and destructive tools |
| [S/Pages/Settings.razor](../AIStoryBuildersV2.Shared/Pages/Settings.razor) | Modified | Show the panel when `Host.SupportsWebMcp` |
| [S/Pages/Help.razor](../AIStoryBuildersV2.Shared/Pages/Help.razor) (in-app help) | Modified | "Connect an AI agent" for both apps |
| `AIStoryBuildersV2.Web/wwwroot/js/webmcp-bridge.js` | New | Feature detection, register, unregister, execute forwarding |
| `AIStoryBuildersV2.Web/Services/BrowserWebMcpHost.cs` | New | Status, registration, `[JSInvokable]` entry point |
| `AIStoryBuildersV2.Web/Services/LocalStorageWebMcpSettingsStore.cs` | New | Settings store |
| [AIStoryBuildersV2.Web/Services/BrowserHostCapabilities.cs](../AIStoryBuildersV2.Web/Services/BrowserHostCapabilities.cs) | Modified | `SupportsWebMcp => true` |
| [AIStoryBuildersV2.Web/Program.cs](../AIStoryBuildersV2.Web/Program.cs) | Modified | Register host services; start the host after build |
| [AIStoryBuildersV2/Services/MauiHostCapabilities.cs](../AIStoryBuildersV2/Services/MauiHostCapabilities.cs) | Modified | `SupportsWebMcp => false` |
| `AIStoryBuildersV2.Tests/Mcp/WebMcpBridgeTests.cs` | New | WM 9 |
| Docs and screenshots | Modified | WM 10 |

## WM 9. Tests
- **Same list:** the bridge lists exactly the catalog's tools, with the same names, schemas and flags.
- **Same result:** for a sample of read, edit and paid-estimate tools on the fixture story, `InvokeAsync` returns the same JSON as the MCP server path.
- **Groups:** unticked groups are not listed and can't be invoked by name.
- **Confirmation:** paid and destructive tools wait for confirmation when it is on; a refusal returns "The user declined." and changes nothing.
- **Estimate ids:** a paid tool without a fresh id still only estimates.
- **Keys:** no result or log line contains a key (reuses the MC Keys test over the bridge).
- **Unsupported browser:** with `navigator.modelContext` missing, the status is `Unsupported` and no error is logged.
- **Browser check (manual, scripted):** in a browser with WebMCP turned on, an agent lists the tools, reads the fixture story, makes an edit that appears on screen, and gets a paid estimate. Use simulated providers so nothing is charged.
- The three commands in AGENTS.md pass before each task is ticked.

## WM 10. Documentation and screenshots (both apps)
All documentation must be updated, including screenshots, for **both** the Windows (desktop) app and the WebAssembly (browser) app. Today the docs say the browser version "doesn't have" agent access; that changes everywhere.

| Document | Change |
|---|---|
| [User-Guide.md](User-Guide.md) | Rewrite "Connect an AI agent" with two parts: **Windows app (MCP server)** and **Browser app (WebMCP)**. Cover turning it on, tool groups, confirmations, the unsupported-browser message, and what each kind of agent can reach. Update the error table. |
| [UI-Behavior-Spec.md](UI-Behavior-Spec.md) | The new panel, status lines, test button and confirmation dialog; which panel each app shows. |
| [Architecture.md](Architecture.md) | The bridge, the shared tool path and the host split. |
| [Contracts.md](Contracts.md) | The WM 6 contracts. |
| [Decisions.md](Decisions.md) | Why WebMCP for the browser, why off by default, why confirmation is enforced in Shared. |
| [Development-And-Testing.md](Development-And-Testing.md) | WM 9 tests and how to run the manual browser check. |
| [SecurityReview.md](SecurityReview.md) and its infographic | WebMCP entry (WM 7). |
| [README.md](../README.md), [Docs/README.md](README.md) | Feature lists say both apps support AI agents, each in its own way. |
| [AGENTS.md](../AGENTS.md) | Link this plan; add the WebMCP rules (off by default, confirmation enforced in Shared, no remote scripts). |
| In-app Help page | Same content as the User Guide section, for both apps. |
| Help videos and their scripts, where they cover Settings or agents | Re-record or edit the scenes that show the Settings page. |

**Screenshots** in [images/user-guide](images/user-guide) to retake or add, each in both apps where the screen differs:
- `01-settings-first-run.png`, `02-settings-providers.png`, `04-settings-saved.png`: the Settings page now shows an agent panel in both apps (MCP server on Windows, WebMCP in the browser).
- `59-logs.png`: if tool calls appear in the log.
- `64-help.png`: the updated Help page.
- New: `65-settings-mcp-server-windows.png`, `66-settings-webmcp-browser.png`, `67-webmcp-unsupported.png`, `68-agent-confirm-paid.png`, `69-agent-edit-refreshes.png`.
- Every screenshot that shows Settings, Help or agent activity is checked in both apps. Where the two apps look different, the guide shows both, labeled **Windows app** and **Browser app**.
- Screenshots use the sample stories only: no keys, no real account names, no personal data.

## WM 11. Risks
| Risk | Mitigation |
|---|---|
| The WebMCP API changes or ships late. | The bridge is one small file; WM-T1 pins the shape; the feature stays off by default and says when it's unsupported. |
| Few users have an agent that can call WebMCP. | The Settings note and User Guide explain which agents can; the Windows MCP server stays available. |
| Wider exposure than loopback. | Off by default, tool groups, confirmations enforced in Shared, keys never exposed. |
| Large results (exports, media lists). | Return paths and counts only, as today. |
| Long media jobs outlive the call. | Same pattern as MCP: start returns at once; the agent polls `media_status`. |

## WM 12. Implementation tasks
Each task is one PR. Run the three commands in [AGENTS.md](../AGENTS.md) before ticking.

- [ ] **WM-T1 Spike.** Confirm the current WebMCP API and which browsers support it; register a single `app_info` tool from the browser app and call it from an agent. *Done when:* the call works and WM 5.4 choices are written into Decisions.md.
- [ ] **WM-T2 Shared bridge.** `AgentToolBridgeService`, tool groups in the catalog, settings and status contracts, no-op defaults. *Done when:* the Same list, Same result and Groups tests pass.
- [ ] **WM-T3 Browser host.** `webmcp-bridge.js`, `BrowserWebMcpHost`, settings store, capability flags. *Done when:* every tool registers in a supporting browser, and the status is `Unsupported` elsewhere.
- [ ] **WM-T4 Settings panel.** Switch, status, groups, safety options, test button, first-time hint. *Done when:* the switch registers and unregisters tools at once, and the panel shows only in the browser app.
- [ ] **WM-T5 Confirmation.** `AgentConfirmDialog`, enforced in Shared. *Done when:* the Confirmation and Estimate id tests pass.
- [ ] **WM-T6 Security.** Keys test over the bridge, logging rules, SecurityReview entry. *Done when:* tests pass and the entry is merged.
- [ ] **WM-T7 Browser check.** The scripted manual check in WM 9 with simulated providers. *Done when:* it passes in a supporting browser; others noted as unsupported.
- [ ] **WM-T8 Documentation and screenshots.** Everything in WM 10, for both the Windows app and the browser app. *Done when:* every listed doc is updated, every listed screenshot is retaken or added in both apps, and no doc says the browser version lacks agent access.

## WM 13. Acceptance criteria
| # | Criterion |
|---|---|
| WA1 | The browser app's Settings has a WebMCP panel; it is off by default. |
| WA2 | Turning it on registers the tools at once in a supporting browser; turning it off removes them. |
| WA3 | In a browser without WebMCP, the panel says so and nothing fails. |
| WA4 | Tool groups limit what agents can list and call. |
| WA5 | Paid and destructive tools ask the user first by default; paid tools still need a fresh estimate id. |
| WA6 | Tool results match the Windows MCP server for the same story and input. |
| WA7 | No result or log line contains an API key. |
| WA8 | Changes made by an agent appear on the open page without reloading. |
| WA9 | The Windows app's MCP server is unchanged and still passes its tests. |
| WA10 | All documentation and screenshots are updated for both the Windows app and the browser app. |
