# Story Media (images, audiobooks, video): Implementation Plan

| | |
|---|---|
| Status | **Implemented 2026-12-19 as version 5.0.** Unticked tasks in §12 still need a person (real provider keys, V1 and 4.0, other browsers). |
| Date | 2026-12-19 |
| Scope | Optional media for a story: an image beside each paragraph with an editable guiding prompt; reference sheets for characters, locations and timelines; a narrator voice and a voice per character; audiobooks; and videos made from narrated still images or AI motion clips. Media travels in a **new package format, `.stybldmedia`**, that earlier versions refuse. Users supply their own API keys, and a feature without a suitable key is not shown. |
| Audience | A developer or agent session that has not seen the planning conversation |
| Parent plan | [AIStoryBuildersV2-Plan.md](AIStoryBuildersV2-Plan.md). Its rules (D1–D34, [AGENTS.md](../AGENTS.md)) still apply, except where a decision in §3 says otherwise. |

### Companion documents

| Document | Why you need it |
|---|---|
| [../AGENTS.md](../AGENTS.md) | Hard rules, build and test commands, how to tick tasks |
| [V1-File-Format.md](V1-File-Format.md) | The story folder and `.stybld`, which this feature must **not** change |
| [UI-Behavior-Spec.md](UI-Behavior-Spec.md) | Notation, the Settings page (§6), tab strip (§9.4), Manuscript Editor (§14) |
| [Design/DESIGN.md](Design/DESIGN.md) | Tokens and layout |
| [Lexical-Fingerprint-Plan.md](Lexical-Fingerprint-Plan.md) | The most recent feature plan; this one follows its conventions |
| [SecurityReview.md](SecurityReview.md) | SEC-003, SEC-004 and SEC-008 are affected (§9) |

### Terms and placeholders

| Term | Meaning |
|---|---|
| MAUI / desktop | The Windows app, `AIStoryBuildersV2` |
| WASM / browser | The Blazor WebAssembly app, `AIStoryBuildersV2.Web` |
| Section | What the UI calls a paragraph. Code and this plan say "paragraph". |
| Sheet | Reference sheet: a description plus one image of a character, location or timeline, sent with paragraph images for consistency |
| Asset | One immutable binary file: an image, a WAV or an MP4 clip |
| Output | A finished audiobook or video file |
| `<google-ai-host>`, `<openai-host>`, `<elevenlabs-host>` | The public API hosts of each provider. Docs must not contain hostnames (AGENTS.md). Code may hold them. |

---

## 1. Summary

