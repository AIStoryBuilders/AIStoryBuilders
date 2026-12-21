# Create All Media and the MCP Server: Implementation Plan

| | |
|---|---|
| Status | Built 2026-12-20; B4 (scripted browser run) and the MSIX check in M3 not yet done |
| Product version | 5.1 (next minor after [AppRelease.Version](../AIStoryBuildersV2.Shared/Hosting/AppRelease.cs) 5.0) |
| Tasks | B1–B5 (create all media), M1–M9 (MCP server) |
| Builds on | [Story-Media-Plan.md](Story-Media-Plan.md) (SM decisions, `.stybldmedia`), [AIStoryBuildersV2-Plan.md](AIStoryBuildersV2-Plan.md) (D decisions), [SecurityReview.md](SecurityReview.md) (SEC-001) |

### Terms and placeholders

| Term | Meaning |
|---|---|
| Section | One paragraph of the manuscript (the UI says "section"). |
| Style | The image style. Code: `ImageStyle { Sketch, Cartoon, Realistic }`; the UI shows `Sketch` as **Storyboard**. |
| Missing only | Make what is absent, stale (inputs changed) or failed. Skip what is current. |
| Recreate all | Make every image, recording and clip in scope again, even if current. |
| MCP | Model Context Protocol. An outside AI agent ("MCP client") calls the app's tools over HTTP. |
| `<port>` | The MCP port. Default `47321`. |
| `S/` | `AIStoryBuildersV2.Shared/` |

---

## 1. Summary

Two features in one plan:

1. **Create all media.** A **Create all media** button on each chapter and one for the whole story. A dialog asks for the **style** (Storyboard, Cartoon or Realistic) and **Missing only** or **Recreate all**. One job then makes reference sheets, section images, narration, AI motion clips (when a motion key is set), one audiobook per chapter and one video. It works in both the Windows app and the browser app.
2. **MCP server.** The Windows app can run a local MCP server on `http://127.0.0.1:<port>/mcp` that exposes the app's features as tools: stories, chapters, sections, characters, locations, timelines, knowledge base, AI writing, story chat, import and export, and media (including create all media). No authentication, because it listens on loopback only. A setting turns it on and off; it is **off by default**. The browser app has no MCP server, because a web page can't listen on a port. It hides the setting.

## 2. Goals and non-goals

### Goals

| # | Goal |
|---|---|
| G1 | One click makes every kind of media for a chapter or the whole story, in a chosen style. |
| G2 | The user chooses Missing only or Recreate all, and sees counts before anything is paid for. |
| G3 | Choosing a style for a run doesn't change the style the Media tab shows, and keeps other styles' files. |
| G4 | Create all media works the same in the Windows app and the browser app. |
| G5 | An MCP client on the same computer can do everything a user can do in the app, without a password. |
| G6 | Paid work through MCP (AI text, media) needs an estimate first, so one call can't spend money by surprise. |
| G7 | API keys can never be read through MCP. |
| G8 | The open app shows changes made through MCP. |

### Non-goals

| Non-goal | Why |
|---|---|
| MCP in the browser app | A web page can't open a listening socket; stories live inside the browser tab (decision BM-D7). |
| MCP access from other computers | Loopback only; no auth (MC-D2). |
| Prices in money | Counts only, as today (Story-Media-Plan SM22). |
| A persistent job queue that survives closing the app | Re-running resumes through input hashes (SM17). |
| New media kinds or providers | Uses the existing image, speech and motion clients. |
| Changing V1 file formats or `.stybldmedia` | Not needed. Media still goes through `IMediaStore` (AGENTS.md hard rules). |
| MCP resources, prompts or sampling | Tools only. |

## 3. Decisions

