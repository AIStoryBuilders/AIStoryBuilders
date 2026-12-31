# AI StoryBuilders V2 documentation

Start here. This folder holds everything needed to build, test, secure and use AI StoryBuilders V2: a .NET 11 MAUI Windows app and a Blazor WebAssembly app that share one Razor class library.

These files hold only what is current. When something changes, replace the old text instead of adding a note beside it; git keeps the history. Put a new plan into these files as a new part.

## The documents

| Document | What it holds | Read it when |
|---|---|---|
| [Architecture.md](Architecture.md) | Summary, goals and non-goals, current state, design, run-time flows, security and privacy design, and risks of every feature | You need to know what the app is and how a feature works |
| [Decisions.md](Decisions.md) | Every decision (D, LF, SM, BM-D, MC-D, WM-D) and every open or answered question | You are about to choose something, or code cites an ID |
| [Contracts.md](Contracts.md) | Types, interfaces, settings, prompts, UI strings and provider requests that code must match | You are writing or changing code |
| [File-Formats.md](File-Formats.md) | V1's story files (byte-compatible), `LexicalFingerprint.json`, `media.json` and `.stybldmedia` | You read or write any file |
| [Implementation-Tasks.md](Implementation-Tasks.md) | File-by-file change lists, the task lists with their *done when* checks, and acceptance criteria | You pick up the next task |
| [UI-Behavior-Spec.md](UI-Behavior-Spec.md) | What every button, dialog and message does | You build or change a screen |
| [Design/DESIGN.md](Design/DESIGN.md) | Layout, tokens and styling, with the `*.dc.html` artboards beside it | You style a screen |
| [Development-And-Testing.md](Development-And-Testing.md) | Toolchain, running and publishing, steps that need a person, fixtures, expected results and every test plan | You set up a machine or write tests |
| [SecurityReview.md](SecurityReview.md) | Threat model, findings and remediation plan | You touch imports, AI tools, keys, the MCP server or hosting |
| [User-Guide.md](User-Guide.md) | How to use the app. The in-app **Help** page shows this file. | You want to know what a user sees |

[AGENTS.md](../AGENTS.md) holds the working rules for AI coding agents. Where AGENTS.md and these documents disagree, these documents win.

The HTML files in this folder are visual summaries: [Story-Media-Plan-Infographic.html](Story-Media-Plan-Infographic.html), [Batch-Media-And-MCP-Plan-Infographic.html](Batch-Media-And-MCP-Plan-Infographic.html), [WebMCP-Plan-Infographic.html](WebMCP-Plan-Infographic.html), [Agent-Spend-Without-Asking-Plan-Infographic.html](Agent-Spend-Without-Asking-Plan-Infographic.html), [Provider-Key-Help-Plan-Infographic.html](Provider-Key-Help-Plan-Infographic.html), [SecurityReview-Infographic.html](SecurityReview-Infographic.html) and [V5-Live-Test-Report.html](V5-Live-Test-Report.html).

## Parts and how to cite them

Each topic file is split into parts. Section numbers are prefixed with the part's code, so a heading reads **SM 6.7 `.stybldmedia`** and a citation reads **SM §6.7**.

| Code | Part | Tasks | Decision IDs |
|---|---|---|---|
| **V2** | Core app | T0–T21 | D1–D35, Q1–Q32 |
| **LF** | Lexical fingerprint | T19a–T19f | LF1–LF16, LF Q25–Q30 |
| **SM** | Story media (version 5.0) | T21a–T21x | SM1–SM31, SM Q1–Q8 |
| **MC** | Create all media and the MCP server (version 5.1) | B1–B5, M1–M9 | BM-D1–BM-D11, MC-D1–MC-D9, MC Q1–Q10 |
| **WM** | WebMCP in the browser app, and the AI agents panel in both apps | WM-T1–WM-T8 | WM-D1–WM-D11 |
| **AS** | Spending without the app's dialog ([plan](Agent-Spend-Without-Asking-Plan.md)) | AS-T1–AS-T4 | AS-D1–AS-D11, AS Q1–Q3 |
| **KH** | Provider key help ([plan](Provider-Key-Help-Plan.md)) | KH-T1–KH-T5 | KH-D1–KH-D12, KH Q1–KH Q4 |
| **V1F** | V1 file format | | |
| **DE** | Development environment | | |
| **TD** | Test data and expected results | | |

The five plans shared one outline, so a plan section number tells you the file:

| Plan section | File |
|---|---|
| §1 Summary, §2 Goals, §4 Current state, §5 Design, §7 Flows, §9 Security and privacy, §11 Risks | [Architecture.md](Architecture.md) |
| §3 Decisions, §14 Open questions | [Decisions.md](Decisions.md) |
| §6 Contracts | [Contracts.md](Contracts.md), except LF §6.1–6.2 and SM §6.3 and §6.7, which are in [File-Formats.md](File-Formats.md) |
| §8 File-by-file changes, §12 Implementation tasks, §13 Acceptance criteria | [Implementation-Tasks.md](Implementation-Tasks.md) |
| §10 Test plan (WM: §9) | [Development-And-Testing.md](Development-And-Testing.md) |

WM differs in three places: WM §1–5, §7 and §11 are in [Architecture.md](Architecture.md#webmcp-in-the-browser-app-wm), WM §9 is its test plan, and WM §10 (documentation and screenshots) is in [Implementation-Tasks.md](Implementation-Tasks.md#wm-10-documentation-and-screenshots) with WM §8, §12 and §13.

Rules for citing:

- IDs (D7, SM14, MC-D4, T21h, B4) never change and need no prefix.
- Question numbers repeat between parts, so give the part: **V2 Q19**, **SM Q3**, **MC Q4**. LF Q25–Q30 were copied into the core plan as V2 Q26–Q31.
- Old code comments that say "plan §6.2" mean **V2 §6.2**.
- A bare §N inside a part means that part's own section.

## Reference repositories

Links into other repositories go to GitHub (V1 links use the `v1-final` tag). For local work, check them out in the sibling layout below. `<repos>` is the local source folder. Never modify them.

| Name | Location | Role |
|---|---|---|
| **V1** | `<repos>/ADefWebserver/AIStoryBuilders` | MAUI app. **Source of truth for features and behavior.** |
| **Online** | `<repos>/AIStoryBuilders/AIStoryBuildersOnline` | WASM port of an older V1 (it has no World Facts). Reference for browser storage and browser-safe AI clients. |
| **KGB** | `<repos>/KnowledgeGraphBuilder` | Source of the solution structure, the AI Settings code and the Knowledge Base code |
| **This repo** | `<repos>/AIStoryBuilders/AIStoryBuildersV2` | V2, rebuilt from a .NET 10 scaffold onto .NET 11 (T0) |