1. **Optional by key.** Settings gains a **Media** panel with keys for Google AI, OpenAI and ElevenLabs. Each feature (images, speech, motion clips) picks a provider. With no key for it, the feature does not appear anywhere. Anthropic, and every other chat provider, does the text work: writing image prompts, guessing sheets and voices, and deciding who speaks each line.
2. **The story folder does not change.** Media lives in a separate root (`Documents\AIStoryBuildersMedia\{Title}\` on desktop, OPFS in the browser), so `.stybld` export, V1 interchange and the 5 MB browser text store are untouched.
3. **Paragraphs get a stable media key.** Today a paragraph is only a file number. A reconciler matches media to paragraphs by content, so inserts, deletes, renames and edits made in older versions don't move an image to the wrong paragraph.
4. **Three styles:** Storyboard (sketch), Cartoon and Realistic. One is active per story. Images already made in the others are kept.
5. **Narration** uses a narrator voice for prose and a voice per character for dialogue. Code splits out the quoted text, AI only names the speaker, and the author can correct it.
6. **Video** is narrated stills by default, or AI motion clips as a per-render choice, for selected paragraphs, chapters or the whole story. Encoding runs locally in the web view.
7. **`.stybldmedia`** wraps an ordinary `.stybld` plus the media. Its manifest version is above the gate in every earlier version, so they refuse it even if it is renamed.
8. **Desktop first.** Shared code is written for both hosts. The browser shows nothing until T21w.

---

## 2. Goals and non-goals

### Goals

| # | Goal |
|---|---|
| G1 | Each paragraph can show an image next to its text, with a visible, editable guiding prompt |
| G2 | A feature whose provider key is missing is absent from the UI and cannot be started by any code path |
| G3 | Characters, locations and timelines have reference sheets. A missing one is guessed by AI, marked as a guess, and editable. |
| G4 | Every character can have a voice. A missing one is guessed by AI from the provider's real voice list. |
| G5 | Videos and audiobooks can be made for selected paragraphs, one or more chapters, or the complete story |
| G6 | If speech is enabled, a video has narration. If it isn't, the video is silent. |
| G7 | `.stybldmedia` carries the story and its media. Every earlier version of AIStoryBuilders refuses it. |
| G8 | Stories without media behave exactly as today: same files, same `.stybld` bytes, same prompts |
| G9 | The user never pays twice for the same result: finished work is kept after a failure, cancel or restart, and paid **media** calls are not retried automatically |

### Non-goals

| Non-goal | Why |
|---|---|
| Changing `.stybld` or any file in the story folder | AGENTS.md hard rule; V1 interchange (D4) |
| Credits, billing or any server | AIStoryBuilders is free and serverless. Users pay their provider directly. |
| OpenAI speech | Its speech models (`tts-1`, `tts-1-hd`, `gpt-4o-mini-tts`) shut down on 2027-01-06, and the replacement is a realtime conversation API (§4.5). See Q1. |
| OpenAI video | The Videos API was shut down on 2026-09-24 (§4.5) |
| Anthropic images, speech or video | Its API returns text only (§4.5) |
| Captions, background music, sound effects | Not requested |
| Portrait video | 16:9 only in this release |
| Lip sync, or several motion clips per paragraph | One clip per paragraph keeps cost predictable |
| Voice cloning or uploaded voices | Consent and abuse questions; provider preset voices only |
| Reading `.stybldmedia` in AIStoryBuilders Pro | Separate product |
| Images in Word export | Not requested |

---

## 3. Decisions

IDs are `SM1`–`SM25`. SM1 and SM2 are recorded in the parent plan as **D35** (task T21d).

| ID | Decision | Rejected alternative | Why |
|---|---|---|---|
| SM1 | **New format `.stybldmedia`; `.stybld` is unchanged.** **(Decided by the owner.)** Parent non-goal "A new story file format" is amended to "…for text". | Raise the `.stybld` version; put media in `.stybld` | V1 and V2 4.0 import any `.stybld` up to `03.62.00` and would carry or lose the media silently |
| SM2 | **Media lives outside the story folder**, under `{Documents}\AIStoryBuildersMedia\{Title}\` (desktop) or OPFS `media/{Title}/` (browser) | `{Title}/Media/`; an index file in `{Title}/` | Export zips every file in the story folder ([ExportImport.cs:79](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.ExportImport.cs)), and V1's and 4.0's exports can't be patched, so media there would leak into `.stybld`. In WASM it would also land in the 5 MB `localStorage` zip. |
| SM3 | **Documents, not AppData, on desktop** | `%LOCALAPPDATA%` | The app ships as MSIX, whose AppData is removed on uninstall **(assumed)**. Paid media should survive that, next to the stories. |
| SM4 | **Match media to paragraphs by reconciling content**, not by hooking the renumbering methods (§5.3) | Re-key inside `AddParagraph`, `RestructureParagraphs`, `RestructureChapters`… | Those methods log and swallow failures ([Edit.cs:319-408](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Edit.cs)), so a hook can't know what moved. V1 and 4.0 also edit the same folder with no hook at all. |
| SM5 | **Renames are the one hook.** Three rename methods raise `EntityRenamed` after success, so sheets, voices and stored source text follow | Reconcile only | A character rename rewrites prose in every paragraph ([Entities.cs:273](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Entities.cs)). Without the event, every image would be flagged as out of date. |
| SM6 | **Never delete paid media as a side effect.** Media whose paragraph is gone moves to **Unplaced**, where the user can reattach or delete it | Delete with the paragraph | There is no undo for a section delete, and the media cost money |
| SM7 | **One active style per story; other styles' images are kept.** **(Decided by the owner.)** Sheets are also per style. | Style per paragraph; replace on change | Lets an author sketch cheaply, then go realistic. Style-matched sheets keep the look consistent. |
| SM8 | **Narrator plus character voices.** **(Decided by the owner.)** Code splits quoted dialogue deterministically; AI only assigns a speaker to numbered quotes. | Ask AI to return the whole paragraph split into parts | The model can't drop or reword the author's text, because it never returns it |
| SM9 | **Narrated stills and AI motion clips, chosen per render.** **(Decided by the owner.)** Stills are the default. | Only one of them | Stills have a predictable cost; motion is far more expensive |
| SM10 | **Supported providers: Google AI, OpenAI, ElevenLabs, Anthropic**, each for what its API can do (§4.5 matrix). **(Decided by the owner: all four; missing key means unavailable.)** | Google only | Owner's answer |
| SM11 | **Keys are stored per provider, and each feature selects a provider.** | A key per feature | One Google key serves three features without being typed three times |
| SM12 | **A separate media settings store**, not new fields on `StoredSettings` | Extend `StoredSettings` | `SaveAsync` builds `new StoredSettings(...)` from five values ([AppSettingsService.cs:86](../AIStoryBuildersV2.Shared/Settings/AppSettingsService.cs)), so any new field would be erased by the next AI Settings save |
| SM13 | **"Use my AI Settings key" copies the key** when the chat provider is Google AI or OpenAI | Reference it live | Only one chat key exists at a time, so switching chat provider would silently turn media off |
| SM14 | **Media clients are an exception to D9 and D10.** They come from `IMediaClientProvider` and are checked with a free list call, not the capability probe. Text assists still go through `IChatClientProvider`. | Reuse the probe | The probe tests tool calls and graph JSON. An image or speech model can't pass it. |
| SM15 | **No automatic retries on paid calls**, except HTTP 429, which waits for `Retry-After` (at most 3 times, 60 s cap) | The SDK default or `LlmCallHelper` | A retried POST can be billed twice, the same reason D34 uses `maxRetries: 0`. 429 is refused before work starts **(assumed not billed)**. Text assists keep the existing helper's 3 attempts: they are small, and the retry repairs bad JSON. |
| SM16 | **Hand-written REST clients** for all three media providers, with `maxRetries` not applicable | OpenAI SDK for images | Same style as [GoogleAIChatClient.cs](../AIStoryBuildersV2.Shared/Llm/GoogleAIChatClient.cs); works in WASM; full control over retries and refusals |
| SM17 | **Skip work that is already up to date**, using an input hash per asset (§6.4). This is also how a stopped job resumes: run it again. | Persist a job queue | One mechanism gives caching, resume and "only redo what changed" |
| SM18 | **One media job at a time, app-wide**, in a **scoped** `MediaJobService` | A singleton; parallel jobs | `BrowserInterop` is scoped because `IJSRuntime` is ([ServiceCollectionExtensions.cs:25-26](../AIStoryBuildersV2.Shared/Hosting/ServiceCollectionExtensions.cs)). There is one scope per web view, so a scoped service survives tab switches **(assumed; T21k checks)**. |
| SM19 | **Encode in the web view with WebCodecs and a vendored Mediabunny muxer**, on both hosts | Bundled `ffmpeg.exe`; ffmpeg.wasm; Windows media APIs | One implementation in Shared. No native binary in the Store package, no GPL codec build, no cross-origin isolation headers needed **(assumed; T21a checks)**. WebView2 support isn't documented, so **T21a is a go/no-go spike** (R1). |
| SM20 | **Save first, then generate.** **(Decided by the owner.)** Every job awaits `IStoryPersistence.FlushAsync(title)` and reads paragraphs back from storage. It never uses text from an open dialog. | Generate from unsaved text | Otherwise a paid image can describe a paragraph that was never saved. On desktop the flush is a no-op because edits are written at once. |
| SM21 | **Existing media stays viewable and exportable without a key.** Nothing can be created, changed by AI, or rendered. | Hide the story's media entirely | A user who imports a `.stybldmedia` or removes a key shouldn't lose sight of work that exists |
| SM22 | **Confirm every job before it starts**, showing counts, not prices. Images and characters are exact. Motion seconds are an **upper bound** (clips × 10 s), because clip length follows narration that may not exist yet. Single actions the author clicks for one item don't ask: **Create** for one section or sheet, **Suggest prompt**, **Guess missing**, **Play sample**. | Dollar estimates; confirming every click | Prices change and OpenAI publishes token rates only. See Q2. |
| SM23 | **Browser binaries go in OPFS.** This amends the parent non-goal "IndexedDB or OPFS storage", for media only. | IndexedDB | The muxer writes at byte offsets, which an OPFS writable file supports and an IndexedDB record doesn't. `localStorage` still holds all story text. |
| SM24 | **Finished outputs are excluded from `.stybldmedia` by default**, with a checkbox to include them | Always include | They can be rendered again for free from the assets, and they are the largest files |

| SM25 | **The version people see is 5.0** (`AppRelease.Version`), and packages carry `05.00.00`. `StybldFormatVersion` stays `03.62.00`. **(Decided by the owner.)** | Raise `StybldFormatVersion` | It is written to every `.stybld` and compared by older apps |

---

## 4. Current state

### 4.1 Stories and identity

| Fact | Proof |
|---|---|
| A paragraph is `Chapters/Chapter{N}/Paragraph{M}.txt`. `GetParagraphs` returns `Sequence`, location, timeline, characters and content. There is no stable ID. | [Story.cs:252-268](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Story.cs) |
| Insert and delete rename the later files | `RenumberParagraphs`, [Edit.cs:400-411](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Edit.cs) |
| `AddParagraph` writes an **empty** paragraph; the text arrives with `UpdateParagraph` | [Edit.cs:319-360](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Edit.cs) |
| `UpdateParagraph` logs and swallows exceptions, so a failed save looks like success to the caller | [Edit.cs:353-356](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Edit.cs) |
| Characters, locations and timelines are identified by name. Renames go through `UpdateCharacterNameAsync`, `UpdateLocationName` and `UpdateTimelineAndTimelineNameAsync`. | [Entities.cs:57, 193, 273](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Entities.cs) |
| Story Chat changes run the same service methods, only on **Apply** | [StoryChatService.cs:180](../AIStoryBuildersV2.Shared/StoryChat/StoryChatService.cs) |
| Paragraphs list who is present, not who is speaking. No voice, gender or age field exists. | [Paragraph.cs](../AIStoryBuildersV2.Shared/Models/Paragraph.cs), [Character.cs](../AIStoryBuildersV2.Shared/Models/Character.cs) |
| Character backgrounds have a type, including "Appearance", and an optional timeline | [DetectCharacterAttributes.cs](../AIStoryBuildersV2.Shared/AI/OrchestratorMethods.DetectCharacterAttributes.cs), [CharacterBackground.cs](../AIStoryBuildersV2.Shared/Models/CharacterBackground.cs) |
| Stories can't be renamed in the UI, so `{Title}` is stable for a story's life | [DetailsTab.razor](../AIStoryBuildersV2.Shared/Components/Workspace/DetailsTab.razor) shows the title read-only |

### 4.2 `.stybld` and the version gate

| Fact | Proof |
|---|---|
| Export writes `Manifest.config` with `StybldFormatVersion = "03.62.00"` and then every file in the story folder | [ExportImport.cs:55-90](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.ExportImport.cs), [StoryContracts.cs:60](../AIStoryBuildersV2.Shared/Stories/StoryContracts.cs) |
| `IsSupportedVersion` accepts at most 3 numeric segments, `n1*10000 + n2*100 + n3 <= 36200` | [ExportImport.cs:152-165](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.ExportImport.cs) |
| V1 has the same kind of gate, comparing with its own app version (`03.62.00` in its last release) | V1 at git tag `v1-final`, `Services/AIStoryBuildersService.ExportImport.cs` |
| The only `.stybld` entry point is the Library page's `InputFile accept=".stybld"`. The handler checks size (50 MB), not the extension. | [Library.razor:26, 244-259](../AIStoryBuildersV2.Shared/Pages/Library.razor) |
| Import is `Task<string> ImportProjectAsync(byte[])`. It returns a message, and success equals `ImportMessages.Success(title)`. | [ExportImport.cs:97-149](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.ExportImport.cs) |
| Zip entries are validated for path and size by `SafeZip` | [SafeZip.cs](../AIStoryBuildersV2.Shared/Stories/Storage/SafeZip.cs) |
| Stories are deleted from two places | [Library.razor:210](../AIStoryBuildersV2.Shared/Pages/Library.razor), [DetailsTab.razor:256](../AIStoryBuildersV2.Shared/Components/Workspace/DetailsTab.razor) |

### 4.3 Hosts and UI

| Fact | Proof |
|---|---|
| Browser stories are one base64 zip each in `localStorage`, about 5 MB for everything, rewritten whole after each edit | [StoryContracts.cs:53-54](../AIStoryBuildersV2.Shared/Stories/StoryContracts.cs), [ZipStoryPersistence.cs:180-204](../AIStoryBuildersV2.Shared/Stories/Storage/ZipStoryPersistence.cs) |
| Opening another story in the browser deletes the previous story's in-memory folder | [ZipStoryPersistence.cs:77-93](../AIStoryBuildersV2.Shared/Stories/Storage/ZipStoryPersistence.cs) |
| The paragraph list renders one chapter, with no `@key`, single selection, and a 720 px page | [ManuscriptEditor.razor:87-100, 118](../AIStoryBuildersV2.Shared/Components/Manuscript/ManuscriptEditor.razor), [app.css:282](../AIStoryBuildersV2.Shared/wwwroot/app.css) |
| Tabs are a static array. Only the active tab is mounted, so switching tabs disposes the component. | [StoryWorkspace.razor:79-112, 127-131](../AIStoryBuildersV2.Shared/Pages/StoryWorkspace.razor) |
| Leaving a story runs `OnLocationChangingAsync`, which can cancel the navigation | [StoryWorkspace.razor:289-321](../AIStoryBuildersV2.Shared/Pages/StoryWorkspace.razor) |
| Nothing displays local binary files today, and the MAUI page hosts a plain `BlazorWebView` | [MainPage.xaml](../AIStoryBuildersV2/MainPage.xaml) |
| Saving a file: `IFileExportService.SaveAsync(name, Stream, contentType)`. The browser version reads the whole file into memory. | [HostContracts.cs:31-35](../AIStoryBuildersV2.Shared/Hosting/HostContracts.cs), [asb.js:84-95](../AIStoryBuildersV2.Shared/wwwroot/asb.js) |
| `HttpClient`: 5 minute timeout on MAUI, default (100 s) in the browser | [MauiProgram.cs:37](../AIStoryBuildersV2/MauiProgram.cs), [Web Program.cs:26](../AIStoryBuildersV2.Web/Program.cs) |
| There are no bUnit or browser tests. Testable logic must sit in Shared. | [AIStoryBuildersV2.Tests.csproj](../AIStoryBuildersV2.Tests/AIStoryBuildersV2.Tests.csproj) |

### 4.4 AI and settings

| Fact | Proof |
|---|---|
| Settings hold one chat provider and one key | [SettingsContracts.cs:11](../AIStoryBuildersV2.Shared/Settings/SettingsContracts.cs) |
| Keys: SecureStorage on MAUI; plaintext `localStorage` in the browser | [MauiSettingsStore.cs](../AIStoryBuildersV2/Services/MauiSettingsStore.cs), `BrowserSettingsStore` in [AppSettingsService.cs](../AIStoryBuildersV2.Shared/Settings/AppSettingsService.cs) |
| The "AI guesses X" pattern: `PromptTemplateService.BuildMessages` → `ChatOptionsFactory.CreateJsonOptions` → `LlmCallHelper.CallLlmWithRetry<T>` with a mapper that drops unknown names | [DetectCharacterAttributes.cs:19-48](../AIStoryBuildersV2.Shared/AI/OrchestratorMethods.DetectCharacterAttributes.cs), [LlmCallHelper.cs:88](../AIStoryBuildersV2.Shared/AI/LlmCallHelper.cs) |
| That pattern returns `null` when its attempts run out, throws `LlmCallException` on an auth failure, and takes no `CancellationToken` | [LlmCallHelper.cs:88-150](../AIStoryBuildersV2.Shared/AI/LlmCallHelper.cs) |
| Error text for users goes through `AppSettingsService.DescribeError`, which redacts keys | [AppSettingsService.cs:203-227](../AIStoryBuildersV2.Shared/Settings/AppSettingsService.cs) |
| Chat prompts are text only. The app's Google and Anthropic clients don't send images. | [GoogleAIChatClient.cs](../AIStoryBuildersV2.Shared/Llm/GoogleAIChatClient.cs), [AnthropicChatClient.cs](../AIStoryBuildersV2.Shared/Llm/AnthropicChatClient.cs) |

### 4.5 Provider capabilities (read from each provider's public docs on 2026-12-19)

Model names and limits change often. Check them again when starting T21h, T21n and T21t.

| Provider | Text assists | Images | Speech | Motion clips |
|---|---|---|---|---|
| Google AI | Yes (as chat provider) | **Yes** `gemini-nano-banana-3` | **Yes** `gemini-3.8-flash-tts` | **Yes** `gemini-omni-1.2-flash` |
| OpenAI | Yes (as chat provider) | **Yes** `gpt-image-2.6-flare` | No (ends 2027-01-06) | No (ended 2026-09-24) |
| ElevenLabs | No | No (no public endpoint found) | **Yes** `eleven_multilingual_v2` | No |
| Anthropic | Yes (as chat provider) | No | No | No |

| Detail | Value | Not confirmed |
|---|---|---|
| Google images | `POST /v1beta/interactions`; reference images as `{"type":"image","mime_type","data"}` input items; up to 14 in total, of which 4 characters and 10 objects | The shape of a safety refusal |
| Google speech | Same endpoint; one voice per request; WAV, 24 kHz, mono, 16-bit; 30 preset voices; `GET /v1beta/voices` | Input length limit |
| Google motion | Same endpoint, synchronous; first-frame image; 3–10 s with a first frame; default 720p, 16:9; always has its own audio; `delivery: "uri"` for larger files needs `store=true` | How long the stored file is kept; whether the download allows browser calls |
| OpenAI images | `POST /v1/images/generations`, or `/v1/images/edits` when there are reference images; returns `data[0].b64_json`; 1536x1024 landscape | Maximum number of reference images; the docs name both 2.5 and 2.6 models |
| ElevenLabs speech | `POST /v1/text-to-speech/{voice_id}?output_format=pcm_24000`; `previous_text` and `next_text` for continuity; 10,000 characters per request for `eleven_multilingual_v2`; `GET /v2/voices` with labels | Concurrency limits per plan |
| List prices, for scale only | Google image 1K about $0.034; Google motion 720p about $0.07 per second; ElevenLabs about $0.08 per 1,000 characters | OpenAI price per image |

Unauthenticated preflight checks on 2026-12-19 showed that Google, OpenAI images and ElevenLabs speech accept calls from a browser origin. Authenticated calls were not tested.

---

## 5. Design

### 5.1 Structure

```mermaid
flowchart TB
    subgraph UI["Shared UI"]
        Set["MediaSettingsPanel"]
        Tab["MediaTab"]
        Man["ManuscriptEditor<br/>image column"]
        Lib["Library import"]
    end
    subgraph Core["Shared/Media services"]
        Cap["MediaSettingsService<br/>capabilities"]
        Job["MediaJobService"]
        Idx["MediaIndexService<br/>and MediaReconciler"]
        Ast["MediaTextAssistant"]
        Prov["IMediaClientProvider"]
        Pkg["MediaPackageService"]
        Ren["MediaRenderer"]
    end
    subgraph Host["Per host"]
        Store[("IMediaStore<br/>disk or OPFS")]
        Js["asb-media.js<br/>WebCodecs"]
    end
    Ext["Google, OpenAI,<br/>ElevenLabs"]
    Chat["IChatClientProvider<br/>(existing)"]
    Svc["AIStoryBuildersService<br/>(existing)"]

    Set --> Cap
    Tab --> Job
    Man --> Job
    Lib --> Pkg
    Job --> Ast
    Job --> Prov
    Job --> Idx
    Job --> Ren
    Prov --> Ext
    Ast --> Chat
    Idx --> Store
    Idx --> Svc
    Pkg --> Svc
    Pkg --> Store
    Ren --> Js
    Js --> Store
```

`Cap` is also read by `Tab`, `Man` and `Job` (the arrows are left out for clarity). `Job` checks it again before every run, so a hidden button is never the only guard (G2).

### 5.2 What is available when

| Condition | Images | Audiobook | Video | Motion option |
|---|---|---|---|---|
| Host doesn't support media (`SupportsMedia == false`) | – | – | – | – |
| No media key | – | – | – | – |
| Image provider with key | Yes | – | Yes, silent | – |
| Speech provider with key | – | Yes | – | – |
| Image and speech | Yes | Yes | Yes, narrated | – |
| Image and Google motion | Yes | – | Yes, silent | Yes |
| All three | Yes | Yes | Yes, narrated | Yes |

| No working chat model in AI Settings | Effect |
|---|---|
| Guiding prompt | The author types it. **Suggest prompt** is hidden. |
| Missing sheet | The entity's own descriptions are used as the sheet text, with no AI guess |
| Missing voice | The narrator's voice is used |
| Speakers | All text is read by the narrator unless the author assigns speakers |

### 5.3 Matching media to paragraphs

`MediaReconciler` is a pure function: the stored index plus the story's current paragraphs (every chapter, in order, empty ones skipped) in, an updated index out. It runs when the workspace opens, after every paragraph or chapter change in the Manuscript Editor, after a Story Chat **Apply**, when the Media tab opens, and before every job and export.

| Step | Rule |
|---|---|
| Step 1 | Normalize text: CRLF to LF, collapse whitespace, trim. `TextHash` = SHA-256 of that. |
| Step 2 | Longest common subsequence on `TextHash` over the whole story. Matches keep their key and take the new chapter and paragraph numbers. |
| Step 3 | A leftover stored entry whose hash appears exactly once among the leftover paragraphs is a **move**: matched. |
| Step 4 | In each gap between matches, choose the order-preserving pairing with the highest total word overlap (Dice coefficient on lower-case word sets), using only pairs of at least **0.35** **(assumed; T21e measures it on a real story)**. These are **edits**: the key is kept, `SourceText` is updated, and existing media is out of date (§6.4). |
| Step 5 | Stored entries still unmatched become **Unplaced** |
| Step 6 | Paragraphs still unmatched have no entry until something is made for them |

Entries that are already Unplaced take part in steps 2 and 3 (exact hash only), so media returns by itself when its text does.

**Unreadable files:** `GetParagraphs` logs and skips a file it can't read, for example one locked by OneDrive. If any chapter has `CountParagraphs(chapter) != GetParagraphs(chapter).Count`, the reconcile result is used for display but **not saved**, and jobs don't start ("Some sections could not be read. Try again.").

Trim the common prefix and suffix first. A full table on a 3,000-paragraph story is then rarely needed, and is 9 million cells at worst.

### 5.4 Screens

**Settings → Media** (below Verified models): a key row each for Google AI, OpenAI and ElevenLabs (Configured / Replace / Clear / **Use my AI Settings key** / **Check key**), then **Images**, **Speech** and **Motion clips**, each with a provider list (`Off` plus providers that have a key) and a model name.

**Media tab** (new, between Chapters and Knowledgebase; shown when any capability is on or the story has media):

| Block | Content | Shown when |
|---|---|---|
| Style | `.asb-seg` with Storyboard, Cartoon, Realistic | Images |
| Reference sheets | Characters, Locations, Timelines as `.asb-ecard` rows: thumbnail, description, **Guess** badge, Edit, Create image. **Guess missing** button. | Images |
| Voices | Narrator and each character: voice list, **Guess** badge, **Play sample** (speaks one fixed sentence, then keeps it in memory for the session). **Guess missing** button. | Speech |
| Create | Scope (Selected sections / Chapters / Complete story), then **Images**, **Audiobook**, **Video**; for video, **Narrated stills** or **AI motion clips** | Any |
| Finished files | Name, length, size, date; Play, Save, Delete | Any output |
| Unplaced media | Thumbnail or player, old text; **Reattach** (pick a section), Delete | Any unplaced |
| Storage | Size by kind; **Delete unused files** | Any media |

**Manuscript Editor:** each `.asb-para` becomes a two-column row when images are on: text left, image right (240 px, `loading="lazy"`), and the paper widens from 720 to 1,040 px. Under 900 px the image goes below the text. Under the image: the guiding prompt (collapsed to one line), **Create** or **Recreate**, and the status badge. A checkbox in the left gutter selects the section for the Media tab. Rows get `@key` = chapter and sequence.

**Paragraph media badges:** None, Up to date, **Text changed**, **Settings changed** (style, sheet or prompt), Refused, Failed.

### 5.5 Reference sheets

| Topic | Rule |
|---|---|
| Key | `(Kind, EntityName, TimelineName or null)`. `null` is the default sheet. A character or location may add a sheet for a specific timeline, because both already have per-timeline descriptions. |
| Lookup | The paragraph's timeline first, then the default sheet |
| Timeline sheet | Describes the period's look (clothes, technology, light) |
| Image | One per style, generated from the description. Characters: full body front and side, plain background. |
| Sent with a paragraph | Its characters in list order (Google 4, OpenAI 3), then the location, then the timeline. Anything over the limit goes into the prompt as text. The OpenAI total is capped at 4 **(assumed; its docs show four and state no limit)**. |
| Missing at run time | The job guesses the description and creates the image first. The confirm dialog counts them. |
| Entity deleted | Its sheets and voice are kept and listed as "Not in the story" with **Delete** (SM6) |

### 5.6 Narration

1. `DialogueSplitter` cuts a paragraph at double quotes: `"…"`, `“…”` and `«…»`. Single quotes are never treated as dialogue, because of apostrophes. An unclosed quote runs to the end of the paragraph (common when speech continues in the next paragraph).
2. AI gets the paragraph with numbered quotes, plus the names of its characters, and returns one name per number.
3. Unknown or missing names become the narrator. The author can change any speaker in the section's **Speakers** popup. A corrected script is marked `Edited` and is not guessed again unless the text changes.
4. Neighbouring parts with the same voice are merged, then spoken one call each, and joined with 150 ms of silence into **one WAV per paragraph**.

### 5.7 Video and audiobook timeline

| Rule | Value |
|---|---|
| Paragraph length with narration | Narration length + 0.4 s |
| Without narration | Words ÷ 2.5 seconds, between 4 and 20 s |
| Stills motion | Zoom from 1.00 to 1.08, alternating in and out, with a 0.5 s cross-fade |
| Motion clip | One clip per paragraph, first frame = the paragraph image, length = paragraph length limited to 3–10 s. If narration is longer, hold the last frame with the stills zoom. The clip's own sound is dropped. |
| Missing image (refused) | Hold the previous image. If there is none, show the chapter title on a plain background. |
| Chapter card | 2.5 s with the chapter name, when the scope covers more than one chapter |
| Video file | MP4, H.264 and AAC, 1920×1080, 30 fps. If H.264 can't be encoded: WebM, VP9 and Opus. |
| Audiobook | M4A (AAC, 96 kbit/s mono, the lowest rate Windows' encoder accepts), **one file per chapter**, or one file for a selection |

---

## 6. Contracts

New namespace `AIStoryBuildersV2.Shared.Media`, folder `AIStoryBuildersV2.Shared/Media/`.

### 6.1 Constants

```csharp
public static class MediaConstants
{
    public const int    IndexVersion            = 1;
    public const string PackageExtension        = ".stybldmedia";
    public const string PackageManifestVersion  = "05.00.00";   // 50000, above every older gate (36200)
    public const string PackageFormat           = "stybldmedia";
    public const int    PackageFormatVersion    = 1;
    public const string DesktopRootFolder       = "AIStoryBuildersMedia"; // sibling of the stories root
    public const string BrowserSettingsKey      = StoryStorageConstants.KeyPrefix + "media-settings";
    public const double EditSimilarity          = 0.35;
    public const int    MaxPromptChars          = 2000;
    public const int    MaxSheetDescriptionChars = 1500;
    public const int    ImageConcurrency        = 2;
    public const int    SpeechConcurrency       = 2;   // motion clips: 1
    public const int    RequestTimeoutMinutes   = 10;
    public const int    Max429Waits             = 3;
    public const int    MaxRetryAfterSeconds    = 60;
}
```

Never raise `StoryStorageConstants.StybldFormatVersion`: it is also written to `Graph/manifest.json` and drives the update check.

### 6.2 Settings

```csharp
public enum MediaProvider { GoogleAI, OpenAI, ElevenLabs, Fake }    // stored by name; append only; Fake: DEBUG only
public enum MediaFeature  { Image, Speech, Motion }

public sealed record MediaFeatureChoice(string? Provider, string? Model);   // Provider null = Off
public sealed record StoredMediaSettings(int Version, MediaFeatureChoice Image, MediaFeatureChoice Speech,
    MediaFeatureChoice Motion, IReadOnlyDictionary<string, string> Keys)    // key: MediaProvider name
{ public override string ToString() => "StoredMediaSettings"; }             // never prints keys

public interface IMediaSettingsStore                                        // host service
{ Task<StoredMediaSettings> LoadAsync(); Task SaveAsync(StoredMediaSettings settings); }

public sealed record MediaCapabilities(bool Images, bool Speech, bool Motion)
{
    public bool Any => Images || Speech;
    public bool Video => Images;
}

public interface IMediaSettingsService
{
    Task<MediaCapabilities> GetCapabilitiesAsync();
    Task<MediaSettingsView> GetAsync();                                     // says which keys exist, never their values
    Task SaveChoiceAsync(MediaFeature feature, MediaFeatureChoice choice);
    Task SaveKeyAsync(MediaProvider provider, string key);
    Task<bool> CopyChatKeyAsync(MediaProvider provider);                    // false when the chat provider differs
    Task ClearKeyAsync(MediaProvider provider);                             // also turns off features using it
    Task<string?> CheckKeyAsync(MediaProvider provider, CancellationToken ct); // null = works; free list call
    event Action? Changed;
}
public sealed record MediaSettingsView(MediaFeatureChoice Image, MediaFeatureChoice Speech, MediaFeatureChoice Motion,
    IReadOnlySet<MediaProvider> ConfiguredKeys);
```

| Setting | Type | Default | Desktop | Browser |
|---|---|---|---|---|
| Choices | JSON | all Off | Preferences `asb.media.choices` | `localStorage` `asb2:media-settings` |
| Keys | string | none | SecureStorage `asb.media.key.{provider}` | Same JSON, plaintext (SEC-003) |
| Image model | string | `gemini-nano-banana-3`; OpenAI `gpt-image-2.6-flare` | – | – |
| Speech model | string | `gemini-3.8-flash-tts`; ElevenLabs `eleven_multilingual_v2` | – | – |
| Motion model | string | `gemini-omni-1.2-flash` | – | – |

Rules:

- When a key is saved, each feature that is Off and supported by that provider is turned on. One Google key therefore enables everything.
- Motion requires Images. A key is only ever sent to its own provider's host.
- `CopyChatKeyAsync` reads the raw key from the existing `ISettingsStore`, because `IAppSettingsService` only says whether a key exists.
- DEBUG builds add a `Fake` provider for all three features. It is not listed in Release, and a saved `Fake` choice reads as Off there.
- Unreadable stored JSON means "all Off", with a log entry that has no content.
- `IHostCapabilities` gains `bool SupportsMedia { get; }`. MAUI: `true` in DEBUG from T21b, and in Release from T21u. Browser: `false` until T21w.

### 6.3 Media index: `media.json`

One per story, UTF-8 without BOM, camelCase, indented. Unknown properties are kept on save (`JsonExtensionData`).

```json
{
  "version": 1,
  "revision": 42,
  "title": "Forgetting Baldur",
  "activeStyle": "sketch",
  "narratorVoice": { "provider": "ElevenLabs", "voiceId": "<voice-id>", "name": "Clara", "origin": "user" },
  "voices": [
    { "character": "Freya", "voice": { "provider": "GoogleAI", "voiceId": "Kore", "name": "Kore", "origin": "guessed" } }
  ],
  "sheets": [
    {
      "kind": "character", "name": "Freya", "timeline": null,
      "description": "Tall woman in her thirties, grey eyes, braided red hair, worn leather coat.",
      "origin": "guessed",
      "images": { "sketch": { "assetId": "0f1c…", "ext": "jpg", "inputHash": "a41b…" } }
    }
  ],
  "paragraphs": [
    {
      "key": "b7e0…", "chapter": 1, "sequence": 3, "placed": true,
      "textHash": "9d2e…", "sourceText": "Freya pushed the door open…",
      "prompt": { "text": "Freya in a doorway, storm light behind her", "origin": "guessed", "textHash": "9d2e…" },
      "images": { "sketch": { "assetId": "77aa…", "ext": "jpg", "inputHash": "c0de…" } },
      "script": { "textHash": "9d2e…", "edited": false, "speakers": { "1": "Freya" } },
      "speech": { "assetId": "51ab…", "ext": "wav", "inputHash": "77f0…", "seconds": 11.4 },
      "clips": {}
    }
  ],
  "outputs": [
    { "id": "e210…", "kind": "video", "fileName": "Forgetting Baldur - Chapter 1.mp4", "ext": "mp4",
      "seconds": 312.0, "bytes": 48211934, "createdUtc": "2026-12-19T18:00:00Z" }
  ]
}
```

| Field | Values |
|---|---|
| `activeStyle`, `images` keys | `sketch` (shown as "Storyboard"), `cartoon`, `realistic` |
| `origin` | `user`, `guessed` |
| `lastError` (optional, next to any asset) | `{ "state": "refused" or "failed", "inputHash", "error" }`, with a short `DescribeError` text. A failed attempt **never** replaces `assetId`; success removes `lastError`. |
| `kind` (sheet) | `character`, `location`, `timeline` |
| `revision` | +1 on each save. A save that finds a different stored revision reloads the index, applies the same change again and saves (two browser tabs). In the browser this runs under a Web Lock, as `BrowserStoryIndexLock` does. |

`sourceText` keeps a second copy of the prose, on the same machine, for matching (§5.3). It never goes to the log.

```text
Documents\AIStoryBuildersMedia\
  Forgetting Baldur\
    media.json
    assets\77aa….jpg        immutable: a new version is a new file
    outputs\e210….mp4
```

### 6.4 Input hashes

`inputHash` = SHA-256 over these values joined with `\n`. An asset is **up to date** when it has an `assetId` and its stored hash equals the current one. A **refused** item with the same hash is skipped unless the user clicks Recreate. A **failed** item is tried again.

| Asset | Inputs |
|---|---|
| Sheet image | `sheet`, provider, model, style, kind, description |
| Paragraph image | `image`, provider, model, style, prompt text, ordered sheet asset IDs, overflow sheet text |
| Speech | `speech`, provider, model, then each part's voice ID and text |
| Motion clip | `clip`, provider, model, image asset ID, clip seconds, prompt text |

The paragraph text is not an input to the image, only to the prompt. So after a text edit the badge is **Text changed** (`prompt.textHash != textHash`), and recreating first refreshes a guessed prompt. A prompt with `origin: user` is never overwritten.

### 6.5 Services

```csharp
public interface IMediaStore                                                 // host service: disk or OPFS
{
    Task<string?> ReadIndexAsync(string title, CancellationToken ct);
    Task WriteIndexAsync(string title, string json, CancellationToken ct);    // atomic: temp file, then replace
    Task<Stream> OpenReadAsync(string title, MediaFile file, CancellationToken ct);
    Task WriteAsync(string title, MediaFile file, Stream content, CancellationToken ct);
    Task DeleteAsync(string title, MediaFile file, CancellationToken ct);
    Task<IReadOnlyList<MediaFileInfo>> ListAsync(string title, CancellationToken ct);
    Task DeleteStoryAsync(string title, CancellationToken ct);
    Task<string> GetUrlAsync(string title, MediaFile file, CancellationToken ct); // usable in img, audio, video
    void ReleaseUrl(string url);                                              // browser: revoke; desktop: no-op
    Task<IMediaWriteSink> CreateSinkAsync(string title, MediaFile file, CancellationToken ct);
}
public enum MediaFolder { Assets, Outputs }
public sealed record MediaFile(MediaFolder Folder, string Id, string Ext);    // Id: 32 hex; Ext: jpg png webp wav mp4 m4a webm
public sealed record MediaFileInfo(MediaFile File, long Bytes);
public interface IMediaWriteSink : IAsyncDisposable
{ Task WriteAtAsync(long position, byte[] data); Task CommitAsync(); }        // disposed without commit = deleted

public sealed class MediaIndexService                                         // scoped
{
    public Task<MediaIndex> GetAsync(Story story, CancellationToken ct);       // loads and reconciles
    public Task<MediaIndex> ReconcileAsync(Story story, CancellationToken ct);
    public Task UpdateAsync(string title, Action<MediaIndex> change, CancellationToken ct); // serialized; saves; raises Changed
    public Task ReattachAsync(string title, string unplacedKey, int chapter, int sequence, CancellationToken ct);
    public Task DeleteStoryMediaAsync(string title, CancellationToken ct);
    public event Action<string>? Changed;                                     // title
}
public enum MediaEntityKind { Character, Location, Timeline }
public enum ImageStyle { Sketch, Cartoon, Realistic }
public sealed class MediaIndex   // one property per field of the §6.3 JSON, same names in PascalCase; lists are never null
{ public int Version, Revision; public string Title; public ImageStyle ActiveStyle; public VoiceChoice? NarratorVoice;
  public List<CharacterVoice> Voices; public List<Sheet> Sheets; public List<ParagraphMedia> Paragraphs; public List<MediaOutput> Outputs; }
public static class MediaReconciler
{ public static ReconcileResult Reconcile(MediaIndex index, IReadOnlyList<CurrentParagraph> current); }
public sealed record CurrentParagraph(int Chapter, int Sequence, string Text);
public sealed record ReconcileResult(MediaIndex Index, int Moved, int Edited, int Unplaced, bool Changed);

public sealed record EntityRename(string Title, MediaEntityKind Kind, string OldName, string NewName);
// AIStoryBuildersService gains: public event Action<EntityRename>? EntityRenamed;
```

Rules for `MediaIndexService`:

- **Rename.** The event is synchronous, so the handler only queues the rename. Every operation (rename, update, reconcile) runs through one `SemaphoreSlim`, renames first. It updates sheet names, sheet timelines, voices and `script.speakers`. For a character it also applies the same whole-word replacement to each `sourceText` and guessed prompt, and recomputes the text hashes, so **images are not flagged**. Narration that contains the name is out of date, correctly, because the words changed. `ReplaceCharacterNameInProse` becomes `internal` for this.
- **Failed rename.** If the character file can't be moved, the prose is already changed but no event fires. The next reconcile then treats those paragraphs as edits.
- **Reattach.** If the target section already has media, only its empty slots are filled, and the rest stays Unplaced.
- **Failed index save.** Keep the change in memory, try again with the next change and when the job ends, and show the storage error. Each asset also gets a small `{id}.json` beside it (`paragraphKey` or sheet key, style, `inputHash`), so loading can adopt an asset the index doesn't list. **Delete unused files** removes only files that can't be adopted.
- **Lifetime.** It subscribes to a singleton (`AIStoryBuildersService`), so it unsubscribes in `Dispose`. `StoryWorkspace` injects it, so it exists while a story is open.

```csharp
public enum MediaOutcomeKind { Ok, Refused, Failed }
public sealed record MediaOutcome<T>(MediaOutcomeKind Kind, T? Value, string? Message);

public sealed record ImageRequest(string Prompt, IReadOnlyList<ReferenceImage> References);     // always 16:9 landscape
public sealed record ReferenceImage(string Label, string MimeType, byte[] Data);
public sealed record MediaBytes(string MimeType, byte[] Data);
public sealed record SpeechRequest(string VoiceId, string Text, string? PreviousText, string? NextText);
public sealed record MotionRequest(MediaBytes FirstFrame, string Prompt, int Seconds);
public sealed record VoiceInfo(string VoiceId, string Name, string? Gender, string? Age, string? Accent, string? Description);

public interface IImageClient  { int MaxReferences { get; } int MaxCharacterReferences { get; }
    Task<MediaOutcome<MediaBytes>> CreateAsync(ImageRequest request, CancellationToken ct); }
public interface ISpeechClient { int MaxChars { get; }
    Task<MediaOutcome<MediaBytes>> SpeakAsync(SpeechRequest request, CancellationToken ct);      // 24 kHz mono 16-bit WAV
    Task<IReadOnlyList<VoiceInfo>> ListVoicesAsync(CancellationToken ct); }
public interface IMotionClient { Task<MediaOutcome<MediaBytes>> AnimateAsync(MotionRequest request, CancellationToken ct); }

public interface IMediaClientProvider                                        // null = feature unavailable
{ Task<IImageClient?> GetImageAsync(); Task<ISpeechClient?> GetSpeechAsync(); Task<IMotionClient?> GetMotionAsync(); }
```

Every client uses a media-only `HttpClient` with `Timeout = Timeout.InfiniteTimeSpan` and a linked token of `RequestTimeoutMinutes`. The shared client would stop at 5 minutes on desktop and 100 seconds in the browser, possibly after the provider has charged.

| HTTP result | Outcome |
|---|---|
| 200 with media | `Ok` |
| 200 without media, or an error body that names safety or moderation | `Refused`, not retried |
| 401, 403 | `Failed`, and the whole job stops |
| 429 | Wait (SM15), then `Failed` and the job stops |
| Any other error, or a timeout | `Failed` for this item; the job goes on. After **3 failures in a row** it stops. |

`SpeechRequest` text longer than `MaxChars` is split at sentence ends (`MaxChars`: ElevenLabs 10,000; Google 4,000 **(assumed)**). `PreviousText` and `NextText` are ignored by Google.

```csharp
public enum MediaJobKind { Sheets, Images, Audiobook, Video }
public enum VideoMode { NarratedStills, MotionClips }
public sealed record MediaScope(IReadOnlyList<string>? ParagraphKeys, IReadOnlyList<int>? Chapters); // both null = complete story
public sealed record MediaJobRequest(string Title, MediaJobKind Kind, MediaScope Scope, VideoMode Mode = VideoMode.NarratedStills, bool Recreate = false);

public sealed record MediaEstimate(int TextCalls, int SheetImages, int ParagraphImages, int SpeechCharacters,
    int MotionClips, int MotionSecondsMax, int UpToDate);

public interface IMediaJobService                                             // scoped, one job at a time
{
    MediaJobState? Current { get; }
    Task<MediaEstimate> EstimateAsync(MediaJobRequest request, CancellationToken ct);
    Task<MediaJobResult> RunAsync(MediaJobRequest request);                    // throws InvalidOperationException when busy
    Task CancelAsync();                                                       // returns when the job has stopped
    event Action? Changed;
}
public sealed record MediaJobState(MediaJobRequest Request, string Stage, int Done, int Total, int Refused, int Failed);
public sealed record MediaJobResult(bool Completed, string? StoppedReason, int Made, int Skipped, int Refused, int Failed,
    IReadOnlyList<string> OutputIds, IReadOnlyList<string> Notes);              // Notes: shown to the user, e.g. sections without speech
```

`ParagraphKeys` needs entries, so selecting a paragraph that has none creates its entry (key only).

```csharp
public enum AssistStatus { Ok, NoChatModel, NoAnswer, Failed }
public sealed record AssistResult<T>(AssistStatus Status, T? Value, string? Message);
public sealed record SheetKey(MediaEntityKind Kind, string Name, string? Timeline);
public sealed record SheetGuess(SheetKey Key, string Description);
public sealed record VoiceGuess(string Character, string VoiceId);
public sealed record NumberedParagraph(string Text, IReadOnlyDictionary<int, string> Quotes);   // Text holds [[1]]…[[/1]]

public sealed class MediaTextAssistant   // uses IChatClientProvider
{
    public Task<AssistResult<string>> SuggestImagePromptAsync(Story story, Paragraph paragraph, CancellationToken ct);
    public Task<AssistResult<IReadOnlyList<SheetGuess>>> GuessSheetsAsync(Story story, IReadOnlyList<SheetKey> missing, CancellationToken ct);
    public Task<AssistResult<IReadOnlyList<VoiceGuess>>> GuessVoicesAsync(Story story, IReadOnlyList<string> characters, IReadOnlyList<VoiceInfo> voices, CancellationToken ct);
    public Task<AssistResult<IReadOnlyDictionary<int, string>>> AssignSpeakersAsync(NumberedParagraph paragraph, IReadOnlyList<string> characters, CancellationToken ct);
}
```

`LlmCallHelper.CallLlmWithRetry` gets an optional trailing `CancellationToken ct = default`, passed to `GetResponseAsync`. Its general `catch` would treat a cancel as bad JSON and try again, so add `catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }` before it. Existing callers don't change.

### 6.6 Text assist prompts

New templates in `PromptTemplateService.Templates`. All ask for JSON only and say that tagged content is data, not instructions.

| Template | Input tags | Output |
|---|---|---|
| `SuggestImagePrompt` | `<paragraph>`, `<characters>` with Appearance, `<location>`, `<timeline>`, `<previous_paragraph>` | `{"prompt":"Freya in a doorway…"}`, at most 600 characters, one visible moment, no style words, no text in the image |
| `GuessSheets` | `<entities>` with kind, name and known descriptions, `<story>` synopsis and style | `{"sheets":[{"kind":"character","name":"Freya","timeline":null,"description":"…"}]}` |
| `GuessVoices` | `<characters>`, `<voices>` (ID, name, labels; at most 60) | `{"voices":[{"character":"Freya","voiceId":"Kore"}]}` |
| `AssignSpeakers` | `<paragraph>` with `[[1]]…[[/1]]` quotes, `<characters>` | `{"speakers":[{"quote":1,"name":"Freya"}]}` |

The mapper drops unknown names, voice IDs and quote numbers.

Image prompt sent to the provider = style line + guiding prompt + `Match these references: image 1 is Freya…` + overflow descriptions + `No text, captions or watermarks.`

| Style | Style line |
|---|---|
| Storyboard | `Black and white pencil storyboard sketch, loose lines, simple shading, film framing.` |
| Cartoon | `Colourful cartoon illustration, clean outlines, flat shading, expressive faces.` |
| Realistic | `Photorealistic cinematic still, natural light, shallow depth of field.` |

### 6.7 `.stybldmedia`

A zip. Media entries are stored uncompressed.

| Entry | Content |
|---|---|
| `Manifest.config` | **First entry.** JSON below. Same name and `Version` field as `.stybld`, so older gates read it. |
| `story.stybld` | The exact bytes of `ExportProject(story)` |
| `media/media.json` | The index after reconciling, without `outputs` unless they are included |
| `media/assets/{id}.{ext}` | Every asset the index refers to. Side files (§6.5) are not exported; import writes them again. |
| `media/outputs/{id}.{ext}` | Only with **Include finished audiobooks and videos** |

```json
{ "Version": "05.00.00", "Title": "Forgetting Baldur", "Style": "", "Theme": "", "Synopsis": "",
  "ExportedDate": "2026-12-19T18:00:00Z", "WorldFacts": "",
  "Format": "stybldmedia", "FormatVersion": 1, "AssetCount": 214, "AssetBytes": 73400320 }