| ID | Decision | Rejected alternative | Why |
|---|---|---|---|
| BM-D1 | One combined plan for both features | One plan per feature | Owner's choice. The MCP plan reuses create all media as a tool. |
| BM-D2 | "All media" means sheets, section images, narration, motion clips (whenever a motion client exists), one audiobook file per chapter and one video for the scope | Images, narration and stills video only; or images and audiobook | Owner's choice: "Everything incl. motion". |
| BM-D3 | Add `MediaJobKind.Everything` and run every phase inside one `Run` | Chain the existing Images, Audiobook and Video jobs | Only one job may run at a time ([MediaJobService.cs:73](../AIStoryBuildersV2.Shared/Media/Jobs/MediaJobService.cs#L73)); chaining shows several dialogs, and a Video run already makes images, so chaining would encode twice. |
| BM-D4 | Add `ImageStyle? Style` to `MediaJobRequest`; `null` means `ActiveStyle` | Set `ActiveStyle` before the run | Changing `ActiveStyle` would change what the user is looking at (G3). Today `MediaWork.Style` is always `Index.ActiveStyle` ([MediaWork.cs:12](../AIStoryBuildersV2.Shared/Media/Jobs/MediaWork.cs#L12)). |
| BM-D5 | For `Everything`, `Recreate` applies to sheets, images, speech and clips | Keep Recreate for images and sheets only | Today speech and clips always pass `false` ([MediaJobService.cs:370](../AIStoryBuildersV2.Shared/Media/Jobs/MediaJobService.cs#L370), [:406](../AIStoryBuildersV2.Shared/Media/Jobs/MediaJobService.cs#L406)), so "Recreate all" wouldn't mean all. Existing kinds keep their behavior. |
| BM-D6 | A new file replaces the old one only after it is made; failures keep the old file | Delete first, then make | Existing rule SM6 ([MediaIndexService.cs](../AIStoryBuildersV2.Shared/Media/Index/MediaIndexService.cs) `AddAssetAsync`, `KeepAsync`). |
| BM-D7 | Browser app: create all media yes, MCP no | A local bridge program, or WebMCP | Owner's choice: "Windows app only". |
| BM-D8 | The audiobook is made only when every section in scope has speech; otherwise a note says so and the video is still made | Stop the whole job | Matches today's Audiobook rule ([MediaJobService.cs:423-429](../AIStoryBuildersV2.Shared/Media/Jobs/MediaJobService.cs#L423)) without losing the video. |
| BM-D10 | `Everything` checks both encoders before any paid work. If video can't be encoded, the job refuses ("This device can't encode video"). If only audio can't be encoded, it runs and skips the audiobook with a note | Check only the video encoder | Today a run picks one container ([MediaJobService.cs:239-245](../AIStoryBuildersV2.Shared/Media/Jobs/MediaJobService.cs#L239)); `Everything` writes both kinds. |
| BM-D11 | `Everything` replaces its own earlier outputs for the same scope and style: after the new file is saved, older `Everything` outputs with the same file name are deleted | Keep every output, as other kinds do | Repeated runs would fill browser storage (OPFS) with duplicate audiobooks and videos ([MediaJobService.cs:486-490](../AIStoryBuildersV2.Shared/Media/Jobs/MediaJobService.cs#L486)). Other kinds keep today's behavior. |
| BM-D9 | The dialog defaults to the chapter's scope, the active style and **Missing only** | Default to Recreate all | Recreate all repeats paid work; the safe default costs least (Media tab rule R2, [MediaTab.razor:188](../AIStoryBuildersV2.Shared/Components/StoryMedia/MediaTab.razor#L188)). |
| MC-D1 | Host MCP inside the Windows app with Kestrel and the official C# MCP SDK (`ModelContextProtocol.AspNetCore`, Streamable HTTP) | stdio transport; `HttpListener` with a hand-written transport | stdio would make the client start a second copy of the app, with a different story state. Kestrel is the SDK's supported HTTP host **(assumed: confirmed in task M1)**. |
| MC-D2 | Bind to `127.0.0.1` only. No auth. Reject requests whose `Host` isn't `127.0.0.1:<port>` or `localhost:<port>`, and any request with an `Origin` header that isn't `http://127.0.0.1:<port>` or `http://localhost:<port>` | Add a token | Owner's choice: no auth. The Host and Origin checks stop web pages in the user's browser from calling the server (DNS rebinding, cross-site requests). |
| MC-D3 | Off by default; a Settings switch and a port field; the server starts and stops when the setting changes, without a restart | On by default | A listening port should be opt-in. |
| MC-D4 | Edits apply at once. Paid tools (AI text, story chat, manuscript import, media) need a fresh estimate: the tool returns an `estimateId`; the caller repeats the call with it | Propose and wait for Apply in the app (SEC-001 style); or no estimate | Owner's choice. The MCP caller is the user's own agent, not the story's text, so SEC-001's "model confirms itself" risk is the caller's to manage; spending still needs a deliberate second call. |
| MC-D5 | Tool logic lives in Shared (`S/Mcp/`) as `AIFunction`s from `Microsoft.Extensions.AI`; only the Windows host references the MCP SDK and Kestrel | Put tools in the MAUI project | AGENTS.md: logic in Shared. Keeps MCP packages out of the WASM download and trimming list. |
| MC-D6 | Tools run on the Blazor web view's DI scope through a `UiScope` bridge, on its dispatcher | Build a separate root scope | Media services are scoped to the web view because they use `IJSRuntime` ([ServiceCollectionExtensions.cs:71-76](../AIStoryBuildersV2.Shared/Hosting/ServiceCollectionExtensions.cs#L71)). Without a window, media tools return "Open the app window first". |
| MC-D7 | No tool reads or writes API keys, keys' presence aside | A settings tool | G7. The public `AppSettings` view has only `ApiKeyConfigured` (see §4.4). |
| MC-D8 | A new `StoryChanged` event on `AIStoryBuildersService`, raised by the MCP layer after each edit; open views reload | Poll | No such event exists today (§4.4). |
| MC-D9 | One MCP edit at a time per story (a per-title lock). Waiting longer than 30 s returns "Story busy, try again". Media tools don't take it (the job service already allows one job) | No lock | `StoryGraphCache` has no lock around mutations ([StoryGraphCache.cs:19-34](../AIStoryBuildersV2.Shared/StoryGraph/StoryGraphCache.cs#L19)). |

## 4. Current state

### 4.1 Media jobs

| Fact | Proof |
|---|---|
| Job kinds are `Sheets, Images, Audiobook, Video`; video modes `NarratedStills, MotionClips` | [MediaJobContracts.cs:3-4](../AIStoryBuildersV2.Shared/Media/Jobs/MediaJobContracts.cs#L3) |
| `MediaScope(Sections, Chapters)`; both null is the whole story | [MediaJobContracts.cs:7-12](../AIStoryBuildersV2.Shared/Media/Jobs/MediaJobContracts.cs#L7) |
| `MediaJobRequest(Title, Kind, Scope, Mode, Recreate, Sheets)` has no style | [MediaJobContracts.cs:16-17](../AIStoryBuildersV2.Shared/Media/Jobs/MediaJobContracts.cs#L16) |
| `IMediaJobService`: `Current`, `EstimateAsync`, `RunAsync` (throws if a job runs), `CancelAsync`, `Changed` | [MediaJobContracts.cs:32-46](../AIStoryBuildersV2.Shared/Media/Jobs/MediaJobContracts.cs#L32) |
| `EstimateAsync` saves the story, then counts sheets, images, speech characters and clips | [MediaJobService.cs:21-67](../AIStoryBuildersV2.Shared/Media/Jobs/MediaJobService.cs#L21) |
| A run does images (unless Audiobook), then speech (Audiobook or Video), then clips (Video + MotionClips), then the file | [MediaJobService.cs:232-269](../AIStoryBuildersV2.Shared/Media/Jobs/MediaJobService.cs#L232) |
| Recreate is honored only for `Images` and `Sheets` | [MediaJobService.cs:308](../AIStoryBuildersV2.Shared/Media/Jobs/MediaJobService.cs#L308), [:325](../AIStoryBuildersV2.Shared/Media/Jobs/MediaJobService.cs#L325), [:370](../AIStoryBuildersV2.Shared/Media/Jobs/MediaJobService.cs#L370), [:406](../AIStoryBuildersV2.Shared/Media/Jobs/MediaJobService.cs#L406) |
| `ShouldMake(slot, hash, recreate)`: make when recreating, or when not current and not declined with the same inputs | [MediaWork.cs:172-173](../AIStoryBuildersV2.Shared/Media/Jobs/MediaWork.cs#L172) |
| `MediaWork.Style => Index.ActiveStyle` | [MediaWork.cs:12](../AIStoryBuildersV2.Shared/Media/Jobs/MediaWork.cs#L12) |
| Audiobook files: one per chapter; refused if any section lacks speech. Video: one file for the scope, with notes for silent or imageless sections | [MediaJobService.cs:419-446](../AIStoryBuildersV2.Shared/Media/Jobs/MediaJobService.cs#L419) |
| Outputs are always added, never replaced | [MediaJobService.cs:486-490](../AIStoryBuildersV2.Shared/Media/Jobs/MediaJobService.cs#L486) |
| Images and clips are kept per style; speech has one slot | [MediaIndex.cs](../AIStoryBuildersV2.Shared/Media/Index/MediaIndex.cs) (`MediaSheet.Images`, `ParagraphMedia.Images`, `Clips`, `Speech`) |
| `ActiveStyle` defaults to `Sketch` | [MediaIndex.cs:19](../AIStoryBuildersV2.Shared/Media/Index/MediaIndex.cs#L19) |
| Style names: Sketch shows as "Storyboard" | [MediaUi.cs:15](../AIStoryBuildersV2.Shared/Components/StoryMedia/MediaUi.cs#L15) |

### 4.2 Media UI

| Fact | Proof |
|---|---|
| `MediaUi.CreateAsync(request, confirm)`: estimate, confirm dialog, run, notify; "Nothing to create" only for Images and Sheets | [MediaUi.cs:18-43](../AIStoryBuildersV2.Shared/Components/StoryMedia/MediaUi.cs#L18) |
| Media tab Create panel: kind (Images, Audiobook, Video), From (selected, each chapter, Complete story), video mode, **Review and create** | [MediaTab.razor:35-61](../AIStoryBuildersV2.Shared/Components/StoryMedia/MediaTab.razor#L35) |
| Style picker in the Media tab header changes `ActiveStyle` | [MediaTab.razor:15-18](../AIStoryBuildersV2.Shared/Components/StoryMedia/MediaTab.razor#L15) |
| Encode check before Audiobook or Video | [MediaTab.razor:262](../AIStoryBuildersV2.Shared/Components/StoryMedia/MediaTab.razor#L262) |
| Chapter header buttons: New Chapter, Save, Insert, Delete | [ManuscriptEditor.razor:64-76](../AIStoryBuildersV2.Shared/Components/Manuscript/ManuscriptEditor.razor#L64) |
| Selected-sections bar: Images, Audiobook, Video | [ManuscriptEditor.razor:129-139](../AIStoryBuildersV2.Shared/Components/Manuscript/ManuscriptEditor.razor#L129) |
| Capabilities: `MediaCapabilities(Images, Speech, Motion)` | [MediaSettingsContracts.cs:51](../AIStoryBuildersV2.Shared/Media/Settings/MediaSettingsContracts.cs#L51) |
| Progress bar with Stop, under the workspace tabs | [MediaProgressBar.razor](../AIStoryBuildersV2.Shared/Components/StoryMedia/MediaProgressBar.razor) |

### 4.3 Hosts

| Fact | Proof |
|---|---|
| Windows host registers host services, then `AddAIStoryBuildersV2Shared()`; no web server | [MauiProgram.cs:42-70](../AIStoryBuildersV2/MauiProgram.cs#L42) |
| The Windows app is unpackaged day to day; the Store build is MSIX with `runFullTrust` | [AIStoryBuildersV2.csproj:44-46](../AIStoryBuildersV2/AIStoryBuildersV2.csproj#L44), [Package.appxmanifest:53](../AIStoryBuildersV2/Platforms/Windows/Package.appxmanifest#L53) |
| The browser app is static files (`Microsoft.NET.Sdk.BlazorWebAssembly`) | [AIStoryBuildersV2.Web.csproj](../AIStoryBuildersV2.Web/AIStoryBuildersV2.Web.csproj) |
| `IHostCapabilities` has `IsBrowser`, `SupportsMedia` | [HostContracts.cs](../AIStoryBuildersV2.Shared/Hosting/HostContracts.cs) |
| Media job services are scoped (web view) | [ServiceCollectionExtensions.cs:71-76](../AIStoryBuildersV2.Shared/Hosting/ServiceCollectionExtensions.cs#L71) |
| Settings page stacks panels; media panel only when `Host.SupportsMedia` | [Settings.razor:9-19](../AIStoryBuildersV2.Shared/Pages/Settings.razor#L9) |
| Media choices in `Preferences`, keys in `SecureStorage` | [MauiMediaSettingsStore.cs](../AIStoryBuildersV2/Services/MauiMediaSettingsStore.cs) |
| No `ModelContextProtocol` or Kestrel reference in any project | [AIStoryBuildersV2.csproj:89-94](../AIStoryBuildersV2/AIStoryBuildersV2.csproj#L89), [AIStoryBuildersV2.Shared.csproj](../AIStoryBuildersV2.Shared/AIStoryBuildersV2.Shared.csproj) |

### 4.4 Services an MCP server wraps

| Area | Where |
|---|---|
| Stories, chapters, sections, entities, export/import | `AIStoryBuildersService` partials in [S/Stories/](../AIStoryBuildersV2.Shared/Stories/) (`.Story.cs`, `.Edit.cs`, `.Entities.cs`, `.ExportImport.cs`, `.ManuscriptImport.cs`, `.Fingerprint.cs`, `.ReEmbed.cs`) |
| Graph reads and previewable edits (`confirmed` flag; need `StoryGraphContext.Use(title)`) | [GraphQueryService.cs](../AIStoryBuildersV2.Shared/StoryGraph/GraphQueryService.cs), [GraphMutationService.cs](../AIStoryBuildersV2.Shared/StoryGraph/GraphMutationService.cs), [StoryGraphCache.cs:41-58](../AIStoryBuildersV2.Shared/StoryGraph/StoryGraphCache.cs#L41) |
| Story chat; edits only proposed, applied by the UI's Apply | [StoryChatService.cs](../AIStoryBuildersV2.Shared/StoryChat/StoryChatService.cs) (`ProposeAsync` :484, `BuildTools` :510) |
| Knowledge base tools (`AIFunctionFactory.Create`) | [KnowledgeBaseTools.cs](../AIStoryBuildersV2.Shared/KnowledgeAssist/KnowledgeBaseTools.cs) |
| AI writing | `OrchestratorMethods` in [S/AI/](../AIStoryBuildersV2.Shared/AI/), [ParagraphAiHelper.cs](../AIStoryBuildersV2.Shared/Stories/ParagraphAiHelper.cs) |
| Change notices: only `TextEvent`, `EntityRenamed`, persistence `Changed`, KB `Changed`, `MediaIndex.Changed`; no general "story changed" event | [AIStoryBuildersService.cs](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.cs) |
| SEC-001: chat edits must not be confirmed by the model | [SecurityReview.md](SecurityReview.md) |

---

## 5. Design

### 5.1 Structure

```mermaid
flowchart LR
  subgraph Shared["AIStoryBuildersV2.Shared"]
    ChapBtn["ManuscriptEditor: Create all media"]
    StoryBtn["MediaTab: Create all media for story"]
    Dlg["CreateAllMediaDialog"]
    Ui["MediaUi.CreateAllAsync"]
    Jobs["MediaJobService: Everything kind"]
    Tools["Mcp: McpToolCatalog"]
    Ledger["Mcp: EstimateLedger"]
    Bridge["Mcp: UiScope"]
    Svc["AIStoryBuildersService + graph + KB + chat"]
  end
  subgraph Win["Windows app only"]
    Host["McpServerHost: Kestrel + MCP SDK"]
    Panel["McpSettingsPanel shown"]
  end
  Client["MCP client on this PC"]
  ChapBtn --> Dlg
  StoryBtn --> Dlg
  Dlg --> Ui --> Jobs
  Client -- "HTTP 127.0.0.1" --> Host
  Host --> Tools
  Tools --> Ledger
  Tools --> Bridge --> Jobs
  Tools --> Svc
```

### 5.2 Create all media: what runs

| Phase | Runs when | Missing only | Recreate all |
|---|---|---|---|
| Reference sheets for characters, locations and timelines used in scope | Images capability | Absent, stale or failed | All in scope |
| Section prompts | Images capability | Guessed prompts whose text changed (`NeedsPrompt`) | Same (author prompts are never overwritten) |
| Section images | Images capability | `ShouldMake(..., false)` | All |
| Voices and speakers | Speech capability | Missing guesses | Same |
| Narration | Speech capability | Not current | All |
| Motion clips | Motion capability (BM-D2) | Not current; sections with an image only | All sections with an image |
| Audiobook, one per chapter | Speech, and every section in scope has speech (BM-D8) | Always a new file | Always a new file |
| Video, one for the scope | Images | Always a new file; motion when clips were made, else narrated stills | Same |

Without a speech key the job makes a silent video and no audiobook, with a note. Without an images key the button is hidden; speech alone is not "all media" (the Audiobook button already covers it).

### 5.3 Where the buttons go

| Button | Place | Scope | Shown when |
|---|---|---|---|
| **Create all media** (icon `auto_awesome_motion`) | Chapter header tools, after Save ([ManuscriptEditor.razor:67-76](../AIStoryBuildersV2.Shared/Components/Manuscript/ManuscriptEditor.razor#L67)) | `new MediaScope(Chapters: [n])` | `can.Images` and the chapter has sections |
| **Create all media for story** | Media tab, top of the Create panel | `MediaScope.Story` | `can.Images` |

Both are disabled while `Jobs.Current is not null`.

### 5.4 The dialog (`CreateAllMediaDialog`)

| Field | Control | Default |
|---|---|---|
| Style | Three-way segmented choice: Storyboard, Cartoon, Realistic | `index.ActiveStyle` |
| What to make | Two radios: **Only missing media** / **Recreate all media** | Only missing |
| Counts | Re-estimated each time a field changes: sheets, images, speech characters, motion clips (max seconds), "Also: one audiobook per chapter and one video" | — |
| Warnings | Recreate all: "This makes every item again and you may be charged for all of it." Motion: "AI motion clips cost much more." No speech: "The video will be silent; no audiobook." | — |
| Buttons | **Create** (Primary), Cancel | — |

Nothing in scope to make and Missing only: the Create button reads **Make files only** (audiobook and video from what exists).

### 5.5 MCP server

| Piece | Role |
|---|---|
| `McpServerHost` (Windows) | Starts Kestrel on `127.0.0.1:<port>` with `AddMcpServer().WithHttpTransport()`, maps `/mcp`, runs the Host/Origin check middleware, registers each catalog `AIFunction` as an MCP tool. Starts or stops when `McpSettings` changes. |
| `McpToolCatalog` (Shared) | Builds the `AIFunction` list (§6.5). Each tool: validates arguments, takes the per-title lock (MC-D9), sets `StoryGraphContext`, calls services, raises `StoryChanged`, returns JSON. |
| `EstimateLedger` (Shared) | Issues `estimateId`s for paid tools; each is bound to the tool name and a hash of its arguments, used once, valid for 10 minutes. |
| `UiScope` (Shared) | `UiScopeRegistrar`, rendered once in `MainLayout`, registers its injected `IServiceProvider` and its `ComponentBase.InvokeAsync` (the Blazor renderer's dispatcher, not MAUI `MainThread`). It unregisters in `Dispose`. Media tools run through it. Null when no window is open; if the scope is disposed mid-call (window reload), the tool returns "Window closed; call again". |
| `McpSettingsService` (Shared) + `IMcpSettingsStore` (host) | `Enabled`, `Port`. Windows store: `Preferences` key `asb.mcp.settings`. |
| `McpSettingsPanel.razor` (Shared) | Shown when `IHostCapabilities.SupportsMcpServer`. |

---

## 6. Contracts

### 6.1 Media job changes (`S/Media/Jobs/MediaJobContracts.cs`)

```csharp
public enum MediaJobKind { Sheets, Images, Audiobook, Video, Everything }   // Everything is new; add it last

/// <param name="Style">null: the story's ActiveStyle. Never changes ActiveStyle (BM-D4).</param>
/// <param name="Recreate">For Everything: sheets, images, speech and clips (BM-D5). Other kinds: unchanged.</param>
public sealed record MediaJobRequest(string Title, MediaJobKind Kind, MediaScope Scope,
    VideoMode Mode = VideoMode.NarratedStills, bool Recreate = false,
    IReadOnlyList<SheetKey>? Sheets = null, ImageStyle? Style = null);

public sealed record MediaEstimate(int Sections, int SheetsToGuess, int VoicesToGuess, int SheetImages,
    int ParagraphImages, int SpeechCharacters, int MotionClips, int MotionSecondsMax, int UpToDate,
    int AudiobookFiles = 0, int VideoFiles = 0);                             // new, for Everything

public sealed record MediaJobState(MediaJobRequest Request, string Stage, int Done, int Total,
    int Refused, int Failed, int Phase = 0, int Phases = 0);                 // "Step 2 of 6"
```

`MediaWork` gets `public ImageStyle Style { get; init; }`, set from `request.Style ?? index.ActiveStyle` in `PrepareAsync`. Every `ImageHash`, `SheetHash`, `ClipHash` and output name keeps using `work.Style`.

For `Everything`, `Mode` is ignored: MotionClips when `GetMotionAsync()` is not null, else NarratedStills.

`Run.ExecuteAsync` asks the renderer for both `VideoContainer` and `AudioContainer` (BM-D10). `FilesAsync` and `FileAsync` take an explicit `MediaOutputKind` instead of branching on `request.Kind`. `MediaOutput` gains `string? Group` (for example `everything:c2:Cartoon`), used by BM-D11 to find earlier outputs.

**Clips depend on speech.** The clip hash includes the clip's seconds, which come from the speech length (`RenderPlanBuilder.ClipSeconds(text, speech.Seconds)`, [MediaJobService.cs:404-405](../AIStoryBuildersV2.Shared/Media/Jobs/MediaJobService.cs#L404)). So clips are made after speech, and new speech makes clips stale. The estimate counts a clip for every section whose speech will be made, plus sections whose clip is not current, and uses `MaxClipSeconds` as the upper bound.

`MediaUi.CreateAllAsync` doesn't use the `IsFree` early return: with nothing to make it still offers **Make files only**.

### 6.2 `MediaUi`

```csharp
/// Opens CreateAllMediaDialog, then runs with confirm: false. Does nothing if a job is running.
public Task CreateAllAsync(string title, MediaScope scope);
```

### 6.3 Output names

| Kind | File name |
|---|---|
| Audiobook | `{Title} - Chapter {n}.{ext}` (unchanged) |
| Video | `{Title} - Chapter {n} ({Style}, motion).{ext}` or `{Title} - Complete story ({Style}).{ext}` (unchanged pattern, but `{Style}` is the run's style) |

### 6.4 MCP settings

```csharp
public sealed record McpSettings(bool Enabled = false, int Port = 47321);

public interface IMcpSettingsStore { Task<McpSettings> LoadAsync(); Task SaveAsync(McpSettings s); }

public sealed class McpSettingsService   // singleton in Shared
{
    Task<McpSettings> GetAsync();
    Task SaveAsync(McpSettings s);       // Port 1024–65535, else ArgumentOutOfRangeException
    event Action? Changed;
}

public interface IMcpServerStatus        // host implements; Shared panel reads it
{
    McpServerState State { get; }        // Off, Starting, Running, Failed
    string? Url { get; }                 // "http://127.0.0.1:47321/mcp"
    string? Error { get; }               // "Port 47321 is in use."
    event Action? Changed;
}

// IHostCapabilities gains:
bool SupportsMcpServer { get; }           // Windows: true. Browser: false.
```

| Key | Store | Type | Default |
|---|---|---|---|
| `asb.mcp.settings` | Windows `Preferences` | JSON of `McpSettings` | `{ "Enabled": false, "Port": 47321 }` |

### 6.5 MCP tools

All tools take and return JSON. Story-scoped tools take `title`. Section addresses are `chapter` (1-based sequence) and `section` (1-based sequence). Errors return `{ "error": "<message>" }` with MCP `isError: true`.

| Group | Tools | Paid | Notes |
|---|---|---|---|
| Stories | `list_stories`, `get_story`, `create_story`, `update_story`, `delete_story` | no | `create_story` validates with `StoryTitle.Validate`; `delete_story` stops a media job first |
| Chapters | `list_chapters`, `add_chapter`, `insert_chapter`, `update_chapter`, `delete_chapter` | no | |
| Sections | `list_sections`, `get_section`, `add_section`, `update_section`, `delete_section` | no | |
| Characters, locations, timelines | `list_*`, `add_*`, `update_*`, `rename_*`, `delete_*` | no | Renames use `RenameTarget` (refuses names in use) |
| Graph | `graph_summary`, `character_arc`, `timeline_context` | no | Wrap `IGraphQueryService` |
| Knowledge base | `kb_search`, `kb_read_page`, `kb_list_folder`, `kb_create_page`, `kb_update_page`, `kb_delete_page`, `kb_create_folder`, `kb_rename_folder`, `kb_delete_folder` | no | Use the singleton `IStoryKnowledgeBaseProvider.OpenAsync(title)` ([ServiceCollectionExtensions.cs:60](../AIStoryBuildersV2.Shared/Hosting/ServiceCollectionExtensions.cs#L60)), so no `UiScope` needed |
| AI writing | `ai_write_section`, `ai_detect_characters`, `ai_story_beats`, `ai_new_chapters` | yes | Uses `IChatClientProvider` |
| Story chat | `chat_send`, `chat_apply`, `chat_discard` | `chat_send` only | Proposals from MCP chat go to a separate pending queue keyed by `sessionId` (singleton, 30-minute expiry) and are not shown in the app. `chat_apply` applies one by `pendingId`. The chat model still can't apply its own proposals (SEC-001 holds); the MCP caller does, which MC-D4 allows. Record this in SecurityReview (M9). |
| Import and export | `export_project`, `export_word`, `import_project`, `import_manuscript` | `import_manuscript` only | File paths: see §6.7 |
| Media | `media_status`, `media_estimate`, `media_create`, `media_create_all`, `media_cancel`, `media_list_outputs` | create tools | One job at a time |
| App | `app_info`, `settings_summary` | no | `settings_summary`: provider, model, `ApiKeyConfigured`, media capabilities. Never keys. |

Example, paid two-step:

```json
// call 1
{ "name": "media_create_all", "arguments": { "title": "The Lighthouse", "chapter": 2, "style": "Cartoon", "recreate": false } }
// result 1
{ "estimateId": "e-7f3a", "expiresInSeconds": 600,
  "estimate": { "sections": 6, "sheetImages": 2, "paragraphImages": 6, "speechCharacters": 4120,
                "motionClips": 6, "motionSecondsMax": 60, "audiobookFiles": 1, "videoFiles": 1 } }
// call 2: same arguments plus the id
{ "name": "media_create_all", "arguments": { "title": "The Lighthouse", "chapter": 2, "style": "Cartoon", "recreate": false, "estimateId": "e-7f3a" } }
// result 2 (returns when the job ends)
{ "completed": true, "made": 20, "skipped": 0, "refused": 0, "failed": 0,
  "outputs": ["The Lighthouse - Chapter 2.m4a", "The Lighthouse - Chapter 2 (Cartoon, motion).mp4"], "notes": [] }
```

Omitting `chapter` means the whole story. `style` is `Storyboard`, `Cartoon` or `Realistic` (required).

### 6.6 `EstimateLedger`

```csharp
public sealed class EstimateLedger   // singleton
{
    string Issue(string tool, JsonElement args);                    // id; args hash excludes "estimateId"
    bool TryRedeem(string tool, JsonElement args, string id);       // false: unknown, used, expired or args differ
}
```

Error text when redemption fails: `Get a new estimate: call {tool} again without estimateId.`

The ledger also stores the estimate. On redeem the tool estimates again; if any count is higher, it refuses with `Costs changed: get a new estimate.` (the story, keys or another job may have changed meanwhile).

### 6.6a AI estimates

```csharp
public sealed record AiEstimate(string Model, int InputTokens, int MaxOutputTokens, int Calls);
```

| Tool | How it is counted |
|---|---|
| `ai_write_section`, `ai_story_beats`, `ai_new_chapters`, `ai_detect_characters` | Build the same prompt the UI builds; `InputTokens = TokenEstimator.EstimateTokens(messages)` ([TokenEstimator.cs:37](../AIStoryBuildersV2.Shared/AI/TokenEstimator.cs#L37)); `MaxOutputTokens` = the call's output cap; `Calls = 1` |
| `chat_send` | Per turn: history plus the new message; `Calls` = 1 (tool calls inside the turn are not counted, noted in the result) |
| `import_manuscript` | Text length of the file / chunk size = `Calls`; tokens summed per chunk |

Sample: `{ "estimateId": "e-19c2", "estimate": { "model": "<model>", "inputTokens": 5400, "maxOutputTokens": 2000, "calls": 1 } }`

### 6.7 File paths in tools

| Tool | Path rule |
|---|---|
| `export_project`, `export_word` | Written to `<documents>\AIStoryBuildersExports\{Title}.stybld` / `.docx`, where `<documents>` is the same root `MauiProgram` uses (so `ASB_DOCUMENTS` applies in tests). `ExportProject`/`ExportWordDocument` return bytes; the tool writes the file itself, never through `IFileExportService` (which opens a save dialog). Returns the full path. The caller can't choose the folder. |
| `import_project`, `import_manuscript` | Take a full local path; extension `.stybld`, or `.docx`, `.pdf`, `.txt`, `.md` as the [Import Manuscript dialog](../AIStoryBuildersV2.Shared/Components/Library/ImportManuscriptDialog.razor) allows; same size limits as the UI. |

### 6.8 `StoryChanged`

```csharp
// AIStoryBuildersService
public event Action<string, StoryChangeKind>? StoryChanged;   // title, what
public void RaiseStoryChanged(string title, StoryChangeKind kind);
public enum StoryChangeKind { Story, Chapters, Sections, Characters, Locations, Timelines, KnowledgeBase, Deleted }
```

`StoryWorkspace` and the Library page subscribe and reload the affected view. If the change is `Deleted` for the open story, the workspace returns to the Library with a toast.

### 6.9 UI strings

| Key | Text |
|---|---|
| Chapter button | Create all media |
| Story button | Create all media for story |
| Dialog title | Create all media for Chapter {n} / for the complete story |
| Settings panel title | MCP server |
| Switch | Let AI agents on this computer use AI StoryBuilders |
| Port label | Port |
| Running | Running at {url}. Agents can read and change your stories and spend on your API keys. |
| Failed | Couldn't start: {error} |
| Copy button | Copy client settings |
| Tool error, no window | Open the AI StoryBuilders window first. |
| Tool error, job running | Something is already being created. Call media_status, or media_cancel. |

---

## 7. Flows

### 7.1 Create all media from a button

```mermaid
flowchart TD
  A["Click Create all media"] --> B{"Job running?"}
  B -- yes --> B1["Toast: Already creating"]
  B -- no --> C["Open dialog: style, missing or recreate"]
  C --> D["EstimateAsync with Kind Everything"]
  D --> E{"Encoder available?"}
  E -- no --> E1["Dialog shows: this device can't encode video"]
  E -- yes --> F{"User clicks Create?"}
  F -- no --> F1["Close, nothing sent"]
  F -- yes --> G["RunAsync"]
  G --> H["Sheets and images"]
  H --> I["Voices and narration"]
  I --> J["Motion clips"]
  J --> K{"Every section has speech?"}
  K -- yes --> L["Audiobook per chapter"]
  K -- no --> L1["Note: no audiobook"]
  L --> M["Video"]
  L1 --> M
  M --> N["Toast with counts and notes"]
```

### 7.2 Failures during the job

```mermaid
flowchart TD
  P["Provider call"] --> Q{"Result"}
  Q -- "200" --> R["Save new file, then point slot at it"]
  Q -- "429" --> S["Wait Retry-After, at most 3 times"]
  S --> P
  Q -- "429 after 3 waits" --> T["Stop job: rate limited"]
  Q -- "401 or 403" --> U["Stop job: key rejected"]
  Q -- declined --> V["Mark Refused; keep old file"]
  Q -- "other error" --> W["Mark Failed; keep old file"]
  W --> X{"3 failures in a row?"}
  X -- yes --> Y["Stop job"]
  X -- no --> P
  T --> Z["Result: stopped; run again resumes"]
  U --> Z
  Y --> Z
```

Sources: 429 waits in [MediaHttp.cs:46](../AIStoryBuildersV2.Shared/Media/Clients/MediaHttp.cs#L46) (`Max429Waits = 3`); failures in a row at [MediaJobService.cs:588](../AIStoryBuildersV2.Shared/Media/Jobs/MediaJobService.cs#L588). Storage full stops the job with "Storage is full" (browser OPFS quota). Leaving the story asks, then cancels. Closing the app loses calls in flight; nothing already saved is lost.

### 7.3 MCP request

```mermaid
sequenceDiagram
  autonumber
  participant C as MCP client
  participant K as Kestrel on 127.0.0.1
  participant G as Host and Origin check
  participant T as McpToolCatalog
  participant U as UiScope
  participant S as Services
  C->>K: POST /mcp tools/call
  K->>G: check headers
  alt bad Host or Origin
    G-->>C: 403
  else ok
    G->>T: call tool
    T->>T: validate args, take title lock
    alt needs window and none open
      T-->>C: error Open the window first
    else
      T->>U: InvokeAsync on web view scope
      U->>S: run
      S-->>T: result
      T->>S: RaiseStoryChanged
      T-->>C: JSON result, or Window closed if the scope ended mid-call
    end
  end
```

### 7.4 Paid tool via MCP

```mermaid
flowchart TD
  A["Call paid tool without estimateId"] --> B["Compute estimate"]
  B --> C["Ledger.Issue: id bound to args"]
  C --> D["Return estimate and id"]
  D --> E["Call again with id"]
  E --> F{"TryRedeem"}
  F -- "unknown, used, expired or args differ" --> G["Error: get a new estimate"]
  F -- ok --> H{"Key configured?"}
  H -- no --> I["Error: add a key in Settings"]
  H -- yes --> J["Run and return result"]
```

### 7.5 Turning the server on and off

```mermaid
flowchart TD
  A["Settings: switch on, Save"] --> B["McpSettingsService.Changed"]
  B --> C["McpServerHost: stop old listener"]
  C --> D{"Enabled?"}
  D -- no --> E["State Off"]
  D -- yes --> F["Bind 127.0.0.1 port"]
  F -- "port in use" --> G["State Failed, panel shows error"]
  F -- ok --> H["State Running, panel shows URL"]
  H --> I["App closing: stop listener"]
```

---

## 8. File-by-file changes

| File | New/Modified | Change |
|---|---|---|
| [S/Media/Jobs/MediaJobContracts.cs](../AIStoryBuildersV2.Shared/Media/Jobs/MediaJobContracts.cs) | Modified | `Everything` kind, `Style`, estimate file counts, `Phase`/`Phases` (§6.1) |
| [S/Media/Jobs/MediaWork.cs](../AIStoryBuildersV2.Shared/Media/Jobs/MediaWork.cs) | Modified | `Style` becomes an init property |
| [S/Media/Jobs/MediaJobService.cs](../AIStoryBuildersV2.Shared/Media/Jobs/MediaJobService.cs) | Modified | Style override in `PrepareAsync`; estimate and run for `Everything`; recreate for speech and clips; audiobook then video in `FilesAsync`; phase counts |
| [S/Components/StoryMedia/MediaUi.cs](../AIStoryBuildersV2.Shared/Components/StoryMedia/MediaUi.cs) | Modified | `CreateAllAsync`; result text for Everything |
| `S/Components/StoryMedia/CreateAllMediaDialog.razor` | New | §5.4 |
| [S/Components/StoryMedia/MediaTab.razor](../AIStoryBuildersV2.Shared/Components/StoryMedia/MediaTab.razor) | Modified | Story button |
| [S/Components/StoryMedia/MediaProgressBar.razor](../AIStoryBuildersV2.Shared/Components/StoryMedia/MediaProgressBar.razor) | Modified | "Step n of m" |
| [S/Components/Manuscript/ManuscriptEditor.razor](../AIStoryBuildersV2.Shared/Components/Manuscript/ManuscriptEditor.razor) | Modified | Chapter button |
| [S/Hosting/HostContracts.cs](../AIStoryBuildersV2.Shared/Hosting/HostContracts.cs) | Modified | `SupportsMcpServer`, `IMcpServerStatus` |
| `S/Mcp/McpSettings.cs` | New | `McpSettings`, `IMcpSettingsStore`, `McpSettingsService` |
| `S/Mcp/McpToolCatalog.cs` and `S/Mcp/Tools/*.cs` | New | Tools per group (§6.5) |
| `S/Mcp/EstimateLedger.cs` | New | §6.6 |
| `S/Mcp/UiScope.cs`, `S/Components/UiScopeRegistrar.razor` (rendered once in [S/Layout/MainLayout.razor](../AIStoryBuildersV2.Shared/Layout/MainLayout.razor)) | New | Web view scope bridge |
| `S/Mcp/TitleLocks.cs` | New | Per-title `SemaphoreSlim` |
| [S/Stories/AIStoryBuildersService.cs](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.cs) | Modified | `StoryChanged` event (§6.8) |
| [S/Pages/StoryWorkspace.razor](../AIStoryBuildersV2.Shared/Pages/StoryWorkspace.razor), [S/Pages/Library.razor](../AIStoryBuildersV2.Shared/Pages/Library.razor) | Modified | Reload on `StoryChanged` |
| `S/Components/Settings/McpSettingsPanel.razor` | New | Switch, port, status, copy client settings |
| [S/Pages/Settings.razor](../AIStoryBuildersV2.Shared/Pages/Settings.razor) | Modified | Show panel when `Host.SupportsMcpServer` |
| [S/Hosting/ServiceCollectionExtensions.cs](../AIStoryBuildersV2.Shared/Hosting/ServiceCollectionExtensions.cs) | Modified | Register `McpSettingsService`, `McpToolCatalog`, `EstimateLedger`, `TitleLocks` (singletons), `UiScope` (singleton holder) |
| [AIStoryBuildersV2/AIStoryBuildersV2.csproj](../AIStoryBuildersV2/AIStoryBuildersV2.csproj) | Modified | Windows TFM only: `FrameworkReference Microsoft.AspNetCore.App`, `PackageReference ModelContextProtocol.AspNetCore` (version pinned in M1) |
| `AIStoryBuildersV2/Services/McpServerHost.cs` | New | Kestrel + MCP, Host/Origin middleware, start/stop, implements `IMcpServerStatus` |
| `AIStoryBuildersV2/Services/MauiMcpSettingsStore.cs` | New | `Preferences` store |
| [AIStoryBuildersV2/Services/MauiHostCapabilities.cs](../AIStoryBuildersV2/Services/MauiHostCapabilities.cs) | Modified | `SupportsMcpServer => true` |
| [AIStoryBuildersV2/MauiProgram.cs](../AIStoryBuildersV2/MauiProgram.cs) | Modified | Register host MCP services; start host after build |
| [AIStoryBuildersV2.Web/Services/BrowserHostCapabilities.cs](../AIStoryBuildersV2.Web/Services/BrowserHostCapabilities.cs) | Modified | `SupportsMcpServer => false` |
| `AIStoryBuildersV2.Tests/Media/CreateAllMediaTests.cs` | New | §10 |
| `AIStoryBuildersV2.Tests/Mcp/*.cs` | New | §10 |
| [Docs/UI-Behavior-Spec.md](UI-Behavior-Spec.md) | Modified | Buttons, dialog, settings panel |
| [Docs/User-Guide.md](User-Guide.md) | Modified | How to create all media; how to connect an agent |
| [Docs/SecurityReview.md](SecurityReview.md) | Modified | New entry for the MCP server (§9) |
| [AGENTS.md](../AGENTS.md) | Modified | Link this plan; MCP hard rules (keys never exposed; Shared has no MCP package) |

---

## 9. Security and privacy

| Threat | Control |
|---|---|
| Another computer calls the server | Bound to `127.0.0.1` only; never `0.0.0.0` or `localhost` (which may resolve to IPv6 and other interfaces). Test M3. |
| A web page in the user's browser calls `http://127.0.0.1:<port>` (CSRF, DNS rebinding) | Reject wrong `Host`; reject any `Origin` other than the server's own; for **POST** only, reject `Content-Type` other than `application/json`, which forces a CORS preflight that the server never approves. GET (event stream) and DELETE (end session) are allowed without a body. |
| Another program on the same computer calls it | Accepted risk of "no auth" (owner's choice). Off by default; the panel says what agents can do. |
| API keys leak | No tool returns `StoredSettings`, `ISettingsStore` or `IMediaSettingsStore` data; `settings_summary` returns booleans. Errors pass through the existing key redaction. Test M9 greps all tool results for a seeded fake key. |
| An agent spends money in a loop | Paid tools need a single-use estimate id (MC-D4); one media job at a time; existing no-retry-except-429 rule. |
| Story text tells the agent to do harm (prompt injection, like SEC-001) | The agent is outside the app; reads return story text as data. Docs tell users to have their agent confirm deletes. `delete_*` tools carry MCP `destructiveHint: true` (confirm the SDK supports it in M1). |
| Path traversal through import/export tools | Exports go only to the fixed exports folder with `StoryTitle`-validated names; imports check extension and size, then use the existing Zip Slip-safe importer. |
| Logs | Each call logs `MCP|<tool>|<ok/error>|<ms>` with no arguments, because arguments hold story text. |
| Personal data in docs | Docs use `<port>` and `127.0.0.1` only. |

---

## 10. Test plan

| Area | Test | Kind |
|---|---|---|
| Style | `Everything` with `Style = Cartoon` while `ActiveStyle = Sketch` makes Cartoon images and leaves `ActiveStyle` and Sketch slots unchanged | Unit, fake clients |
| Missing only | Second run with no changes makes 0 images, 0 speech, 0 clips and still writes the files | Unit |
| Recreate all | Every sheet, image, speech and clip in scope is remade; old files stay until the new one is saved | Unit |
| Failure keeps old | Fake image client fails on recreate; old asset id still in the slot | Unit |
| Scope | Chapter 2 run touches only chapter 2 sections and the sheets they use | Unit |
| Audiobook rule | One section's speech fails: no audiobook, note added, video made | Unit |
| No speech key | Silent video, no audiobook, note | Unit |
| No motion key | Narrated stills video | Unit |
| Encoders | No video encoder: refused before any call. No audio encoder: video made, audiobook skipped with a note | Unit, fake renderer |
| Outputs replaced | A second Everything run for the same scope and style leaves one audiobook per chapter and one video | Unit |
| Estimate | `Everything` estimate equals the sum of what the run makes (fake clients count calls) | Unit |
| Existing kinds | Images, Audiobook, Video, Sheets results unchanged (existing tests pass) | Unit |
| UI | Chapter and story buttons appear only with `can.Images`; disabled while a job runs | bUnit or manual **(assumed: bUnit not referenced today)** |
| Browser | Create all media for a 3-section chapter in Edge and Chrome with simulated providers (existing `w` scripts) | Scripted browser |
| MCP host | Server answers `tools/list` on `127.0.0.1:<port>`; nothing listens on other interfaces (`netstat`) | Integration, Windows |
| MCP guards | Wrong Host → 403; foreign Origin → 403; POST `text/plain` → 415; GET with `Accept: text/event-stream` and DELETE still work | Integration |
| MCP settings | Off → no listener; on → listener; port in use → Failed with message | Integration |
| Ledger | Reuse, expiry, changed arguments, wrong tool, and a higher re-estimate all refused | Unit |
| Tools | Each tool group against the fixture story in a temp `ASB_DOCUMENTS` folder | Integration |
| Keys | Seed fake keys; call every tool; no result or log line contains them | Integration |
| Refresh | Edit a section through MCP while the workspace shows it; the editor shows the new text | Manual |
| Lock | Two concurrent `update_section` calls on one story run one after the other; a call waiting over 30 s gets "Story busy"; `update_section` during `media_create_all` is not blocked | Unit |

---

## 11. Risks and mitigations

| Risk | Mitigation |
|---|---|
| Kestrel inside a MAUI Windows app may conflict with the app's packages or startup | Task M1 is a spike; if it fails, fall back to the SDK's transport over `HttpListener` **(assumed possible)** and record the change. |
| A whole-story run costs a lot | Estimate before Create; defaults are Missing only and the chapter; motion warning. |
| Long runs: an MCP call stays open for many minutes | Settled: `media_create_all` returns at once with the job id; the agent polls `media_status` until the job ends, so no call stays open for minutes. |
| UI and MCP edit the same section | Per-title lock for MCP; UI saves last-write-wins as today; `StoryChanged` refreshes the view. An open section editor dialog keeps its text; on Save it overwrites (documented). |
| Agent deletes a story by mistake | Story deletes are permanent: `DeleteStoryAsync` deletes the folder's files directly ([AIStoryBuildersService.Edit.cs:151-155](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Edit.cs#L151)). `delete_story` therefore first writes an export to the exports folder (§6.7) and returns its path. Users are told in the panel text. |
| No window open (app minimized to tray?) | The app has one window **(assumed)**; tools needing `UiScope` return a clear error. |
| Port collides with another program | Port field; clear Failed state. |
| Store (MSIX) build blocks listening | `runFullTrust` apps can listen on loopback **(assumed)**; verify in M3 with an MSIX build. |

---

## 12. Implementation tasks

Each task is one PR. Run the three commands in [AGENTS.md](../AGENTS.md) before ticking.

**Create all media**

- [x] **B1 Style per run.** Add `Style` to `MediaJobRequest`; make `MediaWork.Style` an init property set from it. *Done when:* the Style test (§10) passes and existing media tests pass.
- [x] **B2a Everything estimate.** Add `Everything`; estimate every phase, including clips after speech and file counts. *Done when:* the Estimate test passes against fake clients.
- [x] **B2b Everything run.** Phases in order, recreate for every phase, both encoders, audiobook rule, motion selection, output replacement, `Phase`/`Phases`. *Done when:* the Missing only, Recreate all, Failure keeps old, Scope, Audiobook rule, No speech key, No motion key, Encoders and Outputs replaced tests pass.
- [x] **B3 Dialog and buttons.** `CreateAllMediaDialog`, `MediaUi.CreateAllAsync`, chapter and story buttons, progress "Step n of m". *Done when:* both buttons run a simulated-provider job in the Windows app and the browser app.
- [ ] **B4 Browser check.** Run the scripted browser flow in Edge and Chrome. *Done when:* both pass; Safari noted as unverified if not available.
- [x] **B5 Docs.** UI-Behavior-Spec, User-Guide. *Done when:* both describe the buttons and dialog.

**MCP server**

- [x] **M1 Spike: Kestrel + MCP SDK in the Windows app.** Add the references for the Windows TFM only; serve one `ping` tool on `127.0.0.1:<port>`. Pin the package version. *Done when:* an MCP client lists and calls `ping`, and the Web project's publish output has no MCP or Kestrel assembly.
- [x] **M2 Settings.** `McpSettings`, stores, `SupportsMcpServer`, `McpSettingsPanel`, `IMcpServerStatus`. *Done when:* the panel shows only in the Windows app and toggling starts and stops the listener.
- [ ] **M3 Guards.** Host, Origin and Content-Type checks; loopback-only bind; logging. *Done when:* the MCP guard tests pass, including an MSIX build.
- [x] **M4a Catalog, locks, UiScope.** `McpToolCatalog`, `TitleLocks`, `UiScope` and registrar, `app_info`, `settings_summary`. *Done when:* both tools answer through the server and the Lock test passes.
- [x] **M4b Read tools.** Stories, chapters, sections, entities, graph, KB reads. *Done when:* each returns the fixture story's data.
- [x] **M5a `StoryChanged` and reloads.** The event, Workspace and Library reloads, and `update_section` as the first edit tool. *Done when:* the Refresh test passes.
- [x] **M5b Story, chapter and section edit tools.** *Done when:* their Tools tests pass.
- [x] **M5c Character, location, timeline and KB edit tools.** *Done when:* their Tools tests pass.
- [x] **M6 Ledger and paid AI tools.** `EstimateLedger`, AI writing, `chat_send`/`chat_apply`, `import_manuscript`. *Done when:* the Ledger tests pass and a paid tool refuses without an id.
- [x] **M7 Media tools.** `media_*` including `media_create_all`. *Done when:* a chapter run via MCP with simulated providers makes the same files as the button.
- [x] **M8 Import and export tools.** Fixed exports folder, import checks. *Done when:* round-trip export then import of the fixture story through MCP works.
- [x] **M9 Security review and docs.** Keys test; SecurityReview entry; User-Guide "Connect an AI agent"; AGENTS.md rules. *Done when:* the Keys test passes and docs are merged.

## 13. Acceptance criteria

| # | Criterion |
|---|---|
| A1 | Each chapter header and the Media tab have a Create all media button when an images key is set. |
| A2 | The dialog requires a style (Storyboard, Cartoon, Realistic) and offers Only missing or Recreate all. |
| A3 | A run makes sheets, images, narration, motion clips (when a motion key is set), one audiobook per chapter and a video, in the chosen style, without changing the Media tab's style. |
| A4 | Only missing makes nothing that is current; Recreate all remakes everything in scope; a failure never removes a file that existed. |
| A5 | A1–A4 hold in the browser app. |
| A6 | With the setting on, the Windows app serves MCP on `127.0.0.1:<port>/mcp`; with it off, nothing listens. |
| A7 | The browser app shows no MCP setting. |
| A8 | Every feature in §6.5 works through MCP; paid tools need a fresh estimate id. |
| A9 | No MCP result or log line contains an API key. |
| A10 | Requests with a foreign Origin or Host are refused. |
| A11 | Changes made through MCP appear in the open app without reopening the story. |

## 14. Open questions

| # | Question | Default if unanswered |
|---|---|---|
| Q1 | Should `media_create_all` return at once and let the agent poll, rather than block until done? | **Decided:** return at once; the agent polls `media_status`. |
| Q2 | Should story chat through MCP apply changes directly instead of `chat_apply`? | Keep `chat_apply` (owner's approval rule covers edits; chat proposals stay explicit). |
| Q3 | Should a second Windows app instance also try to start the server? | No: the second instance shows "Port in use". |
| Q4 | Should the default port be configurable per story library (for the `ASB_DOCUMENTS` test folder)? | No. |
| Q5 | Should Recreate all also re-guess sheet descriptions and voices? | **Decided:** no. Only media files are remade; descriptions and voices stay. |
| Q6 | Video needs an audio codec (`RenderSupport.VideoContainer` requires AAC or Opus), so "video yes, audio no" can't happen. | Decided by implementer: the audio-only skip in BM-D10 stays in the code but can't be reached; no test for it. |
| Q7 | How do MCP chat sessions stay apart from the app's? | Decided by implementer: one `StoryChatService` instance just for MCP, so one MCP conversation per story instead of a `sessionId`. Added `chat_proposals` and `chat_clear`. |
| Q8 | `create_story` without AI, or the app's AI New Story? | Decided by implementer: both. `create_story` makes an empty story for free; `ai_create_story` is paid and does what New Story does. |
| Q9 | Should `media_create` also return at once? | Decided by implementer: yes, like `media_create_all`; both are followed with `media_status`. |
| Q10 | M3 (MSIX listens on loopback) and B4 (scripted Edge/Chrome run) | Not done yet. Host, Origin, Content-Type, OPTIONS and LAN checks were run by hand against the unpackaged Windows app. |

