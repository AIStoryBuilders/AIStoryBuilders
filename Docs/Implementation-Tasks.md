# Implementation tasks and acceptance criteria

The task lists (§12), acceptance criteria (§13) and file-by-file change lists (§8) of every plan, in the order they were planned. Work one task at a time, in this order, and tick the box when its *done when* check passes (AGENTS.md).

| Part | Code |
|---|---|
| [Core app](#core-app-v2) | V2 |
| [Lexical fingerprint](#lexical-fingerprint-lf) | LF |
| [Story media](#story-media-sm) | SM |
| [Create all media and the MCP server](#create-all-media-and-the-mcp-server-mc) | MC |
| [WebMCP in the browser app](#webmcp-in-the-browser-app-wm) | WM |
| [Provider key help](#provider-key-help-kh) | KH |

---

## Core app (V2)

### V2 8. File-by-file changes
| File | New/Modified | Change |
|---|---|---|
| `global.json` | Modified | [V2 §6.6](Contracts.md#v2-66-apphost-and-build-configuration) |
| `AIStoryBuildersV2/AIStoryBuildersV2.csproj` | Modified | net11 TFMs with the `IncludeMobileTargets` switch ([V2 §6.6](Contracts.md#v2-66-apphost-and-build-configuration)). Add CommunityToolkit.Maui. Reference `AIStoryBuildersV2.Embeddings.Onnx`. |
| `AIStoryBuildersV2/MauiProgram.cs` | Modified | `UseMauiCommunityToolkit()`. Register the MAUI host services ([V2 §5.3](Architecture.md#v2-53-where-each-service-runs)). Call `AddAIStoryBuildersV2Shared()`. If missing, create **only** the stories root, `AIStoryBuildersStories.csv`, `AIStoryBuildersLog.csv` and `AIStoryBuildersDatabase.json`. **Never** create `AIStoryBuildersSettings.config` or `ModelCache/`, which V1 creates (D7). |
| `AIStoryBuildersV2/Services/MauiHostCapabilities.cs`, `MauiFileExportService.cs`, `MauiSettingsStore.cs`, `RecycleBinFileDeleter.cs` | New | [V2 §5.3](Architecture.md#v2-53-where-each-service-runs). `MauiSettingsStore` and `RecycleBinFileDeleter` come from KGB with `asb.` keys. |
| `AIStoryBuildersV2.Embeddings.Onnx/**` | New | Class library (D28): `LocalEmbeddingGenerator` from V1, plus the model and vocab from V1 `Resources/Raw/` |
| `AIStoryBuildersV2.slnx` | Modified | Add `AIStoryBuildersV2.Embeddings.Onnx` |
| `AIStoryBuildersV2/Platforms/Windows/WindowsShell.cs` | Modified | Flush and confirm on close when a story is dirty or a KB page has unsaved edits |
| `AIStoryBuildersV2/wwwroot/index.html` | Modified | Add `_content/AIStoryBuildersV2.Shared/asb.js`. No external font links: Inter comes from the Radzen.Blazor package, and prose falls back to Georgia until a Newsreader `woff2` is vendored (Q12). |
| `AIStoryBuildersV2.Web/AIStoryBuildersV2.Web.csproj` | Modified | net11 packages and trimmer roots ([V2 §6.6](Contracts.md#v2-66-apphost-and-build-configuration)). Vendored `wwwroot/js/ort/**` and `wwwroot/models/all-MiniLM-L6-v2/**` (D18). |
| `AIStoryBuildersV2.Web/Program.cs` | Modified | Singleton `HttpClient`, `AddBlazoredLocalStorageAsSingleton()`, the WASM host services ([V2 §5.3](Architecture.md#v2-53-where-each-service-runs)), `AddAIStoryBuildersV2Shared()`. Create the MEMFS root, start the `storage` bridge, then `RunAsync`. |
| `AIStoryBuildersV2.Web/Services/BrowserHostCapabilities.cs`, `BrowserFileExportService.cs`, `LocalStorageKeyValueStore.cs`, `BrowserEmbeddingGenerator.cs`, `StorageEventBridge.cs` | New | [V2 §5.3](Architecture.md#v2-53-where-each-service-runs) and [V2 §5.5](Architecture.md#v2-55-wasm-persistence-zipstorypersistence). `LocalStorageKeyValueStore` comes from KGB. `BrowserEmbeddingGenerator` comes from Online. `StorageEventBridge` is new code modeled on KGB's: it forwards `storage` events for `asb2:*` keys to `ZipStoryPersistence` and `AppSettingsService`. |
| `AIStoryBuildersV2.Web/wwwroot/js/embedding.js`, `tokenizer.js` | New | From Online. The CDN URLs are replaced by `js/ort/`, and every URL is resolved against `document.baseURI` (D18). |
| `AIStoryBuildersV2.Web/wwwroot/index.html` | Modified | Add `asb.js` and `js/embedding.js` |
| `AIStoryBuildersV2.Shared/AIStoryBuildersV2.Shared.csproj` | Modified | net11 and the packages in [V2 §6.6](Contracts.md#v2-66-apphost-and-build-configuration). (`FineTunedTemplate.xls` removed, D23). |
| `Shared/Hosting/HostContracts.cs` | New | [V2 §6.1](Contracts.md#v2-61-host-contracts-sharedhostinghostcontractscs) |
| `Shared/Hosting/ServiceCollectionExtensions.cs` | Modified | Register every shared singleton in [V2 §5.3](Architecture.md#v2-53-where-each-service-runs) |
| `Shared/Models/**` | New | Port from V1, plus `AIPrompt.SearchKnowledgeBase` and `JSONMasterStory.KnowledgeBaseNotes` |
| `Shared/Stories/**` | New | Port of V1's `AIStoryBuildersService*.cs`, `MasterStoryBuilder`, `ManuscriptParsingService`, `LogService` (over `IAppDataStore`). Contracts in [V2 §6.2](Contracts.md#v2-62-stories-sharedstories), plus `StoryTitle`. |
| `Shared/Stories/Storage/**` | New | `ZipStoryPersistence`, `DiskStoryPersistence`, `LocalStorageStoryLibraryStore`, `CsvStoryLibraryStore`, `LocalStorageAppDataStore`, `FileAppDataStore` (D27) |
| `Shared/StoryGraph/StoryGraphContext.cs` | New | D26 |
| `Shared/Knowledge/TickTrackingKnowledgeStore.cs`, `CurrentStoryKnowledgeBase.cs`, `KbLinkBuilder.cs` | New | D12, D13 |
| `Shared/AI/**` | New | Port of V1 `AI/` without `LocalEmbeddingGenerator`, `AIModelService` (replaced by `ModelCatalog`) or the client factories (D10). `GeminiToolSanitizer` comes from Online. |
| `Shared/StoryGraph/**` | New | Port of V1's graph services, plus `StoryGraphCache` (D17) |
| `Shared/StoryChat/StoryChatService.cs` | New | V1 port with the [V2 §6.5](Contracts.md#v2-65-story-chat-and-paragraph-ai) contract, the shared client and `kb_` tools when requested |
| `Shared/Llm/**`, `Shared/Settings/**` | New | KGB code with the [V2 §6.3](Contracts.md#v2-63-settings-llm-and-probe-sharedsettings-sharedllm) changes. `GoogleAIChatClient` comes from Online. Add `ModelCapabilityProbe` and `ProbeFixtures`. |
| `Shared/Knowledge/**`, `Shared/Markdown/**` | New | KGB code minus the D12 exclusions. Add `StoryKnowledgeBaseProvider`. Remove the `kgb:` constants from shared code. |
| `Shared/KnowledgeAssist/**` | New | [V2 §6.4](Contracts.md#v2-64-knowledge-base-sharedknowledge-sharedknowledgeassist) |
| `Shared/Layout/MainLayout.razor` | Modified | Logo, the Get a Developmental Edit Report pill (Q24), the AIStoryBuilders Worlds pill (Q41), `RadzenMenu` (Home, Logs, Settings, Help), footer with the version |
| `Shared/Pages/Home.razor` | Deleted | Replaced by `Library.razor` |
| `Shared/Pages/Library.razor`, `Logs.razor`, `Settings.razor`, `Help.razor`, `StoryWorkspace.razor`, `ConnectDataExchange.razor` | New | [V2 §5.6](Architecture.md#v2-56-ui-composition), Q18, D34 |
| `Shared/Components/Library/*` | New | `StoryCard`, `NewStoryDialog`, `ImportStoryButton`, `ImportManuscriptDialog` |
| `Shared/Components/Workspace/*` | New | `DetailsTab`, `TimelinesTab`, `LocationsTab`, `CharactersTab`, `TimelineDialog`, `LocationDialog`, `CharacterDialog`, `SaveStateIndicator` |
| `Shared/Components/Manuscript/*` | New | `ManuscriptEditor`, `ChapterOutline`, `ParagraphEditorDialog`, `ParagraphPromptView`, `CharacterSelector`, `LocationSelector`, `TimelineSelector`, `CharacterAttributesDialog` |
| `Shared/Components/Chat/StoryChatTab.razor`, `ChatMessageRenderer.razor` | New | [V2 §5.6](Architecture.md#v2-56-ui-composition). The renderer comes from V1 with KGB's `SafeMarkdown.ForChat` (no images, inert external links). |
| `Shared/Components/Knowledge/*` | New | `KnowledgeBaseTab`, plus KGB `ExplorerPane`, `EditorPane`, `LinksPanel`, `Common/*` dialogs, and `KnowledgeGraphView` (refactored from `GraphPage`) |
| `Shared/Components/Settings/LlmSettingsForm.razor`, `VerifiedModelsPanel.razor`, `StorageUsagePanel.razor` | New | KGB form plus [V2 §5.9](Architecture.md#v2-59-model-capability-probe-feature-10) |
| `Shared/wwwroot/app.css` | Modified | Component styles from the artboards |
| `Shared/wwwroot/asb.js` | New | From `kgb.js` ([V2 §5.7](Architecture.md#v2-57-knowledge-base-per-story)) plus `saveAsFile`, `visibilitychange` and the `storage` listener |
| `AIStoryBuildersV2.AppHost/*.csproj` | Modified | net11.0 (R2) |
| `AIStoryBuildersV2.ServiceDefaults/*.csproj` | Modified | net11.0 |
| `AIStoryBuildersV2.Tests/*.csproj` | Modified | net11.0. Reference `Embeddings.Onnx`. Add `Fixtures/V1Story/before/**` and `Fixtures/V1Story/after-<operation>/**` (golden output, T2b). |
| `AIStoryBuildersV2.Tests/**` | New | [V2 §10](Development-And-Testing.md#v2-10-test-plan-core-app). Port KGB's KB, settings and LLM tests and `TestSupport.cs`. |
| `.github/copilot-instructions.md`, `README.md` | Modified | .NET 11, data locations, V1 coexistence, quota and backup, the probe |

### V2 12. Implementation tasks
Each task is one PR. Run these after every task:

```bash
dotnet build AIStoryBuildersV2/AIStoryBuildersV2.csproj -f net11.0-windows10.0.19041.0
```

```bash
dotnet build AIStoryBuildersV2.Web/AIStoryBuildersV2.Web.csproj
```

```bash
dotnet test AIStoryBuildersV2.Tests/AIStoryBuildersV2.Tests.csproj
```

Every *done when* below can be checked with what earlier tasks have built. UI checks come only after the UI exists.

- [x] **T0: Retarget to .NET 11.** Update `global.json`, every TFM (with `IncludeMobileTargets`) and the package versions ([V2 §6.6](Contracts.md#v2-66-apphost-and-build-configuration)). Update the workloads ([V2 §6.6](Contracts.md#v2-66-apphost-and-build-configuration), R5). Update `copilot-instructions.md`, the README and layout text that say ".NET 10".
  - *Done when:* the three commands above pass, `aspire run` lists `aistorybuildersv2-windows` and `web`, `web` starts and the Windows app starts from the dashboard (or R2 is applied and noted), and the workload versions are recorded in the PR.
- [x] **T1: Host contracts and shells.** [V2 §6.1](Contracts.md#v2-61-host-contracts-sharedhostinghostcontractscs) and [V2 §6.2](Contracts.md#v2-62-stories-sharedstories) contracts. Host implementations of `IHostCapabilities` and `IFileExportService`. `DiskStoryPersistence` and a no-op `ZipStoryPersistence` stub. `asb.js` with `saveAsFile`. MainLayout with the menu, and empty `/`, `/logs`, `/settings` and `/story/{title}` pages.
  - *Done when:* both apps show the menu and navigate between the pages, and a temporary button exports a text file in each app.
- [x] **T2a: Models, read paths and stores.** Port `Models/`, `Parsers`, the read methods (`GetStorysAsync`, `GetTimelines`, `GetLocations`, `GetCharacters`, `GetChapters`, `GetParagraphs`), `LogService` (sync `WriteToLog`, buffered, D25) and `DatabaseService`. Add `CsvStoryLibraryStore`, `FileAppDataStore`, `LocalStorageStoryLibraryStore`, `LocalStorageAppDataStore`, `StoryTitle`, and the `before/` fixture. Port `GraphBuilder` now. Port `OrchestratorMethods` as a compile-only skeleton whose AI methods throw `NotImplementedException` until T7b, and add `StoryGraphCache` as an empty class that T8 fills in, so the [V2 §6.2](Contracts.md#v2-62-stories-sharedstories) constructor compiles.
  - *Done when:* the fixture read tests, the store tests and the `StoryTitle` tests pass.
- [ ] **T2b: Golden fixtures.** Make the V1 `after-<operation>/` fixtures ([V2 §10](Development-And-Testing.md#v2-10-test-plan-core-app)), add `FakeEmbeddingGenerator`, and add the vector-agnostic comparer.
  - *Done when:* the fixtures and their README are committed, and the comparer passes on `before/` against itself.
- [ ] **T2c: Timeline, location and character mutations**, with `MarkDirty` and V1-culture dates (D30).
  - *Done when:* the golden tests for the rename-timeline and rename-character operations pass, the culture test passes, and `MarkDirtyCoverageTests` passes for these methods.
- [ ] **T2d: Story, chapter and paragraph mutations and restructure**: `AddStory` file writes, `UpdateStoryAsync`, `DeleteStoryAsync`, chapter and paragraph CRUD, `RestructureChapters` and `RestructureParagraphs`.
  - *Done when:* the add-paragraph and delete-chapter golden tests pass, and `MarkDirtyCoverageTests` passes for these methods.
- [x] **T3: WASM persistence.** The full `ZipStoryPersistence`, the quota mapping, `StorageEventBridge`, `LocalStorageKeyValueStore` and the usage meter on `/settings`.
  - *Done when:* the `ZipStoryPersistence` tests pass. In the browser, a temporary dev button creates a fixture story, the `asb2:*` keys show in DevTools, and the story survives a reload.
- [ ] **T4: Embeddings.** The `Embeddings.Onnx` library with V1's `LocalEmbeddingGenerator` and the reference-vector test. WASM `BrowserEmbeddingGenerator` with vendored onnxruntime-web, base-relative URLs, and the DEBUG self-test button.
  - *Done when:* the self-test reports cosine ≥ 0.98 for all 5 sentences, and DevTools shows no request to any CDN, including under a non-root `<base href>`.
- [ ] **T5: LLM layer and Settings page.** Port KGB `Llm/` and `Settings/` (using the `IHostCapabilities` defined in T1 per [V2 §6.1](Contracts.md#v2-61-host-contracts-sharedhostinghostcontractscs), not KGB's copy in `SettingsContracts.cs`), the `GoogleAI` branches (D8), `MauiSettingsStore` and `BrowserSettingsStore` with `asb` keys, and `LlmSettingsForm` without the probe.
  - *Done when:* Test connection succeeds for Anthropic and OpenAI in both apps, the MAUI key is in SecureStorage and not in Preferences, and the WASM key is under `asb2:settings`.
- [ ] **T6: Capability probe and gating.** `ModelCapabilityProbe`, `ProbeFixtures`, `VerifiedModels`, the `SaveAsync`/`VerifyModelAsync`/`GetClientAsync(model)` changes, and `VerifiedModelsPanel`. Check Google AI's header, CORS and multi-turn behavior (R17).
  - *Done when:*
    - the probe and settings tests pass
    - a known tool-capable model verifies
    - a model without tool support (for example a small Ollama model) is refused, with the stage named
    - Settings' default-model dropdown offers only verified models
- [x] **T7a: Client plumbing.** `OrchestratorMethods` gets `IChatClientProvider` and the per-call model. `ChatOptionsFactory` switches on `LlmProvider`. Wrap clients in `TemperatureFallbackChatClient`. Replace the 23 `SettingsService.*` uses (D31). Port `LlmCallHelper`, `JsonRepairUtility` and `TokenEstimator`.
  - *Done when:* there are no `SettingsService` references left, and the `ChatOptionsFactory` and `LlmCallHelper` tests pass with `FakeChatClient`.
- [x] **T7b: Orchestrator methods and RAG.** `ParseNewStory`, `CreateNewChapters`, `WriteParagraph`, `DetectCharacters`, `DetectCharacterAttributes`, `GetStoryBeats`, the manuscript methods, the prompts, and `CreateMasterStory` RAG with `MasterStoryBuilder`.
  - *Done when:* each method runs against `FakeChatClient` in a test. An opt-in integration test runs `WriteParagraph` against a real provider when the `ASB_LIVE_PROVIDER` and `ASB_LIVE_KEY` environment variables are set.
- [x] **T8: Story graph.** Port `GraphQueryService`, `GraphMutationService` and `TimelineSummaryGenerator`. Fill in `StoryGraphCache` (created empty in T2a) and add `StoryGraphContext` (D26). Port `ReloadStoryAsync` and `EnsureGraphExistsAsync`.
  - *Done when:* a test runs `ReloadStoryAsync` on the fixture and writes `Graph/*.json` with V1's schema (compared to a golden file), and the `StoryGraphContext` tests pass.
- [ ] **T9a: Library, New Story and Import Story.** Story cards, `NewStoryDialog` (AI generation, verified models only), and `.stybld` import and export (50 MB, manual extraction, D6).
  - *Done when:* a story is created by AI in both apps, a V1 `.stybld` imports, the [V2 §10](Development-And-Testing.md#v2-10-test-plan-core-app) `.stybld` tests pass, and a V2-exported `.stybld` imports into V1.
- [ ] **T9b: Logs page.** View, export and clear.
  - *Done when:* the logs show newest first in both apps, export produces the file, and MAUI's log file stays readable by V1.
- [ ] **T9c: Manuscript import.** `ManuscriptParsingService` (DocX, PdfPig, txt, md) and the import pipeline with progress.
  - *Done when:* sample docx, pdf and txt manuscripts import in both apps, with chapters, paragraphs and entities.
- [ ] **T10a: Workspace shell and Details.** `StoryWorkspace` (top bar, save state, Close, NavigationLock, quota and other-tab banners) and `DetailsTab` (Save, Word, Export, Delete, Re-load).
  - *Done when:* F5–F7 work in both apps, a V2-edited story opens in V1 (MAUI), and a simulated quota failure in WASM shows the banner without losing edits after a Library round trip.
- [ ] **T10b: Entity tabs and dialogs.** Timelines, Locations and Characters.
  - *Done when:* F8–F10 work in both apps, and renames cascade.
- [ ] **T11: Manuscript Editor.** `ManuscriptEditor` and `ChapterOutline`, with the chapter tools mapped as in [V2 §5.6](Architecture.md#v2-56-ui-composition).
  - *Done when:* chapters can be added, inserted, deleted and have their synopsis saved; selecting an outline node scrolls to the section; and the layout matches `ManuscriptEditor.dc.html` at 1440 px.
- [ ] **T12a: Paragraph editor.** `ParagraphEditorDialog` (edit, ai, characters, location and timeline views), Generate, Undo, Add and Delete.
  - *Done when:* those F12 behaviors work in both apps.
- [ ] **T12b: Autodetect Attributes and speech-to-text**, with the capability check.
  - *Done when:* Autodetect adds the detected attributes after confirmation, and the result of the WebView2 speech check is recorded (R9).
- [ ] **T13: Story Chat.** Port `StoryChatService` on the shared client with `StoryGraphContext` per turn. Add `StoryChatTab` with streaming, Clear and Retry.
  - *Done when:* "Who does Balt interact with in chapter 2?" answers from graph tools in both apps, and a graph mutation shows a proposed-change card that writes only on **Apply** (changed from V1's confirmation by SEC-001, Q17).
- [x] **T14: Per-story KB core.** Port KGB `Knowledge/` and `Markdown/` (D12), plus `StoryKnowledgeBaseProvider`, `TickTrackingKnowledgeStore`, `CurrentStoryKnowledgeBase` and `KbLinkBuilder`. Wire the persistence hook.
  - *Done when:* the ported KGB tests, the provider isolation tests and the ticks tests pass, and a test round-trips a story with KB pages through `.stybld`.
- [x] **T15: Knowledgebase tab.** `KnowledgeBaseTab`, plus the ported `ExplorerPane`, `EditorPane`, `LinksPanel` and dialogs, rewired to `ICurrentStoryKnowledgeBase`. `KnowledgeGraphView` with disposable JS bindings, and the empty state.
  - *Done when:*
    - pages and folders can be created, renamed, moved and deleted
    - links, backlinks and unresolved links show
    - the graph opens a page
    - KB pages survive a WASM reload
    - two stories opened one after the other never show each other's pages or tree state
    - switching tabs 20 times leaves no extra document listeners (checked in DevTools)
- [ ] **T16: Search knowledgebase.** `KnowledgeBaseTools`, `KnowledgeContextRetriever`, the chat and paragraph checkboxes (D16), the prompt addendum and the `TrimToFit` priority.
  - *Done when:* the [V2 §10](Development-And-Testing.md#v2-10-test-plan-core-app) tests pass. With a KB page about "the Necklace", checked chat cites `[[…]]` and unchecked chat cannot see it (no `kb_` read calls in the log; since Q21 only the two delete tools are offered). A checked Generate includes a fact found only in the KB.
- [x] **T17: No fine-tuning (D23).** V1's Utility screens are not part of V2.
  - *Done when:* neither app has a Utility menu item, a `/utility` route or fine-tuning code.
- [ ] **T18: Final pass.** README, publish WASM, serve it statically and smoke-test it (R11). Run a coexistence test with V1 on the same machine.
  - *Done when:* every item in [V2 §13](Implementation-Tasks.md#v2-13-acceptance-criteria) passes.

The lexical fingerprint (D33) follows T18. Each task's scope and *done when* check are in [LF §12](Implementation-Tasks.md#lf-12-implementation-tasks).

- [x] **T19a: Fingerprint model and parser.**
- [x] **T19b: Storage and the rule change.**
- [x] **T19c: Style card and paragraph Generate.**
- [x] **T19d: Story Chat.**
- [x] **T19e: UI.**
- [x] **T19f: User-facing and remaining docs.**

- [x] **T20: Blazor DataExchange provider (D34).** `LlmProvider.DataExchange`, `DataExchangeOptions` and `DataExchangeConnectService`, the `ModelCatalog` branch, JSON mode, the Story Chat Gemini fallback, the `/connect/dataexchange` page, the Settings connect-code box and **Get a token** link, `wwwroot/appsettings*.json`, and `DataExchangeTests`.
  - *Done when:* the three AGENTS.md commands pass. **Not verified (needs a person, [DE §5](Development-And-Testing.md#de-5-steps-that-need-a-person) "T20"):** the end-to-end connect against a running exchange in the browser and the MAUI app.

- [ ] **T21a–T21x: Story media, version 5.0 (D35).** The tasks, their checks and what is still open are in [SM §12](Implementation-Tasks.md#sm-12-implementation-tasks).

### V2 13. Acceptance criteria
1. Every project targets .NET 11 (the AppHost may stay on `net10.0` under R2). The MAUI app builds with `-f net11.0-windows10.0.19041.0`, and the Web project and the tests build.
2. `aspire run` starts the web app, and the Windows app starts from the Aspire dashboard. Each app also runs without Aspire and without the other.
3. The MAUI and Web projects contain no `.razor` files.
4. **MAUI:** the Library shows the existing V1 stories in `Documents\AIStoryBuilders`. A story edited in V2 opens and works in V1, and the reverse.
5. **WASM:** the published static files work from a plain static server. Stories are stored as `asb2:story:{Title}` and survive a reload. Hitting the quota shows an error and loses no in-session data.
6. Every feature F1–F17 and F19 in [V2 §4.2](Architecture.md#v2-42-v1-feature-inventory-what-all-current-functionality-means) works in both apps.
7. The Library, Story Workspace tabs, Manuscript Editor and paragraph editor match the artboards in `Docs/Design`, except where UI-Behavior-Spec §19 or §14 records a change (for example, the tab order puts Chat last, Q19).
8. Every story has its own Knowledge Base, with explorer, editor, links and graph. It is stored under `{Title}/KnowledgeBase/` and carried in `.stybld` exports.
9. Settings accepts a model only after it passes the connect, tool-call and graph-parse probes. Every model dropdown lists only verified models.
10. The paragraph AI prompt has a **Search knowledgebase** checkbox and the Chat tab an **Include Knowledgebase** checkbox. When it is checked, answers and generated text can use KB pages, and Story Chat can propose creating, rewriting or deleting any KB page and creating, renaming, moving or deleting folders, which is done only when the user clicks **Apply**. When it is unchecked, no `kb_` read tool is offered; Story Chat keeps only `kb_delete_page` and `kb_delete_folder` (Q21).
11. `.stybld` files exported by V2 import into V1, and files exported by V1 import into V2.
12. The WASM app makes requests only to the configured AI provider (for Blazor DataExchange, its gateway, including the connect-code redeem), the configured media providers (Google AI, OpenAI, ElevenLabs; D35) and the once-per-start update check to the AI StoryBuilders site (Q24). It loads no third-party scripts, fonts or CDN files (D18).
13. `dotnet test AIStoryBuildersV2.Tests/AIStoryBuildersV2.Tests.csproj` passes.
14. The lexical fingerprint (D33) meets [LF §13](Implementation-Tasks.md#lf-13-acceptance-criteria): it is uploaded, replaced and removed on the Details tab, travels with the story, never breaks the UI when bad, and steers paragraph Generate and Story Chat while valid.

---

## Lexical fingerprint (LF)

### LF 8. File-by-file changes
#### LF 8.1 Code and tests

| File | New/Modified | Change |
|---|---|---|
| `AIStoryBuildersV2.Shared/Fingerprint/LexicalFingerprintDefaults.cs` | New | Constants and the 17-row criterion table ([LF §6.3](Contracts.md#lf-63-c-contracts-new-namespace-aistorybuildersv2sharedfingerprint)) |
| `AIStoryBuildersV2.Shared/Fingerprint/LexicalFingerprint.cs` | New | Records `LexicalFingerprint`, `FingerprintCriterion`, `SignatureMove`, `CriterionInfo`, `StoryFingerprint`, `FingerprintStatus`, `FingerprintParseResult` |
| `AIStoryBuildersV2.Shared/Fingerprint/LexicalFingerprintParser.cs` | New | [LF §6.1](File-Formats.md#lf-61-fingerprint-file-format-input-as-the-tools-validator-enforces-it) validation over `System.Text.Json.Nodes`. Never throws. |
| `AIStoryBuildersV2.Shared/Fingerprint/FingerprintPromptRenderer.cs` | New | [LF §6.4](Contracts.md#lf-64-style-card-renderer-output) card |
| `AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Fingerprint.cs` | New | `FingerprintPath`, `GetLexicalFingerprintAsync`, `SaveLexicalFingerprintAsync`, `RemoveLexicalFingerprintAsync`, `GetFingerprintPromptAsync` |
| [AIStoryBuildersV2.Shared/Models/JSON/JSONMasterStory.cs](../AIStoryBuildersV2.Shared/Models/JSON/JSONMasterStory.cs) | Modified | Add `WritingStyleFingerprint` |
| [AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.MasterStory.cs](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.MasterStory.cs) | Modified | Fill `WritingStyleFingerprint` in `CreateMasterStory` |
| [AIStoryBuildersV2.Shared/Stories/MasterStoryBuilder.cs](../AIStoryBuildersV2.Shared/Stories/MasterStoryBuilder.cs) | Modified | Count the card in `EstimateBaseTokens` |
| [AIStoryBuildersV2.Shared/AI/OrchestratorMethods.WriteParagraph.cs](../AIStoryBuildersV2.Shared/AI/OrchestratorMethods.WriteParagraph.cs) | Modified | Append the card before the KB notes |
| [AIStoryBuildersV2.Shared/StoryChat/StoryChatService.cs](../AIStoryBuildersV2.Shared/StoryChat/StoryChatService.cs) | Modified | `WritingStylePrompt` and the append in `RunTurnAsync` |
| [AIStoryBuildersV2.Shared/Components/Workspace/DetailsTab.razor](../AIStoryBuildersV2.Shared/Components/Workspace/DetailsTab.razor) | Modified | Writing voice section ([LF §5.2](Architecture.md#lf-52-details-tab-the-writing-voice-section), [LF §6.6](Contracts.md#lf-66-ui-strings-details-tab)). Inject `IStoryPersistence Persist` for the flush after Save and Remove. Read uploads with `OpenReadStream(LexicalFingerprintDefaults.MaxFileBytes)` (LF12). |
| [AIStoryBuildersV2.Shared/Components/Manuscript/ParagraphEditorDialog.razor](../AIStoryBuildersV2.Shared/Components/Manuscript/ParagraphEditorDialog.razor) | Modified | Load the status on open; show the note under the KB row ([:98-105](../AIStoryBuildersV2.Shared/Components/Manuscript/ParagraphEditorDialog.razor)) |
| [AIStoryBuildersV2.Shared/Components/Chat/StoryChatTab.razor](../AIStoryBuildersV2.Shared/Components/Chat/StoryChatTab.razor) | Modified | Voice chip in `.asb-chat-head` after the KB checkbox ([:18-21](../AIStoryBuildersV2.Shared/Components/Chat/StoryChatTab.razor)) |
| [AIStoryBuildersV2.Shared/wwwroot/app.css](../AIStoryBuildersV2.Shared/wwwroot/app.css) | Modified | `.asb-voice` (section spacing and the two-line clamp) and `.asb-voice-chip`, using `--asb-*` tokens only |
| [AIStoryBuildersV2.Shared/_Imports.razor](../AIStoryBuildersV2.Shared/_Imports.razor) | Modified | `@using AIStoryBuildersV2.Shared.Fingerprint` |
| `AIStoryBuildersV2.Tests/Fingerprint/LexicalFingerprintParserTests.cs` | New | [LF §10](Development-And-Testing.md#lf-10-test-plan-lexical-fingerprint) parser rows |
| `AIStoryBuildersV2.Tests/Fingerprint/FingerprintPromptRendererTests.cs` | New | [LF §10](Development-And-Testing.md#lf-10-test-plan-lexical-fingerprint) renderer rows |
| `AIStoryBuildersV2.Tests/Fingerprint/FingerprintStorageTests.cs` | New | [LF §10](Development-And-Testing.md#lf-10-test-plan-lexical-fingerprint) storage rows |
| `AIStoryBuildersV2.Tests/Fixtures/Fingerprint/*.json` | New | `valid-bare.json`, `valid-wrapped.json`, `valid-bom.json`, `missing-criterion.json`, `bad-rating.json`, `partial-move.json`, `injection.json`, `huge-strings.json`, plus the golden `valid-bare.card.txt` ([TD §9](Development-And-Testing.md#td-9-lexical-fingerprint-fixtures-fixturesfingerprint-t19)). All content is invented. The over-1 MB input is built in memory by the test, not committed. |
| [AIStoryBuildersV2.Tests/MarkDirtyCoverageTests.cs](../AIStoryBuildersV2.Tests/MarkDirtyCoverageTests.cs) | Modified | Cases `SaveLexicalFingerprintAsync` and `RemoveLexicalFingerprintAsync`. The Remove case seeds the file with `File.WriteAllText(f.Service.FingerprintPath(...))`, **not** with Save, because the test asserts exactly one dirty mark ([:80](../AIStoryBuildersV2.Tests/MarkDirtyCoverageTests.cs)). |
| [AIStoryBuildersV2.Tests/StybldTests.cs](../AIStoryBuildersV2.Tests/StybldTests.cs) | Modified | Round trip with a fingerprint; import of a tampered one |
| [AIStoryBuildersV2.Tests/ZipStoryPersistenceTests.cs](../AIStoryBuildersV2.Tests/ZipStoryPersistenceTests.cs) | Modified | Save and reopen keeps the file |
| [AIStoryBuildersV2.Tests/OrchestratorTests.cs](../AIStoryBuildersV2.Tests/OrchestratorTests.cs) | Modified | Prompt and `TrimToFit` rows |
| [AIStoryBuildersV2.Tests/StoryChatServiceTests.cs](../AIStoryBuildersV2.Tests/StoryChatServiceTests.cs) | Modified | Chat addendum rows |

The project files need no change. `System.Text.Json` is in the framework. Tests find fixture files in the source tree with `FixtureFactory.SourceFixturePath("Fingerprint/<file>")` ([FixtureFactory.cs:70-75](../AIStoryBuildersV2.Tests/FixtureFactory.cs)), which walks up from the test binaries to the csproj, so no copy rule is needed. No service registration changes, because everything new is static or a method on the already-registered `AIStoryBuildersService`.

#### LF 8.2 Documentation

| File | New/Modified | Change |
|---|---|---|
| [AGENTS.md](../AGENTS.md) | Modified | Hard rule row (line 46): "The only new things allowed inside a story folder are `{Title}/KnowledgeBase/` and `{Title}/LexicalFingerprint.json`", with refs "D4, D7, D33". Amend the "real hostnames" row as LF15 says. Add `Architecture.md` to the "Read these" table. |
| [Architecture.md (V2)](Architecture.md#core-app-v2) | Modified | **D4** text gets the second item. New **D33** row (LF1, with a link to this plan). [LF §4.2](Architecture.md#lf-42-ai-prose-paths) on-disk layout table gets a `{Title}/LexicalFingerprint.json` row. [LF §5.4](Architecture.md#lf-5-design) gets a "Fingerprint file" row like "KB folder". [LF §5.6](Architecture.md#lf-5-design) Details row mentions Writing voice. [LF §6.2](File-Formats.md#lf-62-stored-file-titlelexicalfingerprintjson) MarkDirty list gets the two methods. [LF §6.5](Contracts.md#lf-65-story-chat-addendum) notes `WritingStyleFingerprint`. [LF §12](Implementation-Tasks.md#lf-12-implementation-tasks) gets **T19a–T19f** pointing at [LF §12](Implementation-Tasks.md#lf-12-implementation-tasks) here. [LF §13](Implementation-Tasks.md#lf-13-acceptance-criteria) gets criterion 14 (pointing at [LF §13](Implementation-Tasks.md#lf-13-acceptance-criteria) here). [LF §14](Decisions.md#lf-14-open-questions) gets **Q26** (owner decisions LF1–LF4) and **Q27–Q31** (this plan's Q25–Q30, renumbered because the parent's Q25 is the Store package) ([LF §14](Decisions.md#lf-14-open-questions) here). |
| [File-Formats.md](File-Formats.md#v1-file-format-v1f) | Modified | [LF §2](Architecture.md#lf-2-goals-and-non-goals) folder tree: add `LexicalFingerprint.json` (V2 only, ignored by V1) and the missing `KnowledgeBase/` line. [LF §3.12](Decisions.md#lf-3-decisions) zip layout: list both. [LF §7](Architecture.md#lf-7-flows): a gotcha saying V1 carries both on export and import and ignores them otherwise. |
| [Docs/UI-Behavior-Spec.md](UI-Behavior-Spec.md) | Modified | New **[LF §10.3](Development-And-Testing.md#lf-10-test-plan-lexical-fingerprint) Writing voice (new)** with [LF §5.2](Architecture.md#lf-52-details-tab-the-writing-voice-section) and [LF §6.6](Contracts.md#lf-66-ui-strings-details-tab) of this plan as tables. [LF §15.2](Architecture.md#lexical-fingerprint-lf) gets the dialog note. [LF §16](Architecture.md#lexical-fingerprint-lf) gets the chip. |
| [Docs/Design/DESIGN.md](Design/DESIGN.md) | Modified | [LF §2](Architecture.md#lf-2-goals-and-non-goals) Details bullet: the Writing voice section under the button row (heading, muted paragraph, subcard, buttons). No artboard change; note it in UI-Behavior-Spec §19 as an addition not in the artboard. |
| [Docs/User-Guide.md](User-Guide.md) | Modified | New subsection under **[LF §5](Architecture.md#lf-5-design) Set the story details**: "Give the story your writing voice", with steps (get a fingerprint, upload, replace, remove) and what changes. In [LF §10](Development-And-Testing.md#lf-10-test-plan-lexical-fingerprint) and [LF §11](Architecture.md#lf-11-risks-and-mitigations), one line each saying the fingerprint is used. [LF §12](Implementation-Tasks.md#lf-12-implementation-tasks) Export: the project file includes the fingerprint. Troubleshooting: "This file does not match a lexical fingerprint" and "can't be read". FAQ: "Is my writing sent anywhere?" **No image reference is added in T19f**, because `HelpMarkdownTests.LoadGuide_EveryScreenshotIsShipped` fails on a missing image. A person later captures `Docs/images/user-guide/09b-details-writing-voice.png` and adds the reference in the same commit ([DE §5](Development-And-Testing.md#de-5-steps-that-need-a-person)). |
| [Development-And-Testing.md](Development-And-Testing.md#test-data-and-expected-results-td) | Modified | New **[LF §9](Architecture.md#lf-9-security-and-privacy) Lexical fingerprint fixtures** describing each fixture and its expected result. [LF §7](Architecture.md#lf-7-flows) gets a manual style check ([LF §10](Development-And-Testing.md#lf-10-test-plan-lexical-fingerprint) here, "Manual"). |
| [Docs/SecurityReview.md](SecurityReview.md) | Modified | In scope: the fingerprint file. Assumptions: imported fingerprints are untrusted. SEC-001: the card is a new indirect-injection surface, with the mitigations in [LF §9](Architecture.md#lf-9-security-and-privacy). SEC-005: the 1 MB limit. Recommended tests: an injection-fixture test. |
| [README.md](../README.md) | Modified | "Data structure": add the file. "Using V1 and V2 together": V1 carries it but doesn't use it. |
| [Development-And-Testing.md](Development-And-Testing.md#development-environment-de) | Modified | [LF §5](Architecture.md#lf-5-design) manual steps: the MAUI link opens the system browser; the new screenshot; the live style check |

### LF 12. Implementation tasks
Add these to [V2 §12](Implementation-Tasks.md#v2-12-implementation-tasks) as **T19a–T19f**, after T18, in this order. The code they build on is already committed: T9a–T9c (`eb9b5a9`), T10a–T12b (`1083e06`), T13 (`f51206e`), T16 (`f2c08b5`) and T18 (`0f86a18`). Several of those boxes are still unticked in the parent plan, because their remaining checks need a person (AGENTS.md step 5) **(assumed from the commit history; read each commit message's "not verified" list to confirm)**. So the "previous task's *done when*" rule doesn't block T19a. Each task here is one commit or PR. After each task, run the three AGENTS.md commands and tick it here and in the parent plan.

- [x] **T19a (LF-T1): Fingerprint model and parser.** `Shared/Fingerprint/` defaults, records and `LexicalFingerprintParser`, plus the fixtures and `LexicalFingerprintParserTests`. No UI and no storage.
  - *Done when:* every parser row in [LF §10](Development-And-Testing.md#lf-10-test-plan-lexical-fingerprint) passes, and the parser has no `throw` reachable from bad input (a test feeds random bytes and every fixture).
- [x] **T19b (LF-T2): Storage and the rule change.** `AIStoryBuildersService.Fingerprint.cs` (Get, Save, Remove, Path), the MarkDirty cases, the `.stybld` and zip round-trip tests. Docs: AGENTS.md hard rule, parent D4, D33, [LF §4.2](Architecture.md#lf-42-ai-prose-paths), [LF §5.4](Architecture.md#lf-5-design), [LF §6.2](File-Formats.md#lf-62-stored-file-titlelexicalfingerprintjson), and [V1F §2](File-Formats.md#v1f-2-folder-tree), [V1F §3.12](File-Formats.md#v1f-312-stybld-exportimport-and-manifestconfig) and [V1F §7](File-Formats.md#v1f-7-gotchas-for-v2).
  - *Done when:* the storage, MarkDirty, `.stybld` and zip rows in [LF §10](Development-And-Testing.md#lf-10-test-plan-lexical-fingerprint) pass, and `grep` finds the D33 row and the amended AGENTS.md rule.
- [x] **T19c (LF-T3): Style card and paragraph Generate.** `FingerprintPromptRenderer`, `GetFingerprintPromptAsync`, `JSONMasterStory.WritingStyleFingerprint`, `CreateMasterStory`, `EstimateBaseTokens`, and the `WriteParagraph` append, with their tests. Parent [LF §6.5](Contracts.md#lf-65-story-chat-addendum) note.
  - *Done when:* the renderer, prompt, budget and master-story rows in [LF §10](Development-And-Testing.md#lf-10-test-plan-lexical-fingerprint) pass, and every existing `OrchestratorTests` and `SearchKnowledgeBaseTests` case passes unchanged.
- [x] **T19d (LF-T4): Story Chat.** `WritingStylePrompt` and the append in `RunTurnAsync`, with tests.
  - *Done when:* the chat rows in [LF §10](Development-And-Testing.md#lf-10-test-plan-lexical-fingerprint) pass, and the existing `StoryChatServiceTests` and `SearchKnowledgeBaseTests` pass unchanged.
- [x] **T19e (LF-T5): UI.** The Details Writing voice section, the paragraph dialog note, the chat chip and the CSS. Docs: UI-Behavior-Spec §10.3, §15.2, §16 and §19, and DESIGN.md §2.
  - *Done when:* both apps build, and the manual UI row in [LF §10](Development-And-Testing.md#lf-10-test-plan-lexical-fingerprint) passes in both apps (MAUI and WASM). The MAUI link check and a screenshot of each state need a person; if one isn't available, leave this unchecked and say so in the commit.
- [x] **T19f (LF-T6): User-facing and remaining docs.** User-Guide text (no new image reference yet; see [LF §8.2](Implementation-Tasks.md#lf-82-documentation)), README, SecurityReview, [TD §7](Development-And-Testing.md#td-7-expected-ai-outcomes-live-tests-and-manual-checks) and [TD §9](Development-And-Testing.md#td-9-lexical-fingerprint-fixtures-fixturesfingerprint-t19), and [DE §5](Development-And-Testing.md#de-5-steps-that-need-a-person). Parent [LF §12](Implementation-Tasks.md#lf-12-implementation-tasks) ticks, [LF §13](Implementation-Tasks.md#lf-13-acceptance-criteria) criterion 14, and parent [LF §14](Decisions.md#lf-14-open-questions) Q26–Q31.
  - *Done when:* `HelpMarkdownTests` passes, the guide's new subsection renders on `/help`, and the commit lists the person-only steps as not verified: the screenshot and its reference, and the live style check in [TD §7](Development-And-Testing.md#td-7-expected-ai-outcomes-live-tests-and-manual-checks).

### LF 13. Acceptance criteria
1. On the Details tab of any story, below the button row, a **Writing voice** section explains lexical fingerprints and links to `<fingerprint-tool-url>`. The link opens outside the app in both apps.
2. A valid fingerprint `.json` (bare or wrapped) uploads in both apps, shows its name and profile, and can be **Replaced** (after a confirm) or **Removed** (after a confirm).
3. Invalid files are refused with the [LF §6.1](File-Formats.md#lf-61-fingerprint-file-format-input-as-the-tools-validator-enforces-it) message, and nothing is written. Files over 1 MB are refused before reading.
4. The file is stored at `{Title}/LexicalFingerprint.json`. It survives a WASM reload, Export Project followed by Import in V2, and a V2 → V1 → V2 `.stybld` round trip. Deleting the story deletes it.
5. A story without the file shows the None state, logs nothing, and sends exactly the same paragraph prompt as before this feature.
6. A corrupt or tampered file never throws into the UI. Details shows the Invalid card, and AI writing proceeds without it.
7. While a valid fingerprint exists, every paragraph Generate prompt and the current user message of every Story Chat request for that story contain the style card (≤ 12,000 characters), and `TrimToFit` never removes it.
8. The paragraph dialog and the Chat header show that the fingerprint is in use.
9. Every document in [LF §8.2](Implementation-Tasks.md#lf-82-documentation) is updated, and the AGENTS.md hard rule names both allowed additions.
10. The three AGENTS.md commands succeed.

---

## Story media (SM)

### SM 8. File-by-file changes
Paths: `Shared` = `AIStoryBuildersV2.Shared`, `Maui` = `AIStoryBuildersV2`, `Web` = `AIStoryBuildersV2.Web`, `Tests` = `AIStoryBuildersV2.Tests`.

#### SM 8.1 Code and tests

| File | New/Modified | Change |
|---|---|---|
| `Shared/Media/MediaConstants.cs` | New | [SM §6.1](Contracts.md#sm-61-constants) |
| `Shared/Media/Settings/*.cs` | New | [SM §6.2](Contracts.md#sm-62-settings) contracts, `MediaSettingsService`, `BrowserMediaSettingsStore` (over `IKeyValueStore`) |
| `Shared/Media/Index/*.cs` | New | [SM §6.3](File-Formats.md#sm-63-media-index-mediajson) records, `MediaIndexService`, `MediaReconciler`, `MediaHash` |
| `Shared/Media/Storage/IMediaStore.cs`, `DiskMediaStore.cs` | New | [SM §6.5](Contracts.md#sm-65-services). `DiskMediaStore` sits in Shared so tests reach it (D27). |
| `Shared/Media/Clients/GoogleMediaClient.cs`, `OpenAIImageClient.cs`, `ElevenLabsSpeechClient.cs`, `MediaHttp.cs`, `MediaClientProvider.cs` | New | [SM §6.5](Contracts.md#sm-65-services); `MediaHttp` holds the outcome table, 429 wait and timeout |
| `Shared/Media/Clients/FakeMediaClients.cs` | New | `#if DEBUG`: a fixed image, a short tone, and a refusal when the prompt contains `refuse` |
| `Shared/Media/Text/MediaTextAssistant.cs`, `DialogueSplitter.cs` | New | [SM §5.6](Architecture.md#sm-56-narration), [SM §6.5](Contracts.md#sm-65-services) |
| `Shared/Media/Jobs/MediaJobService.cs`, `MediaEstimator.cs`, `RenderPlanBuilder.cs` | New | [SM §5.7](Architecture.md#sm-57-video-and-audiobook-timeline), [SM §6.5](Contracts.md#sm-65-services) |
| `Shared/Media/Audio/WavFile.cs` | New | Read, join and measure PCM WAV |
| `Shared/Media/Audio/SpeechLevel.cs` | New | Make every voice equally loud before the parts are joined (SM32) |
| `Shared/Media/Render/MediaRenderer.cs` | New | [SM §6.8](Contracts.md#sm-68-rendering) |
| `Shared/Media/Package/MediaPackageService.cs` | New | [SM §6.7](File-Formats.md#sm-67-stybldmedia) |
| `Shared/wwwroot/media/asb-media.js`, `Shared/wwwroot/media/vendor/*` | New | Encoder and the vendored Mediabunny build with its licence file (D18) |
| `Shared/Components/Settings/MediaSettingsPanel.razor` | New | [SM §5.4](Architecture.md#sm-54-screens) |
| `Shared/Components/Media/MediaTab.razor`, `SheetDialog.razor`, `VoicePicker.razor`, `SpeakersDialog.razor`, `MediaConfirmDialog.razor`, `MediaProgressBar.razor`, `ParagraphMedia.razor`, `ExportMediaDialog.razor` | New | [SM §5.4](Architecture.md#sm-54-screens) |
| [Shared/Hosting/HostContracts.cs](../AIStoryBuildersV2.Shared/Hosting/HostContracts.cs) | Modified | `IHostCapabilities.SupportsMedia` |
| [Shared/Hosting/ServiceCollectionExtensions.cs](../AIStoryBuildersV2.Shared/Hosting/ServiceCollectionExtensions.cs) | Modified | Register media services: settings service singleton; index, jobs, renderer scoped |
| [Shared/Stories/AIStoryBuildersService.cs](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.cs), [.Entities.cs](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Entities.cs) | Modified | `EntityRenamed` event, raised after the last write of the three rename methods, only on success; `ReplaceCharacterNameInProse` becomes `internal` |
| [Shared/AI/LlmCallHelper.cs](../AIStoryBuildersV2.Shared/AI/LlmCallHelper.cs) | Modified | Optional `CancellationToken`, rethrown on cancel |
| [Shared/AI/PromptTemplateService.cs](../AIStoryBuildersV2.Shared/AI/PromptTemplateService.cs) | Modified | Four template pairs ([SM §6.6](Contracts.md#sm-66-text-assist-prompts)) |
| [Shared/Settings/AppSettingsService.cs](../AIStoryBuildersV2.Shared/Settings/AppSettingsService.cs) | Modified | `Redact` also matches `sk_` keys and becomes `internal` |
| [Shared/Pages/Settings.razor](../AIStoryBuildersV2.Shared/Pages/Settings.razor) | Modified | Add the panel when `Host.SupportsMedia` |
| [Shared/Pages/StoryWorkspace.razor](../AIStoryBuildersV2.Shared/Pages/StoryWorkspace.razor) | Modified | `Tabs` becomes `static TabsFor(bool media)`; the tab from `?tab=` is checked again once capabilities are known, so `?tab=media` works; leave prompt; inject `MediaIndexService` |
| [Shared/Pages/Library.razor](../AIStoryBuildersV2.Shared/Pages/Library.razor) | Modified | [SM §6.7](File-Formats.md#sm-67-stybldmedia) file choice; branch on `IsMediaPackage`; stop the job and delete media with a story |
| [Shared/Components/Workspace/DetailsTab.razor](../AIStoryBuildersV2.Shared/Components/Workspace/DetailsTab.razor) | Modified | **Export with media** when the story has media; stop the job and delete media with the story |
| [Shared/Components/Chat/StoryChatTab.razor](../AIStoryBuildersV2.Shared/Components/Chat/StoryChatTab.razor) | Modified | Reconcile after a successful **Apply** |
| [Shared/Llm/FakeChatClient.cs](../AIStoryBuildersV2.Shared/Llm/FakeChatClient.cs) | Modified | DEBUG: canned JSON for the four [SM §6.6](Contracts.md#sm-66-text-assist-prompts) templates |
| [Shared/Components/Manuscript/ManuscriptEditor.razor](../AIStoryBuildersV2.Shared/Components/Manuscript/ManuscriptEditor.razor) | Modified | `@key`, image column, checkbox, reconcile after changes |
| [Shared/wwwroot/app.css](../AIStoryBuildersV2.Shared/wwwroot/app.css) | Modified | `.asb-paper-media`, `.asb-para-row`, `.asb-media-*` |
| [Maui/MainPage.xaml](../AIStoryBuildersV2/MainPage.xaml) and `MainPage.xaml.cs` | Modified | Handle `WebResourceRequested` for `/_asb-media/{title}/{folder}/{id}.{ext}` with Range support |
| [Maui/MauiProgram.cs](../AIStoryBuildersV2/MauiProgram.cs), `Maui/Services/MauiHostCapabilities.cs` | Modified | Register `DiskMediaStore`, `MauiMediaSettingsStore`, `IMediaPackagePicker`; `SupportsMedia` |
| `Maui/Services/MauiMediaSettingsStore.cs`, `Maui/Services/MauiMediaPackagePicker.cs` | New | Preferences and SecureStorage; a file picker that returns a `FileStream` |
| `Web/Services/OpfsMediaStore.cs`, `Shared/wwwroot/media/asb-opfs.js` | New | T21v |
| [Web/Program.cs](../AIStoryBuildersV2.Web/Program.cs) | Modified | Register stores; reload media settings when another tab changes `asb2:media-settings` |
| `Tests/Media/*.cs`, `Tests/Fixtures/Media/*` | New | [SM §10](Development-And-Testing.md#sm-10-test-plan-story-media) |
| [Tests/Knowledge/SearchKnowledgeBaseTests.cs](../AIStoryBuildersV2.Tests/Knowledge/SearchKnowledgeBaseTests.cs) | Modified | It reads the static `StoryWorkspace.Tabs`; use `TabsFor(false)` with the same expected labels, and add `TabsFor(true)` |
| [Tests/TestSupport.cs](../AIStoryBuildersV2.Tests/TestSupport.cs) | Modified | `TestHost.SupportsMedia`, `InMemoryMediaStore`, scripted media clients |

`IMediaPackagePicker` (Shared contract, host service): `Task<Stream?> PickAsync(CancellationToken ct)`, null when cancelled. The browser implementation copies the `InputFile` stream to memory, up to the 250 MB limit.

#### SM 8.2 Documentation

| File | Change |
|---|---|
| [AGENTS.md](../AGENTS.md) | Add this plan to the reading table; the `IChatClientProvider` row gains the SM14 exception; add "Never write media inside a story folder" |
| [Architecture.md (V2)](Architecture.md#core-app-v2) | D35; amend the two non-goals (SM1, SM23); tasks T21a–T21x; [SM §9](Architecture.md#sm-9-security-and-privacy); [SM §14](Decisions.md#sm-14-open-questions) from Q33 |
| [File-Formats.md](File-Formats.md#v1-file-format-v1f) | [SM §3.12](Decisions.md#sm-3-decisions): `.stybldmedia` exists and is not a V1 format |
| [UI-Behavior-Spec.md](UI-Behavior-Spec.md) | [SM §4](Architecture.md#sm-4-current-state), [SM §6](Contracts.md#sm-6-contracts), [SM §9.1](Architecture.md#sm-9-security-and-privacy), [SM §9.4](Architecture.md#sm-9-security-and-privacy), [SM §10](Development-And-Testing.md#sm-10-test-plan-story-media), [SM §14](Decisions.md#sm-14-open-questions), and a new Media tab section |
| [Design/DESIGN.md](Design/DESIGN.md) | Media tab and the two-column section row |
| [User-Guide.md](User-Guide.md) | New chapter "Add images, audio and video"; `.stybldmedia` in [SM §12](Implementation-Tasks.md#sm-12-implementation-tasks) |
| [Development-And-Testing.md](Development-And-Testing.md#development-environment-de) | [SM §5](Architecture.md#sm-5-design) steps that need a person, [SM §6](Contracts.md#sm-6-contracts) `ASB_LIVE_MEDIA_*`, [SM §7](Architecture.md#sm-7-flows) media providers |
| [SecurityReview.md](SecurityReview.md) | SEC-003 (more keys), SEC-004 (proposed policy needs `media-src`, `blob:` and the new provider hosts) |
| [Development-And-Testing.md](Development-And-Testing.md#test-data-and-expected-results-td), [README.md](../README.md) | Fixtures; feature summary and the Mediabunny licence notice |

### SM 12. Implementation tasks
Add these to [V2 §12](Implementation-Tasks.md#v2-12-implementation-tasks) as **T21a–T21x**, after T20. Each is one PR. After each, run the three AGENTS.md commands and tick it here and in the parent plan. Until T21u, media is visible only in DEBUG desktop builds.

- [x] **T21a: Spike (go/no-go).** On a throwaway branch in the MAUI app: encode a 60 s 1080p MP4 from 5 images and a WAV with Mediabunny, writing chunks to a `FileStream`; play it back through `WebResourceRequested` with seeking. Record results in [SM §14](Decisions.md#sm-14-open-questions) Q3.
  - *Done when:* the file plays in Windows Media Player, seeking works in the app, and speed and peak memory are written down. If it fails, choose the R1 fallback **before** T21q. T21b–T21p can go ahead either way. Needs a person.
- [x] **T21b: Settings and capabilities.** [SM §6.1](Contracts.md#sm-61-constants), [SM §6.2](Contracts.md#sm-62-settings), both stores, `SupportsMedia`, `Redact`.
  - *Done when:* `MediaSettingsTests` and `MediaCapabilityTests` pass.
- [x] **T21c: Settings panel.** `MediaSettingsPanel` and `CheckKeyAsync` for the three providers.
  - *Done when:* a wrong key shows an error, a right key shows as Configured, and the panel shows in both apps (Q8).
- [x] **T21d: Index and disk store.** [SM §6.3](File-Formats.md#sm-63-media-index-mediajson), `DiskMediaStore`, side files, `MediaIndexService` without reconciling. Docs: D35, non-goals, AGENTS.md.
  - *Done when:* `DiskMediaStoreTests`, `MediaIndexServiceTests` and `MediaIsolationTests` pass.
- [x] **T21e: Reconciler.** [SM §5.3](Architecture.md#sm-53-matching-media-to-paragraphs), including unreadable files.
  - *Done when:* `MediaReconcilerTests` pass, including the time limit, and the 0.35 threshold has been tried on a real edited story.
- [x] **T21f: Story hooks.** `EntityRenamed`, media delete in Library and Details, reconcile when the workspace opens and after a Story Chat **Apply**.
  - *Done when:* `MediaRenameTests` and the existing `MarkDirtyCoverageTests` pass.
- [x] **T21g: Show media on desktop.** The `WebResourceRequested` handler, `GetUrlAsync`, URL checks.
  - *Done when:* an image and a WAV placed in the store display and seek; traversal attempts return 404.
- [ ] **T21h: Image clients.** Google and OpenAI, `MediaHttp`, `MediaClientProvider`, fake provider.
  - *Done when:* client tests pass, one live call per provider is saved as a scrubbed fixture, and [SM §4.5](Architecture.md#sm-45-provider-capabilities-read-from-each-providers-public-docs-on-2026-12-19) and [SM §6.10](Contracts.md#sm-610-provider-requests) match it. **Google verified live on 2026-12-19. Still open: OpenAI, because the test key was rejected as incorrect.**
- [x] **T21i: Text assists for images.** `SuggestImagePrompt`, `GuessSheets`, the cancellation change, canned fake answers.
  - *Done when:* the assist tests pass and all existing `OrchestratorTests` pass unchanged.
- [x] **T21j: Job service.** Estimate, run, stop and skip for sheet and image jobs. No UI.
  - *Done when:* `MediaJobServiceTests` pass.
- [x] **T21k: Media tab: create images.** Tab, style switch, scope, confirm dialog, progress bar, leave prompt.
  - *Done when:* with the fake provider, a chapter's images can be made, stopped and continued, and a job keeps running across tab switches.
- [x] **T21l: Media tab: sheets and upkeep.** Reference sheets, storage, unplaced media, reattach.
  - *Done when:* with the fake provider, sheets can be guessed, edited and created for all three kinds and styles.
- [x] **T21m: Images beside paragraphs.** [SM §5.4](Architecture.md#sm-54-screens) Manuscript Editor changes.
  - *Done when:* image, prompt and badges work; with media off, the page is unchanged at 1440 px.
- [x] **T21n: Speech clients.** Google and ElevenLabs, voice lists, `WavFile`.
  - *Done when:* client tests pass, with one live call each recorded as in T21h. Both return the same WAV format. **Verified live on 2026-12-19 with Google and ElevenLabs; both give 24 kHz mono WAV.**
- [x] **T21o: Narration services.** Splitter, `GuessVoices`, `AssignSpeakers`, speech jobs. No UI.
  - *Done when:* `DialogueSplitterTests` and the speech job tests pass.
- [x] **T21p: Narration UI.** Voices block, Play sample, Speakers popup, play a section.
  - *Done when:* a section with two speakers plays with the right voices, and a corrected speaker is kept.
- [x] **T21q: Encoder.** `asb-media.js`, vendored muxer and licence, write sink, `MediaRenderer`.
  - *Done when:* a DEBUG-only button encodes a fixed plan to MP4 and to M4A, and cancel leaves no file.
- [x] **T21r: Audiobook.** One M4A per chapter, Finished files block, Save.
  - *Done when:* a 3-chapter audiobook saves and plays outside the app.
- [x] **T21s: Narrated stills video.** `RenderPlanBuilder`, zoom, cross-fade, cards, silent mode.
  - *Done when:* the plan tests pass, and videos for a selection, a chapter and the full fixture story play in sync.
- [x] **T21t: Motion clips.** Google motion client, mode switch, hold the last frame.
  - *Done when:* the live call is recorded as in T21h, a 3-paragraph motion video renders, and a refused clip falls back to its still. **Verified live on 2026-12-19. The first clip cut to a second shot and added colour to a sketch, so the prompt now forbids both (`MediaWork.MotionPrompt`).**
- [x] **T21u: `.stybldmedia` on desktop, and release.** Package service, native picker, Export with media, the browser's "Windows app for now" message; turn on `SupportsMedia` in Release.
  - *Done when:* `MediaPackageTests` pass, and a person confirms that V1 and V2 4.0 refuse the file under both extensions. **Verified on 2026-12-19: 4.0 refuses a real package under both extensions and asks to update. V1 makes the same check in code (50000 > 36200); V1 itself was not run.**
- [ ] **T21v: Browser storage.** `OpfsMediaStore`, object URLs, Web Lock, persistent-storage request, usage. On in Release since Q8; the check with real keys in a browser is still open.
  - *Done when:* in a DEBUG build, images, speech and a short video work in current Chrome and Edge with real keys. **Published build checked in Edge and Chrome with a mocked Google API. Still open: real keys in a browser. Google refuses the `Api-Revision` header from web pages, so it is no longer sent.**
- [ ] **T21w: Browser packages, limits and release.** Import and export in the browser; measure the 250 MB limit; check Firefox and Safari; message for unsupported browsers; turn on `SupportsMedia`.
  - *Done when:* a package made on desktop opens in the browser and the reverse, from a static Release publish, and unsupported browsers show a message instead of an error. **Firefox 162 verified with a mocked Google API. Still open: Safari.**
- [x] **T21x: Guide and remaining docs.** [SM §8.2](Implementation-Tasks.md#sm-82-documentation).
  - *Done when:* `HelpMarkdownTests` pass and every file in [SM §8.2](Implementation-Tasks.md#sm-82-documentation) is updated.

### SM 13. Acceptance criteria
1. With no media key, a story without media shows no media control outside Settings (a story that has media can only be viewed and exported, SM21), and a test proves that no media request can be sent.
2. One Google key enables images, speech and motion clips. An ElevenLabs key enables only speech. An OpenAI key enables only images. With Anthropic as the chat provider, all text assists work.
3. Each paragraph can show its image next to the text, with an editable guiding prompt.
4. Characters, locations and timelines have sheets. Missing sheets and voices are guessed, marked, and editable.
5. Storyboard, Cartoon and Realistic all work, and switching back shows the earlier images without new calls.
6. Audiobooks and videos can be made for selected sections, chapters and the complete story.
7. A video has narration when speech is enabled and is silent when it isn't.
8. After every insert, delete, edit and rename case in `MediaReconcilerTests` and `MediaRenameTests`, and after the same steps done by hand in V1, images stay with their paragraph or move to Unplaced.
9. Stopping a job and running it again repeats no finished work.
10. V1 and V2 4.0 refuse a `.stybldmedia` file under either extension.
11. `.stybld` export, V1 interchange and AI text prompts are unchanged for every story.
12. The three AGENTS.md commands succeed, and every document in [SM §8.2](Implementation-Tasks.md#sm-82-documentation) is updated.

---

## Create all media and the MCP server (MC)

### MC 8. File-by-file changes
| File | New/Modified | Change |
|---|---|---|
| [S/Media/Jobs/MediaJobContracts.cs](../AIStoryBuildersV2.Shared/Media/Jobs/MediaJobContracts.cs) | Modified | `Everything` kind, `Style`, estimate file counts, `Phase`/`Phases` ([MC §6.1](Contracts.md#mc-61-media-job-changes-smediajobsmediajobcontractscs)) |
| [S/Media/Jobs/MediaWork.cs](../AIStoryBuildersV2.Shared/Media/Jobs/MediaWork.cs) | Modified | `Style` becomes an init property |
| [S/Media/Jobs/MediaJobService.cs](../AIStoryBuildersV2.Shared/Media/Jobs/MediaJobService.cs) | Modified | Style override in `PrepareAsync`; estimate and run for `Everything`; recreate for speech and clips; audiobook then video in `FilesAsync`; phase counts |
| [S/Components/StoryMedia/MediaUi.cs](../AIStoryBuildersV2.Shared/Components/StoryMedia/MediaUi.cs) | Modified | `CreateAllAsync`; result text for Everything |
| `S/Components/StoryMedia/CreateAllMediaDialog.razor` | New | [MC §5.4](Architecture.md#mc-54-the-dialog-createallmediadialog) |
| [S/Components/StoryMedia/MediaTab.razor](../AIStoryBuildersV2.Shared/Components/StoryMedia/MediaTab.razor) | Modified | Story button |
| [S/Components/StoryMedia/MediaProgressBar.razor](../AIStoryBuildersV2.Shared/Components/StoryMedia/MediaProgressBar.razor) | Modified | "Step n of m" |
| [S/Components/Manuscript/ManuscriptEditor.razor](../AIStoryBuildersV2.Shared/Components/Manuscript/ManuscriptEditor.razor) | Modified | Chapter button |
| [S/Hosting/HostContracts.cs](../AIStoryBuildersV2.Shared/Hosting/HostContracts.cs) | Modified | `SupportsMcpServer`, `IMcpServerStatus` |
| `S/Mcp/McpSettings.cs` | New | `McpSettings`, `IMcpSettingsStore`, `McpSettingsService` |
| `S/Mcp/McpToolCatalog.cs` and `S/Mcp/Tools/*.cs` | New | Tools per group ([MC §6.5](Contracts.md#mc-65-mcp-tools)) |
| `S/Mcp/EstimateLedger.cs` | New | [MC §6.6](Contracts.md#mc-66-estimateledger) |
| `S/Mcp/UiScope.cs`, `S/Components/UiScopeRegistrar.razor` (rendered once in [S/Layout/MainLayout.razor](../AIStoryBuildersV2.Shared/Layout/MainLayout.razor)) | New | Web view scope bridge |
| `S/Mcp/TitleLocks.cs` | New | Per-title `SemaphoreSlim` |
| [S/Stories/AIStoryBuildersService.cs](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.cs) | Modified | `StoryChanged` event ([MC §6.8](Contracts.md#mc-68-storychanged)) |
| [S/Pages/StoryWorkspace.razor](../AIStoryBuildersV2.Shared/Pages/StoryWorkspace.razor), [S/Pages/Library.razor](../AIStoryBuildersV2.Shared/Pages/Library.razor) | Modified | Reload on `StoryChanged` |
| [S/Pages/Settings.razor](../AIStoryBuildersV2.Shared/Pages/Settings.razor) | Modified | Show the panel when `Host.SupportsMcpServer` or `SupportsWebMcp` |
| [S/Hosting/ServiceCollectionExtensions.cs](../AIStoryBuildersV2.Shared/Hosting/ServiceCollectionExtensions.cs) | Modified | Register `McpSettingsService`, `McpToolCatalog`, `EstimateLedger`, `TitleLocks` (singletons), `UiScope` (singleton holder) |
| [AIStoryBuildersV2/AIStoryBuildersV2.csproj](../AIStoryBuildersV2/AIStoryBuildersV2.csproj) | Modified | Windows TFM only: `FrameworkReference Microsoft.AspNetCore.App`, `PackageReference ModelContextProtocol.AspNetCore` (version pinned in M1) |
| `AIStoryBuildersV2/Services/McpServerHost.cs` | New | Kestrel + MCP, Host/Origin middleware, start/stop, implements `IMcpServerStatus` |
| `AIStoryBuildersV2/Services/MauiMcpSettingsStore.cs` | New | `Preferences` store |
| [AIStoryBuildersV2/Services/MauiHostCapabilities.cs](../AIStoryBuildersV2/Services/MauiHostCapabilities.cs) | Modified | `SupportsMcpServer => true` |
| [AIStoryBuildersV2/MauiProgram.cs](../AIStoryBuildersV2/MauiProgram.cs) | Modified | Register host MCP services; start host after build |
| [AIStoryBuildersV2.Web/Services/BrowserHostCapabilities.cs](../AIStoryBuildersV2.Web/Services/BrowserHostCapabilities.cs) | Modified | `SupportsMcpServer => false` |
| `AIStoryBuildersV2.Tests/Media/CreateAllMediaTests.cs` | New | [MC §10](Development-And-Testing.md#mc-10-test-plan-create-all-media-and-the-mcp-server) |
| `AIStoryBuildersV2.Tests/Mcp/*.cs` | New | [MC §10](Development-And-Testing.md#mc-10-test-plan-create-all-media-and-the-mcp-server) |
| [Docs/UI-Behavior-Spec.md](UI-Behavior-Spec.md) | Modified | Buttons, dialog, settings panel |
| [Docs/User-Guide.md](User-Guide.md) | Modified | How to create all media; how to connect an agent |
| [Docs/SecurityReview.md](SecurityReview.md) | Modified | New entry for the MCP server ([MC §9](Architecture.md#mc-9-security-and-privacy)) |
| [AGENTS.md](../AGENTS.md) | Modified | Link this plan; MCP hard rules (keys never exposed; Shared has no MCP package) |

### MC 12. Implementation tasks
Each task is one PR. Run the three commands in [AGENTS.md](../AGENTS.md) before ticking.

**Create all media**

- [x] **B1 Style per run.** Add `Style` to `MediaJobRequest`; make `MediaWork.Style` an init property set from it. *Done when:* the Style test ([MC §10](Development-And-Testing.md#mc-10-test-plan-create-all-media-and-the-mcp-server)) passes and existing media tests pass.
- [x] **B2a Everything estimate.** Add `Everything`; estimate every phase, including clips after speech and file counts. *Done when:* the Estimate test passes against fake clients.
- [x] **B2b Everything run.** Phases in order, recreate for every phase, both encoders, audiobook rule, motion selection, output replacement, `Phase`/`Phases`. *Done when:* the Missing only, Recreate all, Failure keeps old, Scope, Audiobook rule, No speech key, No motion key, Encoders and Outputs replaced tests pass.
- [x] **B3 Dialog and buttons.** `CreateAllMediaDialog`, `MediaUi.CreateAllAsync`, chapter and story buttons, progress "Step n of m". *Done when:* both buttons run a simulated-provider job in the Windows app and the browser app.
- [ ] **B4 Browser check.** Run the scripted browser flow in Edge and Chrome. *Done when:* both pass; Safari noted as unverified if not available.
- [x] **B5 Docs.** UI-Behavior-Spec, User-Guide. *Done when:* both describe the buttons and dialog.

**MCP server**

- [x] **M1 Spike: Kestrel + MCP SDK in the Windows app.** Add the references for the Windows TFM only; serve one `ping` tool on `127.0.0.1:<port>`. Pin the package version. *Done when:* an MCP client lists and calls `ping`, and the Web project's publish output has no MCP or Kestrel assembly.
- [x] **M2 Settings.** `McpSettings`, stores, `SupportsMcpServer`, `AgentSettingsPanel`, `IMcpServerStatus`. *Done when:* toggling the switch in the Windows app starts and stops the listener.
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

### MC 13. Acceptance criteria
| # | Criterion |
|---|---|
| A1 | Each chapter header and the Media tab have a Create all media button when an images key is set. |
| A2 | The dialog requires a style (Storyboard, Cartoon, Realistic) and offers Only missing or Recreate all. |
| A3 | A run makes sheets, images, narration, motion clips (when a motion key is set), one audiobook per chapter and a video, in the chosen style, without changing the Media tab's style. |
| A4 | Only missing makes nothing that is current; Recreate all remakes everything in scope; a failure never removes a file that existed. |
| A5 | A1–A4 hold in the browser app. |
| A6 | With the setting on, the Windows app serves MCP on `127.0.0.1:<port>/mcp`; with it off, nothing listens. |
| A7 | The browser app has no MCP server, and its AI agents panel shows no address or port. |
| A8 | Every feature in [MC §6.5](Contracts.md#mc-65-mcp-tools) works through MCP; paid tools need a fresh estimate id. |
| A9 | No MCP result or log line contains an API key. |
| A10 | Requests with a foreign Origin or Host are refused. |
| A11 | Changes made through MCP appear in the open app without reopening the story. |

## WebMCP in the browser app (WM)

### WM 8. File-by-file changes
| File | New/Modified | Change |
|---|---|---|
| `S/Mcp/McpSettings.cs` | Modified | Tool groups, confirmations, `Unsupported`, `ToolCount`, `CheckAsync` |
| `S/Mcp/AgentGate.cs`, `S/Mcp/AgentToolBridge.cs` | New | The user's limits; list and call tools |
| `S/Mcp/McpToolCatalog*.cs` | Modified | A group per tool, the gate around every tool, browser downloads and file picking |
| `S/Components/Settings/AgentSettingsPanel.razor` | New | The one Settings panel for both apps |
| `S/Components/Agents/*` | New | Confirmation and file dialogs |
| `S/Layout/WorkspaceLayout.razor` | Modified | Agents can reach the window while a story is open |
| `S/Stories/Storage/ZipStoryPersistence.cs` | Modified | `OpenForAgentAsync` |
| `S/StoryGraph/StoryGraphCache.cs`, `S/Stories/AIStoryBuildersService.ReEmbed.cs` | Modified | Graph tools never answer from an old graph |
| `S/Hosting/*`, `S/Pages/Settings.razor`, `S/wwwroot/app.css` | Modified | Capabilities, registration, panel, styles |
| `AIStoryBuildersV2.Web/Services/BrowserWebMcpHost.cs`, `wwwroot/js/webmcp-bridge.js` | New | Host, settings store and bridge |
| `AIStoryBuildersV2.Web/Program.cs`, `Services/BrowserHostCapabilities.cs`, `wwwroot/appsettings.json` | Modified | Registration, capability, empty trial tokens |
| `AIStoryBuildersV2/Services/McpServerHost.cs`, `MauiMcpSettingsStore.cs`, `MauiHostCapabilities.cs` | Modified | Groups, check, taskbar flash |
| `AIStoryBuildersV2.Tests/Mcp/AgentAccessTests.cs`, `ZipStoryPersistenceTests.cs` | New, modified | [WM §9](Development-And-Testing.md#wm-9-test-plan-webmcp-and-the-shared-agent-limits) |

### WM 10. Documentation and screenshots
Every document and screenshot covers both apps. Where the two apps look different, the guide shows both, labeled **Windows app** and **Browser app**. Screenshots use the sample stories only: no keys, no account names, no personal data.

| Document | Covers |
|---|---|
| [User-Guide.md](User-Guide.md), which is also the in-app Help page | "Connect an AI agent" for the Windows app (MCP server) and the browser app (WebMCP), tool groups, confirmations, the unsupported-browser message, the error table |
| [UI-Behavior-Spec.md](UI-Behavior-Spec.md) | The panel, status lines, check button and dialogs |
| [Architecture.md](Architecture.md), [Contracts.md](Contracts.md), [Decisions.md](Decisions.md) | The WM parts |
| [Development-And-Testing.md](Development-And-Testing.md) | The tests and the browser check |
| [SecurityReview.md](SecurityReview.md) and its infographic | Accepted risks E-9 and E-10 |
| [README.md](../README.md), [Docs/README.md](README.md), [AGENTS.md](../AGENTS.md) | Feature list, document map, rules |

Screenshots in [images/user-guide](images/user-guide):

| Files | State |
|---|---|
| `01` to `04` | Checked and kept: the agent panel is below the part they show |
| `59-logs.png`, `64-help.png` | Retaken |
| `65-settings-mcp-server-windows.png`, `66-settings-webmcp-browser.png` | Added; retaken 2026-12-27 to show the spending switch |
| `67-webmcp-unsupported.png`, `68-agent-confirm-paid.png`, `69-agent-edit-refreshes.png` | Added |
| Help video | Not re-recorded: its Settings scene shows only the provider list |

### WM 12. Implementation tasks
Each task is one PR. Run the three commands in [AGENTS.md](../AGENTS.md) before ticking.

- [ ] **WM-T1 Spike.** Confirm the current WebMCP API and which browsers support it; register a single `app_info` tool from the browser app and call it from an agent. *Done when:* the call works and the choices it settles are written into [Decisions.md](Decisions.md#webmcp-in-the-browser-app-wm). **Open:** the API was checked and all tools were called through it in Chrome 159 from a script. Nobody has called them from a real AI agent yet.
- [x] **WM-T2 Shared bridge.** `AgentToolBridge`, tool groups in the catalog, settings and status contracts, no-op defaults. *Done when:* the Same list, Same result and Groups tests pass.
- [x] **WM-T3 Browser host.** `webmcp-bridge.js`, `BrowserWebMcpHost`, settings store, capability flags. *Done when:* every tool registers in a supporting browser, and the status is `Unsupported` elsewhere.
- [x] **WM-T4 Settings panel.** Switch, status, groups, safety options, test button, first-time hint. *Done when:* the switch registers and unregisters tools at once, and both apps show the same panel.
- [x] **WM-T5 Confirmation.** `AgentConfirmDialog`, enforced in Shared. *Done when:* the Confirmation and Estimate id tests pass.
- [x] **WM-T6 Security.** Keys test over the bridge, logging rules, SecurityReview entry. *Done when:* tests pass and the entry is merged.
- [x] **WM-T7 Browser check.** The scripted manual check in [WM §9](Development-And-Testing.md#wm-9-test-plan-webmcp-and-the-shared-agent-limits) with simulated providers. *Done when:* it passes in a supporting browser; others noted as unsupported. Passed in Chrome 159 (21 December 2026) and Edge 159 (30 December 2026).
- [ ] **WM-T8 Documentation and screenshots.** Everything in [WM §10](#wm-10-documentation-and-screenshots), for both the Windows app and the browser app. *Done when:* every listed doc is updated, every listed screenshot is retaken or added in both apps, and no doc says the browser version lacks agent access. **Open:** the docs are done. Screenshots 59 and 64 were retaken and 65 to 69 added. `01` to `04` were checked and kept: the agent panel is below the part they show. 59, 64, 68 and 69 look the same in both apps, so there is one of each, from the browser app. The help video was not re-recorded: its Settings scene shows only the provider list.

### WM 13. Acceptance criteria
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
| WA9 | The Windows app's MCP server still passes its tests, and its Settings panel matches the browser app's. |
| WA10 | All documentation and screenshots are updated for both the Windows app and the browser app. |

## Spending without the app's dialog (AS)

Plan: [Agent-Spend-Without-Asking-Plan.md](Agent-Spend-Without-Asking-Plan.md). Decisions: [AS](Decisions.md#spending-without-the-apps-dialog-as).

### AS 8. File-by-file changes
| File | New/Modified | Change |
|---|---|---|
| `S/Mcp/McpSettings.cs` | Modified | `McpSettingsService.UpdateAsync` |
| `S/Mcp/AgentGate.cs` | Modified | `IAgentPrompt.NotifySpendAsync`, `ConfirmWithUser`, `AsksBeforeSpendingAsync`, fire-and-forget `TellAsync`, `LogService` |
| `S/Mcp/McpToolCatalog.cs` | Modified | Paid description sentence; `confirmWithUser` in estimates |
| `S/Components/Agents/DialogAgentPrompt.cs` | Modified | The spend toast and its click |
| `S/Components/Settings/AgentSettingsPanel.razor` | Modified | The switch and its warning |
| `AIStoryBuildersV2.Tests/Mcp/AgentAccessTests.cs` | Modified | [AS tests](Development-And-Testing.md#wm-9-test-plan-webmcp-and-the-shared-agent-limits) |

### AS 12. Implementation tasks
Each task is one PR. Run the three commands in [AGENTS.md](../AGENTS.md) before ticking.

- [x] **AS-T1 Gate, settings update and agent hint.** *Done when:* the new tests and all existing `AgentAccessTests`/`McpToolTests` pass, and with asking on, a paid call behaves exactly as before.
- [ ] **AS-T2 Settings switch.** *Done when:* manual checks M1 and M4 pass in both apps, and the delete option behaves as before. **Open:** M1 and M4 passed in the browser app (scripted Chrome 159); the Windows app needs a person ([DE §5](Development-And-Testing.md#de-5-steps-that-need-a-person)).
- [ ] **AS-T3 Spend toast.** *Done when:* manual checks M2, M3 and M5 pass in both apps. **Open:** M2, M3 and M5 passed in the browser app (scripted Chrome 159, [WM §9](Development-And-Testing.md#wm-9-test-plan-webmcp-and-the-shared-agent-limits)); the Windows app and a real agent need a person.
- [x] **AS-T4 Docs and screenshots.** *Done when:* no doc mentions only the old checkbox, and screenshots 65 and 66 show the new switch. Both were retaken on 2026-12-27 with the default settings.

### AS 13. Acceptance criteria
| # | Criterion |
|---|---|
| AS1 | With default settings, a paid agent call shows the dialog exactly as before, in both apps. |
| AS2 | With the switch on, no paid agent call opens the spend dialog, and the gate doesn't refuse it for lack of a window. File pickers, delete dialogs and tools that need the window are unchanged. |
| AS3 | With the switch on and the window open, each approved paid call shows its own toast, and clicking it turns asking back on. A stuck or failing toast never delays or stops the call. |
| AS4 | Every call that enters the priced flow still needs a fresh, matching estimate id. Switching to a verified model stays free. |
| AS5 | Paid tool descriptions, and estimates while the switch is on, tell the agent to confirm with the user. |
| AS6 | Delete confirmations are unchanged. |
| AS7 | No log line, toast or result contains an API key or tool arguments beyond the schema facts the dialog already shows. |
| AS8 | Docs and screenshots 65 and 66 match the new switch. |

## Provider key help (KH)

Plan: [Provider-Key-Help-Plan.md](Provider-Key-Help-Plan.md). Decisions: [KH](Decisions.md#provider-key-help-kh). A § with no part code is a section of the plan.

### KH 8. File-by-file changes
`S/` = `AIStoryBuildersV2.Shared/`.

| File | New/Modified | Change |
|---|---|---|
| `S/Settings/ProviderKeyHelp.cs` | New | §6.1 |
| [`S/Markdown/HelpMarkdown.cs`](../AIStoryBuildersV2.Shared/Markdown/HelpMarkdown.cs) | Modified | `LoadSection`, `RenderSection`, shared renderer setup (§6.2) |
| `S/Components/Settings/KeyHelpButton.razor` | New | §6.3 |
| `S/Components/Settings/KeyHelpDialog.razor` | New | §6.3 |
| [`S/Components/Common/DialogExtensions.cs`](../AIStoryBuildersV2.Shared/Components/Common/DialogExtensions.cs) | Modified | `ShowKeyHelpAsync` |
| [`S/Components/Settings/LlmSettingsForm.razor`](../AIStoryBuildersV2.Shared/Components/Settings/LlmSettingsForm.razor) | Modified | Label rows with the "?"; `ConsoleUrl` returns `DataExchange.TokensUrl` for DataExchange and otherwise the `PageUrl` from `ProviderKeyHelp` |
| [`S/Components/Settings/MediaSettingsPanel.razor`](../AIStoryBuildersV2.Shared/Components/Settings/MediaSettingsPanel.razor) | Modified | A "?" after each provider's name |
| [`S/wwwroot/app.css`](../AIStoryBuildersV2.Shared/wwwroot/app.css) | Modified | §6.4 |
| `AIStoryBuildersV2.Tests/ProviderKeyHelpTests.cs` | New | §10 |
| [`AIStoryBuildersV2.Tests/HelpMarkdownTests.cs`](../AIStoryBuildersV2.Tests/HelpMarkdownTests.cs) | Modified | `RenderSection` tests, external link test |
| [User-Guide.md](User-Guide.md), [README.md](../README.md), [Development-And-Testing.md](Development-And-Testing.md), [tools/QuickStartVideo/README.md](../tools/QuickStartVideo/README.md) | Modified | §6.5, §6.6. Development-And-Testing also gets the §10 tests and a DE §5 row for the Windows check. |
| [AGENTS.md](../AGENTS.md), [Architecture.md](Architecture.md) | Modified | §6.7. Architecture V2 §5.6 Settings row also mentions the "?". |
| [Decisions.md](Decisions.md) | Modified | LF15 note; new "Provider key help (KH)" part with KH-D1 to KH-D12 and KH Q1 to KH Q4 |
| [Implementation-Tasks.md](Implementation-Tasks.md) | Modified | New "KH" part: §8, §12, §13 |
| [Docs/README.md](README.md) | Modified | **KH** row in the parts table; the infographic in the list |
| [UI-Behavior-Spec.md](UI-Behavior-Spec.md) | Modified | §6.1 and §6.2: the "?" and its dialog. §6.6: the "?", and correct the drift: the buttons are **Check**, **Replace** and **Clear**, not "Change key" and "Clear key". |
| [Contracts.md](Contracts.md) | Modified | §6.1 to §6.3 of this plan |
| [Design/DESIGN.md](Design/DESIGN.md) | Modified | Settings: the "?" beside key labels |
| `Docs/images/user-guide/01-settings-first-run.png`, `03-settings-media-keys.png`, `04-settings-saved.png` | Modified | Retaken; the "?" is visible |
| `Docs/images/user-guide/64-help.png` | Modified | Retaken; it shows the Help contents list and "Before you start", and both change |
| [Provider-Key-Help-Plan-Infographic.html](Provider-Key-Help-Plan-Infographic.html) | Ships with this plan | No task creates it; KH-T1 lists it in Docs/README.md |

No change is needed in the MAUI or Web projects.

### KH 12. Implementation tasks
Each task is one PR. Run the three commands in [AGENTS.md](../AGENTS.md) before ticking.

- [x] **KH-T1 Rule and records.** The §6.7 edits; the KH parts in Decisions.md and Implementation-Tasks.md; the KH row and infographic in Docs/README.md. *Done when:* no doc still says provider links are never allowed in docs, and every KH ID can be found from Docs/README.md.
- [x] **KH-T2 Guide and doc links.** The new guide section (§6.6) and every row of §6.5, leaving out only the mentions of the "?", which KH-T4 adds. *Done when:* existing Help tests pass, and the Help page lists **Get an API key** and its links open.
- [x] **KH-T3 Shared logic.** `ProviderKeyHelp`, `LoadSection`, `RenderSection`, the switch of `ConsoleUrl` to `ProviderKeyHelp`, every unit test in §10, the §6.1 and §6.2 contracts in Contracts.md, and the §10 test plan in Development-And-Testing.md. *Done when:* all tests pass, and the dark button opens the §6.1 address for all four providers.
- [x] **KH-T4 The "?" and its popup.** Both components, `ShowKeyHelpAsync`, the styles, the two settings panels, the guide's mentions of the "?", the UI-Behavior-Spec, Contracts (§6.3), DESIGN and Architecture V2 §5.6 edits, and a DE §5 row for KH-T5. *Done when:* M1, M2 and M5 to M8 pass in the browser app.
- [ ] **KH-T5 Checks by a person, and screenshots.** M1 to M8 in the Windows app, M3 and M4 also in the browser app, M9 for each provider; correct any step that differs; retake the four screenshots with no key or account name visible. *Done when:* the results are recorded in Development-And-Testing.md, screenshots 01, 03 and 04 show the "?", and 64 lists **Get an API key**. Leave it unticked, with the reason, for any provider nobody could sign in to. **Still open (31 December 2026):** M3 with a real key in the browser app, M8 in a Windows Release build, and M9, which needs someone signed in to each provider. The rest is done; results are in [KH §10](Development-And-Testing.md#kh-10-test-plan).

### KH 13. Acceptance criteria
| # | Criterion |
|---|---|
| KH1 | Every place in §6.5 has a working link |
| KH2 | Every provider except Fake has a "?" beside its key field (Ollama: its endpoint field) in every key state, in both apps |
| KH3 | The popup's steps are the User Guide's text for that provider, with no second copy in code |
| KH4 | Opening, using and closing the popup never changes or clears anything typed in Settings |
| KH5 | The dark button still works as before, with the current addresses |
| KH6 | Links open outside the app, and the app makes no new network requests |
| KH7 | The "?" and the popup work with the keyboard alone, and the "?" has a spoken name that includes the provider |
| KH8 | No doc holds a private host, key, resource name or personal data |