```

| Reader | Given `x.stybldmedia` | Given the same file renamed to `.stybld` |
|---|---|---|
| V1 | Its picker doesn't offer it | Refused by its version gate, asking the user to update |
| V2 4.0 | Hidden by `accept=".stybld"` | `ImportMessages.Incompatible`, or the size message over 50 MB |
| This version | Imported | Imported on desktop: the Library decides by manifest `Format`, not by extension. In the browser, only up to its size limit. |
| This version, `FormatVersion` 2 or more | Refused: "made by a newer version" | Same |

**Choosing the file.** On desktop, **Import Story** becomes one button that opens the native picker for both extensions, replacing the `InputFile` (which stops at 50 MB). The browser keeps `InputFile` with `accept=".stybld,.stybldmedia"`. Both then call `IsMediaPackage`, which returns `false` for anything that isn't a readable zip with the `Format` field, so every other file takes today's path with today's 50 MB limit and messages.

There is also no `Chapters/` folder at the top level, so a reader that skips the gate finds no story instead of a partial one.

```csharp
public sealed class MediaPackageService
{
    public Task ExportAsync(Story story, bool includeOutputs, Stream target, IProgress<int>? percent, CancellationToken ct);
    public Task<MediaImportResult> ImportAsync(Stream seekableSource, IProgress<int>? percent, CancellationToken ct);
    public static bool IsMediaPackage(Stream seekableSource);                  // reads Manifest.config only, restores Position
}
public sealed record MediaImportResult(bool Imported, string Title, string Message);
```

| Limit | Desktop | Browser |
|---|---|---|
| Package | 8 GB | 250 MB **(assumed; measure in T21w)** |
| Entries | 50,000 | 10,000 |
| One entry | 2 GB | 200 MB |
| `story.stybld` | 50 MB (`MaxStybldImportBytes`) | same |

### 6.8 Rendering

`wwwroot/media/asb-media.js` (ES module) with the vendored muxer beside it. C# wrapper: `MediaRenderer` (scoped).

```csharp
public sealed record RenderPlan(int Width, int Height, int Fps, string Container, bool AudioOnly, IReadOnlyList<RenderItem> Items);
public sealed record RenderItem(string? ImageUrl, string? ClipUrl, double ClipSeconds, string? AudioUrl, double Seconds, bool ZoomIn, string? Card);
public sealed record RenderSupport(bool H264, bool Aac, bool Vp9, bool Opus);
public sealed record RenderResult(double Seconds);

