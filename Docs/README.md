# AI StoryBuilders V2 documentation

Start here. This folder holds everything needed to build, test, secure and use AI StoryBuilders V2: a .NET 11 MAUI Windows app and a Blazor WebAssembly app that share one Razor class library.

On 2026-12-20 the twelve Markdown files that used to live here (four implementation plans, the file format, the UI spec, the design notes, the development and test-data notes, the security review and the user guide) were merged into the topic files below. Nothing was dropped. Where two files disagreed, the newer statement was kept; see [Conflicts resolved during consolidation](#conflicts-resolved-during-consolidation).

## The documents

| Document | What it holds | Read it when |
|---|---|---|
| [Architecture.md](Architecture.md) | Summary, goals and non-goals, current state, design, run-time flows, security and privacy design, and risks of every feature | You need to know what the app is and how a feature works |
| [Decisions.md](Decisions.md) | Every decision (D, LF, SM, BM-D, MC-D) and every open or answered question | You are about to choose something, or code cites an ID |
| [Contracts.md](Contracts.md) | Types, interfaces, settings, prompts, UI strings and provider requests that code must match | You are writing or changing code |
| [File-Formats.md](File-Formats.md) | V1's story files (byte-compatible), `LexicalFingerprint.json`, `media.json` and `.stybldmedia` | You read or write any file |
| [Implementation-Tasks.md](Implementation-Tasks.md) | File-by-file change lists, the task lists with their *done when* checks, and acceptance criteria | You pick up the next task |
| [UI-Behavior-Spec.md](UI-Behavior-Spec.md) | What every button, dialog and message does | You build or change a screen |
| [Design/DESIGN.md](Design/DESIGN.md) | Layout, tokens and styling, with the `*.dc.html` artboards beside it | You style a screen |
| [Development-And-Testing.md](Development-And-Testing.md) | Toolchain, running and publishing, steps that need a person, fixtures, expected results and every test plan | You set up a machine or write tests |
| [SecurityReview.md](SecurityReview.md) | Threat model, findings and remediation plan | You touch imports, AI tools, keys, the MCP server or hosting |
| [User-Guide.md](User-Guide.md) | How to use the app. The in-app **Help** page shows this file. | You want to know what a user sees |

[AGENTS.md](../AGENTS.md) holds the working rules for AI coding agents. Where AGENTS.md and these documents disagree, these documents win.

The HTML files in this folder are visual summaries: [Story-Media-Plan-Infographic.html](Story-Media-Plan-Infographic.html), [Batch-Media-And-MCP-Plan-Infographic.html](Batch-Media-And-MCP-Plan-Infographic.html), [WebMCP-Plan-Infographic.html](WebMCP-Plan-Infographic.html), [SecurityReview-Infographic.html](SecurityReview-Infographic.html) and [V5-Live-Test-Report.html](V5-Live-Test-Report.html).

## Parts and how to cite them

Each topic file is split into parts. A part keeps the section numbers of the document it came from, prefixed with its code, so a heading reads **SM 6.7 `.stybldmedia`** and a citation reads **SM §6.7**.

| Code | Part | Came from | Tasks | Decision IDs |
|---|---|---|---|---|
| **V2** | Core app | `AIStoryBuildersV2-Plan.md` ("the plan") | T0–T21 | D1–D35, Q1–Q32 |
| **LF** | Lexical fingerprint | `Lexical-Fingerprint-Plan.md` | T19a–T19f | LF1–LF16, LF Q25–Q30 |
| **SM** | Story media (version 5.0) | `Story-Media-Plan.md` | T21a–T21x | SM1–SM25, SM Q1–Q8 |
| **MC** | Create all media and the MCP server (version 5.1) | `Batch-Media-And-MCP-Plan.md` | B1–B5, M1–M9 | BM-D1–BM-D11, MC-D1–MC-D9, MC Q1–Q10 |
| **WM** | WebMCP in the browser app, and the AI agents panel in both apps | [WebMCP-Plan.md](WebMCP-Plan.md) | WM-T1–WM-T8 | WM-D1–WM-D10 |
| **V1F** | V1 file format | `V1-File-Format.md` | | |
| **DE** | Development environment | `Dev-Environment.md` | | |
| **TD** | Test data and expected results | `Test-Data.md` | | |

The four plans shared one outline, so a plan section number tells you the file:

| Plan section | File |
|---|---|
| §1 Summary, §2 Goals, §4 Current state, §5 Design, §7 Flows, §9 Security and privacy, §11 Risks | [Architecture.md](Architecture.md) |
| §3 Decisions, §14 Open questions | [Decisions.md](Decisions.md) |
| §6 Contracts | [Contracts.md](Contracts.md), except LF §6.1–6.2 and SM §6.3 and §6.7, which are in [File-Formats.md](File-Formats.md) |
| §8 File-by-file changes, §12 Implementation tasks, §13 Acceptance criteria | [Implementation-Tasks.md](Implementation-Tasks.md) |
| §10 Test plan | [Development-And-Testing.md](Development-And-Testing.md) |

Rules for citing:

- IDs (D7, SM14, MC-D4, T21h, B4) never change and need no prefix.
- Question numbers repeat between parts, so give the part: **V2 Q19**, **SM Q3**, **MC Q4**. LF Q25–Q30 were copied into the core plan as V2 Q26–Q31.
- Old code comments that say "plan §6.2" mean **V2 §6.2**.
- A bare §N inside a part means that part's own section.

## Reference repositories

Links into other repositories assume the sibling checkout layout below. `<repos>` is the local source folder. Never modify them.

| Name | Location | Role |
|---|---|---|
| **V1** | `<repos>/ADefWebserver/AIStoryBuilders` | MAUI app. **Source of truth for features and behavior.** |
| **Online** | `<repos>/AIStoryBuilders/AIStoryBuildersOnline` | WASM port of an older V1 (it has no World Facts). Reference for browser storage and browser-safe AI clients. |
| **KGB** | `<repos>/KnowledgeGraphBuilder` | Source of the solution structure, the AI Settings code and the Knowledge Base code |
| **This repo** | `<repos>/AIStoryBuilders/AIStoryBuildersV2` | V2, rebuilt from a .NET 10 scaffold onto .NET 11 (T0) |

## Conflicts resolved during consolidation

| # | Topic | Older statement | Kept (newer) |
|---|---|---|---|
| 1 | Story Chat's KB checkbox name | Core plan said **Search knowledgebase** for both | UI spec, DESIGN, Test-Data and the app: **Include Knowledgebase** in Chat, **Search knowledgebase** in the paragraph AI prompt |
| 2 | Workspace tab order | No Media tab | Media sits between Chapters and Knowledgebase when shown (D35) |
| 3 | Media in the browser app | "Off until T21w" | `SupportsMedia` is on in Release in both apps (SM Q8) |
| 4 | Product and package version | 5.0 | `AppRelease.Version` is 5.1; `.stybldmedia` still carries `05.00.00`; Store manifest is `5.0.0.0` (left open for the owner, V2 Q25) |
| 5 | Fingerprint question numbers | LF said the parent plan got Q25–Q30 | The parent plan holds them as V2 Q26–Q31 |
| 6 | Acceptance criterion 12 | WASM calls only the AI provider | Also the DataExchange gateway, media providers and the update check |
| 7 | "No server" non-goals | No server of any kind | The Windows app's optional local MCP server (MC-D1–MC-D3) is the one exception. The browser app uses WebMCP, which needs no server |
| 8 | Fine-tuning leftovers | `Database` file, `DatabaseService`, `Utility.razor`, `.xls`, Excel cap | Removed (D23) |
| 9 | Routes and menu | No `/help` | `/help` route and Help menu item (V2 Q18) |
| 10 | Fonts | Inter and Newsreader bundled | Inter from Radzen; prose falls back to Georgia (V2 Q12) |
| 11 | Import Story picker | `.stybld` only | `.stybld` or `.stybldmedia`; native picker on Windows |
| 12 | Details tab buttons | No media export | **Export with media** when the story has media |
| 13 | Settings form in DESIGN | Five providers and Azure Api Version | Six providers (Blazor DataExchange added, D34), no Api Version (D8) |
| 14 | MCP tool table | `ai_new_chapters`, session-keyed chat queue | `ai_create_story`, `character_relationships`, `chat_proposals`, `chat_clear`; MCP chat has its own `StoryChatService` (MC Q7, Q8) |
| 15 | `media_create_all` result | Returned when the job ended | Returns at once; poll `media_status` (MC Q1, Q9) |
| 16 | Google voice list | `GET /v1beta/voices` | A fixed list of 30 voices in code (SM Q8) |
| 17 | Risks R5 and R6 | RC workload and RC-to-GA risk open | Resolved 2026-11-13 (D1) |
| 18 | Media security and UI rows | Missing from the core plan §9 and UI spec | Added a media-keys row (V2 §9) and the media panel (UI spec §6.6) |
| 19 | Status headers | "Draft for implementation" | Implemented through 5.1 |
| 20 | MC current state | "No ModelContextProtocol reference" | Marked as the state before the plan |
| 21 | Real hostnames in docs | Tool, Pro-site and update-check URLs | Replaced with placeholders (AGENTS.md rule) |
| 22 | Fingerprint chip tooltip | Without the voice name | `Voice: {Name}. …` |
| 23 | KB test fixture | `Fixtures/KbStory/` | Pages are added by hand; nothing is committed |
| 24 | Log line format | "V1's format" | V1's layout with a `yyyy-MM-dd HH:mm:ss ` prefix |
| 25 | Parent rule ranges | D1–D32 / D1–D34 | D1–D35 |
| 26 | BM-D10 audio-only skip | Described as reachable | Unreachable in practice (MC Q6) |
| 27 | Steps that need a person | No M3 or B4 rows; no media data locations | Added (DE §5, DE §8) |
| 28 | Core plan §4.1 | Read as the current state | Retitled as the scaffold before T0 |

Lines were dated with `git blame`; where dates tied, the more specific document and the current code decided. One item needs the owner: the Store manifest version (V2 Q25).