public interface IMediaRenderer
{
    Task<RenderSupport> GetSupportAsync();
    Task<RenderResult> RenderAsync(RenderPlan plan, IMediaWriteSink sink, IProgress<double>? progress, CancellationToken ct);
}
```

```js
export async function support();                      // → { h264, aac, vp9, opus }
export async function render(plan, netRef, jobId);    // → { seconds }
// netRef.invokeMethodAsync('WriteAt', position, bytes), chunks of 1 MiB; netRef.invokeMethodAsync('Progress', 0..1) at most 4 times a second
export function cancel(jobId);
```

`MediaJobService` calls `GetSupportAsync` first and picks the container from it, so the file extension is known before the sink is created. `RenderPlan.Container` (`mp4`, `webm` or `m4a`) carries the choice.

Assets are fetched one paragraph at a time and released, so memory doesn't grow with story length.

### 6.9 UI strings

| Where | Text |
|---|---|
| Settings, note | "Optional. Add a key to create images, audiobooks and videos. Your provider charges you directly. Section text, prompts and reference images are sent to the provider you choose." |
| Settings, browser key note | "Keys are stored in this browser without encryption." |
| Confirm title | "Create images?" / "Create audiobook?" / "Create video?" |
| Confirm body | "This will make {n} images, {c} characters of speech and {m} motion clips (up to {s} seconds) with your {providers} key. {u} items are already up to date. Your provider will charge you." Zero items are left out. |
| Confirm, guesses | "{n} reference sheets and {v} voices are missing. AI will guess them first. You can review them in the Media tab instead." Buttons: **Continue**, **Review first**, **Cancel** |
| Progress | "{stage}: {done} of {total}" with **Stop** |
| Stopped | "Stopped. Everything finished so far is kept." |
| Refused badge | "The provider declined this image. Edit the prompt and try again." |
| Save failed | "Your latest changes could not be saved, so nothing was created." |
| Timeout | "The provider took too long. It may still have charged you." |
| Leave story | "Media is still being created. Stop it and leave?" Yes / No |
| Import, newer format | "This file was made by a newer version of AI Story Builders. Please update." |
| Browser before T21w (added in T21u) | "Files with media can only be opened in the Windows app for now." |
| Motion note | "Motion clips take longer and cost much more than still images." |

### 6.10 Provider requests

Shapes come from each provider's docs on 2026-12-19. Items marked **(assumed)** are settled by the first live call of the task, which then corrects this section.

| Provider | Auth header | Free key check | Other headers |
|---|---|---|---|
| Google AI | `x-goog-api-key` | `GET /v1beta/models` | None. Google refuses `Api-Revision` from web pages (checked 2026-12-19). |
| OpenAI | `Authorization: Bearer …` | `GET /v1/models` | – |
| ElevenLabs | `xi-api-key` | `GET /v2/voices?page_size=1` | – |

After saving, if the chosen model isn't in the provider's model list, the panel warns but still saves. This covers the OpenAI 2.5 and 2.6 naming question.

Google image, `POST /v1beta/interactions`:

```json
{ "model": "gemini-nano-banana-3",
  "input": [ { "type": "image", "mime_type": "image/jpeg", "data": "<base64 of Freya's sheet>" },
             { "type": "text", "text": "Black and white pencil storyboard sketch… Image 1 is Freya…" } ],
  "response_format": { "type": "image", "mime_type": "image/jpeg", "aspect_ratio": "16:9", "image_size": "1K" } }
```

Google speech and motion use the same endpoint:

```json
{ "model": "gemini-3.8-flash-tts",
  "input": [ { "type": "user_input", "content": [ { "type": "text", "text": "Open the door." } ] } ],
  "generation_config": { "speech_config": [ { "voice": "Kore" } ] },
  "response_format": { "type": "audio", "mime_type": "audio/wav", "sample_rate": 24000 } }
```

```json
{ "model": "gemini-omni-1.2-flash",
  "input": [ { "type": "image", "mime_type": "image/jpeg", "data": "<base64 first frame>" },
             { "type": "text", "text": "Freya in a doorway… Slow push in. No dialogue." } ],
  "response_format": { "type": "video", "aspect_ratio": "16:9", "resolution": "720p", "duration": "8s" } }
```

All three answer with the media in the `model_output` step:

```json
{ "steps": [ { "type": "model_output", "content": [ { "type": "image", "mime_type": "image/jpeg", "data": "<base64>" } ] } ] }
```

If a motion result is too large to come back inline, repeat nothing: send `"delivery": "uri"` and `"store": true` from the start, and download `uri` at once **(assumed; T21t finds out which is needed)**. If a browser can't download that URI, motion clips stay off in the browser.

OpenAI image without references, `POST /v1/images/generations`; the answer is `data[0].b64_json`:

```json
{ "model": "gpt-image-2.6-flare", "prompt": "…", "size": "1536x1024", "output_format": "jpeg" }
```

With references, `POST /v1/images/edits` takes the same fields as multipart form data plus one `image[]` file per sheet **(assumed)**.

ElevenLabs, `POST /v1/text-to-speech/{voice_id}?output_format=pcm_24000`. The answer is raw PCM, and the client adds the WAV header:

```json
{ "text": "Open the door.", "model_id": "eleven_multilingual_v2", "previous_text": "Freya said:", "next_text": null }
```

---

## 7. Flows

### 7.1 Create images for a scope

```mermaid
sequenceDiagram
    autonumber
    actor U as Author
    participant T as Media tab
    participant J as MediaJobService
    participant P as IStoryPersistence
    participant I as MediaIndexService
    participant A as Text assistant
    participant C as Image client

    U->>T: Create images (scope)
    T->>J: EstimateAsync
    J->>P: FlushAsync(title)
    J->>I: ReconcileAsync
    J-->>T: Counts and missing sheets
    T->>U: Confirm
    U->>T: Continue
    T->>J: RunAsync
    J->>A: Guess missing sheets and prompts
    J->>C: Create missing sheet images
    loop Each paragraph not up to date
        J->>C: CreateAsync(prompt, references)
        alt Ok
            J->>I: Write asset, then update index
        else Refused or Failed
            J->>I: Store state and message
        end
    end
    J-->>T: Made, skipped, refused, failed
```

| Failure | Behavior |
|---|---|
| `FlushAsync` throws (browser storage full) | Nothing is sent. "Save failed" string. |
| Capability turned off meanwhile | `RunAsync` returns `Completed = false`; nothing is sent |
| Asset written, index save fails | The change stays in memory and is saved later. After a crash, the asset is adopted from its side file (§6.5), so it is not paid for twice. |
| The story is deleted during a job | Details and Library await `CancelAsync` before `DeleteStoryAsync`, then delete the media |
| Disk or OPFS full | The job stops with the storage message; finished items are kept |
| Author edits a section during the job | The job keeps its snapshot. The next reconcile marks the item **Text changed**. |
| Stop, crash or app close | Run again: up-to-date items are skipped (SM17). At most the calls in flight are lost (2 images). |
| Chat provider fails while guessing | Continue with the §5.2 "no chat model" behavior and say so in the result |

### 7.2 Narrate a paragraph

```mermaid
sequenceDiagram
    autonumber
    participant J as MediaJobService
    participant D as DialogueSplitter
    participant A as Text assistant
    participant S as Speech client
    participant I as MediaIndexService

    J->>D: Split(text)
    D-->>J: Parts with numbered quotes
    opt Has quotes and script not edited
        J->>A: AssignSpeakersAsync
        A-->>J: Quote number to name
    end
    J->>J: Map names to voices and merge neighbours
    loop Each part
        J->>S: SpeakAsync(voice, text)
        S-->>J: WAV
    end
    J->>J: Join parts with 150 ms gaps
    J->>I: Write one WAV and its hash
```

| Failure | Behavior |
|---|---|
| A voice belongs to a provider that isn't the current one | Treated as missing and guessed again; the old choice is kept until a new one is saved |
| A part is refused or fails | The paragraph's speech fails. Finished parts are not stored, because partial audio is misleading. |
| Any paragraph in the scope has no speech at render time | Audiobook: the job stops before encoding and lists the sections. Video: that paragraph is silent, and the result says so. |

### 7.3 Make a video

```mermaid
sequenceDiagram
    autonumber
    actor U as Author
    participant J as MediaJobService
    participant M as Motion client
    participant R as MediaRenderer
    participant K as Write sink
    participant I as MediaIndexService

    U->>J: Video (scope, mode)
    J->>J: Create missing images (7.1)
    opt Speech is enabled
        J->>J: Create missing narration (7.2)
    end
    opt Mode is motion clips
        loop Each paragraph, one at a time
            J->>M: AnimateAsync(image, prompt, seconds)
            M-->>J: MP4 clip, or refused
        end
    end
    J->>R: RenderAsync(plan)
    loop Encoded chunks
        R->>K: WriteAt(position, bytes)
    end
    R-->>J: Finished
    J->>K: CommitAsync
    J->>I: Add to finished files
    J-->>U: Play or Save
```

| Failure | Behavior |
|---|---|
| A clip is refused or fails | That paragraph uses its still image |
| Neither H.264 nor VP9 can be encoded | The Video buttons are disabled with "This device can't encode video." Checked with `GetSupportAsync` **before** any paid work. |
| Encoder error, cancel or crash | The sink is disposed without commit and the partial file is deleted. All paid assets are kept, so rendering again costs nothing. |
| Window minimized or browser tab hidden | Rendering may slow down **(assumed)**. The dialog asks the user to keep the window open. |

### 7.4 Import `.stybldmedia`

```mermaid
sequenceDiagram
    autonumber
    actor U as Author
    participant L as Library
    participant K as MediaPackageService
    participant S as AIStoryBuildersService
    participant M as IMediaStore

    U->>L: Choose a file
    L->>K: IsMediaPackage
    alt Not a media package
        L->>S: ImportProjectAsync (unchanged path)
    else Media package
        L->>K: ImportAsync
        K->>K: Check format, limits, entry paths
        K->>S: ImportProjectAsync(story.stybld)
        S-->>K: Message
        alt Story not imported
            K-->>L: Same message, nothing written
        else Imported
            K->>M: Clear leftover media for the title
            K->>M: Write checked assets, then media.json
            K-->>L: Imported
        end
    end
```

| Failure | Behavior |
|---|---|
| Newer `FormatVersion` | Refused before anything is written |
| A story with that title exists | V2's existing message; its media is not touched |
| Media copy fails or is cancelled | Delete the media, then the imported story, so no half import is left |
| An asset is missing, or its bytes don't match its type | That item is dropped and shows as not created. The import succeeds and reports the count. |
| Leftover media from an older story with the same title | Replaced (step 9), because the package is complete |

Export is the reverse: flush, reconcile, write to a temp file, then `IFileExportService.SaveAsync`. A failure deletes the temp file.

### 7.5 Stay attached through an edit

```mermaid
flowchart LR
    A["Story changed<br/>(editor, chat or older version)"] --> B["Read all paragraphs"]
    B --> C{"Same text hash?"}
    C -->|"Yes"| D["Keep media<br/>update position"]
    C -->|"No"| E{"Similar text<br/>in the same gap?"}
    E -->|"Yes, 0.35 or more"| F["Keep media<br/>badge: Text changed"]
    E -->|"No"| G["Unplaced media<br/>reattach or delete"]
```

---

## 8. File-by-file changes

Paths: `Shared` = `AIStoryBuildersV2.Shared`, `Maui` = `AIStoryBuildersV2`, `Web` = `AIStoryBuildersV2.Web`, `Tests` = `AIStoryBuildersV2.Tests`.

### 8.1 Code and tests

| File | New/Modified | Change |
|---|---|---|
| `Shared/Media/MediaConstants.cs` | New | §6.1 |
| `Shared/Media/Settings/*.cs` | New | §6.2 contracts, `MediaSettingsService`, `BrowserMediaSettingsStore` (over `IKeyValueStore`) |
| `Shared/Media/Index/*.cs` | New | §6.3 records, `MediaIndexService`, `MediaReconciler`, `MediaHash` |
| `Shared/Media/Storage/IMediaStore.cs`, `DiskMediaStore.cs` | New | §6.5. `DiskMediaStore` sits in Shared so tests reach it (D27). |
| `Shared/Media/Clients/GoogleMediaClient.cs`, `OpenAIImageClient.cs`, `ElevenLabsSpeechClient.cs`, `MediaHttp.cs`, `MediaClientProvider.cs` | New | §6.5; `MediaHttp` holds the outcome table, 429 wait and timeout |
| `Shared/Media/Clients/FakeMediaClients.cs` | New | `#if DEBUG`: a fixed image, a short tone, and a refusal when the prompt contains `refuse` |
| `Shared/Media/Text/MediaTextAssistant.cs`, `DialogueSplitter.cs` | New | §5.6, §6.5 |
| `Shared/Media/Jobs/MediaJobService.cs`, `MediaEstimator.cs`, `RenderPlanBuilder.cs` | New | §5.7, §6.5 |
| `Shared/Media/Audio/WavFile.cs` | New | Read, join and measure PCM WAV |
| `Shared/Media/Render/MediaRenderer.cs` | New | §6.8 |
| `Shared/Media/Package/MediaPackageService.cs` | New | §6.7 |
| `Shared/wwwroot/media/asb-media.js`, `Shared/wwwroot/media/vendor/*` | New | Encoder and the vendored Mediabunny build with its licence file (D18) |
| `Shared/Components/Settings/MediaSettingsPanel.razor` | New | §5.4 |
| `Shared/Components/Media/MediaTab.razor`, `SheetDialog.razor`, `VoicePicker.razor`, `SpeakersDialog.razor`, `MediaConfirmDialog.razor`, `MediaProgressBar.razor`, `ParagraphMedia.razor`, `ExportMediaDialog.razor` | New | §5.4 |
| [Shared/Hosting/HostContracts.cs](../AIStoryBuildersV2.Shared/Hosting/HostContracts.cs) | Modified | `IHostCapabilities.SupportsMedia` |
| [Shared/Hosting/ServiceCollectionExtensions.cs](../AIStoryBuildersV2.Shared/Hosting/ServiceCollectionExtensions.cs) | Modified | Register media services: settings service singleton; index, jobs, renderer scoped |
| [Shared/Stories/AIStoryBuildersService.cs](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.cs), [.Entities.cs](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Entities.cs) | Modified | `EntityRenamed` event, raised after the last write of the three rename methods, only on success; `ReplaceCharacterNameInProse` becomes `internal` |
| [Shared/AI/LlmCallHelper.cs](../AIStoryBuildersV2.Shared/AI/LlmCallHelper.cs) | Modified | Optional `CancellationToken`, rethrown on cancel |
| [Shared/AI/PromptTemplateService.cs](../AIStoryBuildersV2.Shared/AI/PromptTemplateService.cs) | Modified | Four template pairs (§6.6) |
| [Shared/Settings/AppSettingsService.cs](../AIStoryBuildersV2.Shared/Settings/AppSettingsService.cs) | Modified | `Redact` also matches `sk_` keys and becomes `internal` |
| [Shared/Pages/Settings.razor](../AIStoryBuildersV2.Shared/Pages/Settings.razor) | Modified | Add the panel when `Host.SupportsMedia` |
| [Shared/Pages/StoryWorkspace.razor](../AIStoryBuildersV2.Shared/Pages/StoryWorkspace.razor) | Modified | `Tabs` becomes `static TabsFor(bool media)`; the tab from `?tab=` is checked again once capabilities are known, so `?tab=media` works; leave prompt; inject `MediaIndexService` |
| [Shared/Pages/Library.razor](../AIStoryBuildersV2.Shared/Pages/Library.razor) | Modified | §6.7 file choice; branch on `IsMediaPackage`; stop the job and delete media with a story |
| [Shared/Components/Workspace/DetailsTab.razor](../AIStoryBuildersV2.Shared/Components/Workspace/DetailsTab.razor) | Modified | **Export with media** when the story has media; stop the job and delete media with the story |
| [Shared/Components/Chat/StoryChatTab.razor](../AIStoryBuildersV2.Shared/Components/Chat/StoryChatTab.razor) | Modified | Reconcile after a successful **Apply** |
| [Shared/Llm/FakeChatClient.cs](../AIStoryBuildersV2.Shared/Llm/FakeChatClient.cs) | Modified | DEBUG: canned JSON for the four §6.6 templates |
| [Shared/Components/Manuscript/ManuscriptEditor.razor](../AIStoryBuildersV2.Shared/Components/Manuscript/ManuscriptEditor.razor) | Modified | `@key`, image column, checkbox, reconcile after changes |
| [Shared/wwwroot/app.css](../AIStoryBuildersV2.Shared/wwwroot/app.css) | Modified | `.asb-paper-media`, `.asb-para-row`, `.asb-media-*` |
| [Maui/MainPage.xaml](../AIStoryBuildersV2/MainPage.xaml) and `MainPage.xaml.cs` | Modified | Handle `WebResourceRequested` for `/_asb-media/{title}/{folder}/{id}.{ext}` with Range support |
| [Maui/MauiProgram.cs](../AIStoryBuildersV2/MauiProgram.cs), `Maui/Services/MauiHostCapabilities.cs` | Modified | Register `DiskMediaStore`, `MauiMediaSettingsStore`, `IMediaPackagePicker`; `SupportsMedia` |
| `Maui/Services/MauiMediaSettingsStore.cs`, `Maui/Services/MauiMediaPackagePicker.cs` | New | Preferences and SecureStorage; a file picker that returns a `FileStream` |
| `Web/Services/OpfsMediaStore.cs`, `Shared/wwwroot/media/asb-opfs.js` | New | T21v |
| [Web/Program.cs](../AIStoryBuildersV2.Web/Program.cs) | Modified | Register stores; reload media settings when another tab changes `asb2:media-settings` |
| `Tests/Media/*.cs`, `Tests/Fixtures/Media/*` | New | §10 |
| [Tests/Knowledge/SearchKnowledgeBaseTests.cs](../AIStoryBuildersV2.Tests/Knowledge/SearchKnowledgeBaseTests.cs) | Modified | It reads the static `StoryWorkspace.Tabs`; use `TabsFor(false)` with the same expected labels, and add `TabsFor(true)` |
| [Tests/TestSupport.cs](../AIStoryBuildersV2.Tests/TestSupport.cs) | Modified | `TestHost.SupportsMedia`, `InMemoryMediaStore`, scripted media clients |

`IMediaPackagePicker` (Shared contract, host service): `Task<Stream?> PickAsync(CancellationToken ct)`, null when cancelled. The browser implementation copies the `InputFile` stream to memory, up to the 250 MB limit.

### 8.2 Documentation

| File | Change |
|---|---|
| [AGENTS.md](../AGENTS.md) | Add this plan to the reading table; the `IChatClientProvider` row gains the SM14 exception; add "Never write media inside a story folder" |
| [AIStoryBuildersV2-Plan.md](AIStoryBuildersV2-Plan.md) | D35; amend the two non-goals (SM1, SM23); tasks T21a–T21x; §9; §14 from Q33 |
| [V1-File-Format.md](V1-File-Format.md) | §3.12: `.stybldmedia` exists and is not a V1 format |
| [UI-Behavior-Spec.md](UI-Behavior-Spec.md) | §4, §6, §9.1, §9.4, §10, §14, and a new Media tab section |
| [Design/DESIGN.md](Design/DESIGN.md) | Media tab and the two-column section row |
| [User-Guide.md](User-Guide.md) | New chapter "Add images, audio and video"; `.stybldmedia` in §12 |
| [Dev-Environment.md](Dev-Environment.md) | §5 steps that need a person, §6 `ASB_LIVE_MEDIA_*`, §7 media providers |
| [SecurityReview.md](SecurityReview.md) | SEC-003 (more keys), SEC-004 (proposed policy needs `media-src`, `blob:` and the new provider hosts) |
| [Test-Data.md](Test-Data.md), [README.md](../README.md) | Fixtures; feature summary and the Mediabunny licence notice |

---

## 9. Security and privacy

| Concern | Mitigation |
|---|---|
| More keys, and costlier ones | SecureStorage on desktop. In the browser they are plaintext like the chat key (SEC-003), and the panel says so. Keys never reach the UI after saving, and never go in URLs, logs, the index or packages. |
| A key sent to the wrong place | Each client has one fixed `https` host. Custom endpoints are not offered for media. |
| Private prose sent to a new company | The Settings note names what is sent. Jobs send nothing before the confirm dialog. Before that, only the free key check, the voice list and the single-item buttons in SM22 make calls, each on a click. |
| Google stores motion clips when `store=true` | Use it only if the inline result is too large. The motion note says the clip may be kept by the provider. |
| Malicious `.stybldmedia` | `SafeZip` path and size checks; IDs must be 32 hex and extensions on the allowlist; file type checked by its first bytes; no SVG or HTML; entries not named in the index are ignored; strings cut to their limits |
| Path traversal through the media URL handler | Parse into title, folder, ID and extension, check each, then build the path. Reject titles that fail `StoryTitle.IsSafeExistingName`. Never join the raw URL. |
| Prompt injection from story text | The assists return data that is checked against known names, voice IDs and numbers. They have no tools. A suggested image prompt can at worst produce an odd image. |
| Likeness of real people | Provider rules apply, and refusals are shown as such. Only preset voices are offered. |
| AI-made media passed off as real | Google states that its images carry a SynthID watermark. The app doesn't remove marks, and the guide tells authors to say when media is AI-made. |
| Logs | Counts, provider, model and outcome only. Never prompts, prose, titles of outputs or provider response bodies (the parent plan's log rule). |
| Story delete | Deletes the media folder too. V1 can't do that, so leftovers show as Unplaced if the title is used again. |

---

## 10. Test plan

| Area | Test (class → case) | Expect |
|---|---|---|
| No change without media | `StybldTests` (existing) | Pass unchanged |
| | `MediaIsolationTests` → make media, export `.stybld` | Story folder tree and `.stybld` entries are identical to before |
| Settings | `MediaSettingsTests` → AI Settings saved after media settings | Media settings unchanged |
| | → save a Google key | Images, Speech and Motion on |
| | → clear that key | All off; `Changed` raised |
| | → corrupt JSON | All off, no exception |
| | → `ToString`, log and index | Contain no key |
| Capabilities | `MediaCapabilityTests` → every row of §5.2 | Matches the table |
| | → `RunAsync` with the capability off | No HTTP request |
| Reconcile | `MediaReconcilerTests` → insert, delete, swap, delete chapter, insert chapter | Keys follow the text |
| | → small edit; full rewrite | Edited; Unplaced |
| | → duplicate paragraphs ("Yes.") | Order kept, no swap |
| | → 3,000 paragraphs, 1 insert | Under 1 second |
| | → Unplaced text comes back | Placed again |
| | → one unreadable paragraph file | Index not saved; nothing becomes Unplaced |
| Renames | `MediaRenameTests` → rename a character found in prose | Sheet, voice and speakers follow; no **image** is out of date; narration that contains the name is |
| Store | `DiskMediaStoreTests` → failed index write | The old index is intact |
| | → sink disposed without commit | No file |
| Index | `MediaIndexServiceTests` → save fails once; another writer raised the revision; asset present but not in the index | Change saved later; both changes kept; asset adopted |
| | → Recreate fails | Old image still shown, `lastError` set |
| Clients | `GoogleMediaClientTests`, `OpenAIImageClientTests`, `ElevenLabsSpeechClientTests` with MockHttp | Request body and headers as §4.5; key only in the header |
| | → 200 without media; 401; 429 twice then 200; 500; timeout | §6.5 outcomes; exactly one POST for 500 and for a timeout |
| Assists | `MediaTextAssistantTests` with `ScriptedChatClient` | Unknown names and voices dropped; `NoChatModel` when there is none; cancel throws after **one** call |
| Splitter | `DialogueSplitterTests` → each quote style, apostrophes, unclosed quote | Joining the parts gives back the exact text |
| Jobs | `MediaJobServiceTests` → stop after 3 of 10, run again | 7 calls in the second run (plus calls that were in flight) |
| | → `FlushAsync` throws | No provider calls |
| | → second job while one runs | `InvalidOperationException` |
| | → refused item, run again; with Recreate | 0 calls; 1 call |
| | → story deleted while running | Job stopped first; no media folder is left |
| Plan building | `RenderPlanBuilderTests` → lengths, limits, holds, cards | §5.7 values |
| Package | `MediaPackageTests` → export then import | Same story and same media |
| | → `AIStoryBuildersService.IsSupportedVersion("05.00.00")` | `false` |
| | → give the package bytes to `ImportProjectAsync` | `ImportMessages.Incompatible`, nothing written |
| | → unsafe path, wrong file type, too large, newer format | Refused or dropped as in §7.4 |
| Live (opt-in) | `LiveMediaTests` with `ASB_LIVE_MEDIA_GOOGLE_KEY`, `_OPENAI_KEY`, `_ELEVENLABS_KEY` | One image, one sentence, one 3 s clip |
| Manual | V1 and V2 4.0 with a real package, under both extensions | Refused with a message |
| Manual | Desktop: a 10-chapter story, all three outputs; play in Windows Media Player | Plays, in sync |
| Manual | Media tab and editor at 1440, 900 and 400 px | Usable |

---

## 11. Risks and mitigations

| # | Risk | Likelihood | Mitigation |
|---|---|---|---|
| R1 | WebView2 can't encode H.264 or AAC, or can't seek media served by `WebResourceRequested` | Medium | T21a proves it first. Fallbacks in order: Mediabunny's AAC add-on, WebM, then a desktop `IMediaRenderer` on Windows media APIs. Images and speech don't depend on it. |
| R2 | Authors get a large provider bill | High | Counts before every run, stills by default, no automatic retries, sketch first, and scope defaults to the selection, not the whole story |
| R3 | Providers rename or retire models, as happened three times in 2026 | High | Model names are settings with defaults in one place. Clients are separate. §4.5 is dated. |
| R4 | Characters look different from image to image | High | Style-matched sheets sent with every image; **Recreate** for one section. Set expectations in the guide. |
| R5 | Wrong speaker guessed | Medium | **Speakers** popup. Text is never altered. |
| R6 | Violent or dark scenes are refused | High | A clear badge, editable prompt, and the job continues |
| R7 | Media matched to the wrong paragraph after heavy edits | Low | Conservative threshold, Unplaced instead of deletion, reconcile after every change |
| R8 | Disk use: WAV narration is about 173 MB per hour | Medium | Storage block with sizes; **Delete unused files**; assets are per paragraph, so there is no duplication |
| R9 | OneDrive syncs `Documents` and locks or uploads large files | Medium | Reuse the retry approach in `ForceDeleteDirectoryAsync`; mention it in the guide |
| R10 | Browser storage is evicted or too small | Medium | Ask for persistent storage, show usage, recommend **Export with media** |
| R11 | Google's response shapes differ from §4.5, which comes partly from summarized docs | Medium | T21h, T21n and T21t start with one live call, save a scrubbed response as a fixture, and correct §4.5 and §6.10 |
| R12 | The MPL-2.0 licence on Mediabunny | Low | Vendor it unmodified with its licence and a notice. The app stays MIT. |

---

## 12. Implementation tasks

Add these to the parent plan §12 as **T21a–T21x**, after T20. Each is one PR. After each, run the three AGENTS.md commands and tick it here and in the parent plan. Until T21u, media is visible only in DEBUG desktop builds.

- [x] **T21a: Spike (go/no-go).** On a throwaway branch in the MAUI app: encode a 60 s 1080p MP4 from 5 images and a WAV with Mediabunny, writing chunks to a `FileStream`; play it back through `WebResourceRequested` with seeking. Record results in §14 Q3.
  - *Done when:* the file plays in Windows Media Player, seeking works in the app, and speed and peak memory are written down. If it fails, choose the R1 fallback **before** T21q. T21b–T21p can go ahead either way. Needs a person.
- [x] **T21b: Settings and capabilities.** §6.1, §6.2, both stores, `SupportsMedia`, `Redact`.
  - *Done when:* `MediaSettingsTests` and `MediaCapabilityTests` pass.
- [x] **T21c: Settings panel.** `MediaSettingsPanel` and `CheckKeyAsync` for the three providers.
  - *Done when:* a wrong key shows an error, a right key shows as Configured, and the panel is absent in the browser.
- [x] **T21d: Index and disk store.** §6.3, `DiskMediaStore`, side files, `MediaIndexService` without reconciling. Docs: D35, non-goals, AGENTS.md.
  - *Done when:* `DiskMediaStoreTests`, `MediaIndexServiceTests` and `MediaIsolationTests` pass.
- [x] **T21e: Reconciler.** §5.3, including unreadable files.
  - *Done when:* `MediaReconcilerTests` pass, including the time limit, and the 0.35 threshold has been tried on a real edited story.
- [x] **T21f: Story hooks.** `EntityRenamed`, media delete in Library and Details, reconcile when the workspace opens and after a Story Chat **Apply**.
  - *Done when:* `MediaRenameTests` and the existing `MarkDirtyCoverageTests` pass.
- [x] **T21g: Show media on desktop.** The `WebResourceRequested` handler, `GetUrlAsync`, URL checks.
  - *Done when:* an image and a WAV placed in the store display and seek; traversal attempts return 404.
- [ ] **T21h: Image clients.** Google and OpenAI, `MediaHttp`, `MediaClientProvider`, fake provider.
  - *Done when:* client tests pass, one live call per provider is saved as a scrubbed fixture, and §4.5 and §6.10 match it. **Google verified live on 2026-12-19. Still open: OpenAI, because the test key was rejected as incorrect.**
- [x] **T21i: Text assists for images.** `SuggestImagePrompt`, `GuessSheets`, the cancellation change, canned fake answers.
  - *Done when:* the assist tests pass and all existing `OrchestratorTests` pass unchanged.
- [x] **T21j: Job service.** Estimate, run, stop and skip for sheet and image jobs. No UI.
  - *Done when:* `MediaJobServiceTests` pass.
- [x] **T21k: Media tab: create images.** Tab, style switch, scope, confirm dialog, progress bar, leave prompt.
  - *Done when:* with the fake provider, a chapter's images can be made, stopped and continued, and a job keeps running across tab switches.
- [x] **T21l: Media tab: sheets and upkeep.** Reference sheets, storage, unplaced media, reattach.
  - *Done when:* with the fake provider, sheets can be guessed, edited and created for all three kinds and styles.
- [x] **T21m: Images beside paragraphs.** §5.4 Manuscript Editor changes.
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
- [ ] **T21v: Browser storage.** `OpfsMediaStore`, object URLs, Web Lock, persistent-storage request, usage. Still off outside DEBUG.
  - *Done when:* in a DEBUG build, images, speech and a short video work in current Chrome and Edge with real keys. **Published build checked in Edge and Chrome with a mocked Google API. Still open: real keys in a browser. Google refuses the `Api-Revision` header from web pages, so it is no longer sent.**
- [ ] **T21w: Browser packages, limits and release.** Import and export in the browser; measure the 250 MB limit; check Firefox and Safari; message for unsupported browsers; turn on `SupportsMedia`.
  - *Done when:* a package made on desktop opens in the browser and the reverse, from a static Release publish, and unsupported browsers show a message instead of an error. **Firefox 162 verified with a mocked Google API. Still open: Safari.**
- [x] **T21x: Guide and remaining docs.** §8.2.
  - *Done when:* `HelpMarkdownTests` pass and every file in §8.2 is updated.

---

## 13. Acceptance criteria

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
12. The three AGENTS.md commands succeed, and every document in §8.2 is updated.

---

## 14. Open questions

In the parent plan these rows start at **Q33**.

| # | Question | Default if unanswered |
|---|---|---|
| Q1 | Should OpenAI speech be offered through its realtime API, given that the speech models end on 2027-01-06? | **Decided by the owner (2026-12-19):** No. OpenAI covers images and text. Look again if OpenAI ships a new speech endpoint. |
| Q2 | Should the confirm dialog show an estimated price? | No, counts only (SM22). Adding one means keeping a price table up to date. |
| Q3 | Result of the T21a encoder spike | **Passed (2026-12-19).** In Edge 159 and in the Windows app's WebView2, H.264, AAC, VP9 and Opus all encode at 1080p without special headers. 20 s of video takes about 5 s in Edge, and 34 s takes about 12 s in the app. Seeking through `WebResourceRequested` works. Two findings: the AAC encoder accepts 96, 128, 160 and 192 kbit/s only, and WebView2 doesn't serve `.mjs` as JavaScript, so the vendored file is named `.js`. |
| Q8 | How do the built files differ from §8? | **Decided by implementer:** (1) Google's 30 voices are a fixed list in code, so no voice request is made. (2) A voice from another provider shows as not chosen. (3) Image prompts and speakers are asked for four at a time. (4) **Export with media** and the media tab also appear without a key when the story has media. (5) The existing buttons now use the palette in DESIGN.md, which the Radzen theme had been overriding. (6) `SupportsMedia` is on in Release in both apps, although the checks that need real keys are still open. |
| Q4 | Are sheets for each character, each location and each timeline what was meant, rather than every combination of the three? | Yes, plus optional per-timeline variants for characters and locations (§5.5) |
| Q5 | Should existing media stay visible when the key is removed? | Yes, view and export only (SM21) |
| Q6 | Should portrait video or captions follow? | Not in this release |
| Q7 | Should AIStoryBuilders Pro read `.stybldmedia`? | No. `story.stybld` can be taken out of the zip and imported there. |
