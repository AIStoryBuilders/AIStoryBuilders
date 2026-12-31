# AIStoryBuildersV2: instructions for AI coding agents

This repository is being rebuilt from a scaffold into AI StoryBuilders V2: a .NET 11 MAUI (Windows) app and a
Blazor WebAssembly app that share one Razor class library. **Read these before writing any code:**

| Read | For |
|---|---|
| [Docs/README.md](Docs/README.md) | **Start here.** What each document holds, the part codes (V2, LF, SM, MC, WM, V1F, DE, TD) and how to cite a section. If this file and the docs disagree, the docs win. |
| [Docs/Architecture.md](Docs/Architecture.md) | Summary, goals, design, flows, security design and risks of the core app and each feature |
| [Docs/Decisions.md](Docs/Decisions.md) | Every decision (D1–D35, LF, SM, BM-D, MC-D, WM-D) and open question |
| [Docs/Contracts.md](Docs/Contracts.md) | Types, interfaces, settings, prompts and UI strings code must match |
| [Docs/File-Formats.md](Docs/File-Formats.md) | The exact story file formats. V2 must stay byte-compatible with them. Also `LexicalFingerprint.json`, `media.json` and `.stybldmedia` |
| [Docs/Implementation-Tasks.md](Docs/Implementation-Tasks.md) | The task lists (T0–T21, T19a–T19f, T21a–T21x, B1–B5, M1–M9, WM-T1–WM-T8), their *done when* checks and acceptance criteria |
| [Docs/UI-Behavior-Spec.md](Docs/UI-Behavior-Spec.md) | What every button, dialog and message does |
| [Docs/Design/DESIGN.md](Docs/Design/DESIGN.md) and `Docs/Design/*.dc.html` | Layout, tokens and styling |
| [Docs/Development-And-Testing.md](Docs/Development-And-Testing.md) | SDK, workloads, environment variables, how to run each app, steps that need a person, fixtures and expected results |
| [Docs/SecurityReview.md](Docs/SecurityReview.md) | Threat model and open security findings |

## How to work

1. **One task at a time, in [V2 §12](Docs/Implementation-Tasks.md#v2-12-implementation-tasks) order.** Each task (T0, T1, T2a, …) is one commit or PR. Don't start a task until the previous one's *done when* check passes.
2. Before you start a task, re-read its sections in the docs and the decisions it cites (D1–D35 and the feature IDs).
3. When a task is done:
   - run the three commands below
   - tick its checkbox in [V2 §12](Docs/Implementation-Tasks.md#v2-12-implementation-tasks)
   - list in the commit message anything you could not verify, such as checks that need a person ([DE §5](Docs/Development-And-Testing.md#de-5-steps-that-need-a-person))
4. **When the docs don't answer a question:**
   - use the default in [V2 §14](Docs/Decisions.md#v2-14-open-questions) if there is one
   - otherwise pick the option closest to V1's behavior, and record it as a new row in [V2 §14](Docs/Decisions.md#v2-14-open-questions) marked "decided by implementer"
   - don't stop and wait
5. Some steps need a person ([DE §5](Docs/Development-And-Testing.md#de-5-steps-that-need-a-person)). Don't fake them: leave the step unchecked and say why.

```bash
dotnet build AIStoryBuildersV2/AIStoryBuildersV2.csproj -f net11.0-windows10.0.19041.0
```

```bash
dotnet build AIStoryBuildersV2.Web/AIStoryBuildersV2.Web.csproj
```

```bash
dotnet test AIStoryBuildersV2.Tests/AIStoryBuildersV2.Tests.csproj
```

## Hard rules

| Rule | Why (doc ref) |
|---|---|
| All pages, components and app logic go in `AIStoryBuildersV2.Shared`. The MAUI and Web projects contain host services only, with no `.razor` files. | G3 |
| **Never change V1's file formats**, except that vector fields are empty (VR-D14). The only new things allowed inside a story folder are `{Title}/KnowledgeBase/` and `{Title}/LexicalFingerprint.json`. Never read or write `AIStoryBuildersSettings.config` or `ModelCache/`. | D4, D7, D33 |
| **Never write media inside a story folder.** Images, sound and video go through `IMediaStore`, outside the stories root, and travel only in `.stybldmedia`. Never raise `StybldFormatVersion`; the product version is `AppRelease.Version`. | D35 |
| Never retry a paid media call, except after HTTP 429. Never replace or delete a made file because a new attempt failed. | SM6, SM15 |
| Leave vector fields empty and keep their `\|`. Never write `[]`. Write timeline dates in V1's current-culture short form | D30, [VR-D4, VR-D6](Docs/Vector-Removal-Plan.md#3-decisions) |
| Keep the vector parser in `AIStoryBuildersV2.StoryFiles`. Worlds uses it, and old story files still hold vectors. | [VR-D10](Docs/Vector-Removal-Plan.md#3-decisions) |
| Before writing story files, delete `\|` from free text and remove line breaks from every field except paragraph content. Readers skip a bad record; they never drop the whole list. | D32 |
| Never check whether a story exists with `Directory.Exists`. Ask `IStoryLibraryStore`, because in WASM, MEMFS holds only the open story. | D5, D25 |
| Every method in [V2 §6.2](Docs/Contracts.md#v2-62-stories-sharedstories) MarkDirty list calls `IStoryPersistence.MarkDirty(title)` after its last write. Add any new writing method to that list and to its test. | §6.2 |
| Never call `ZipFile.ExtractToDirectory`. Extract entry by entry, with the Zip Slip guard. | D22 |
| Validate story titles with `StoryTitle.Validate` when a story is created, renamed or imported. Existing V1 folders are grandfathered (D29). | D29 |
| No sync-over-async (`.Result`, `.Wait()`, `GetAwaiter().GetResult()`) in Shared code | D25 |
| No static mutable state. Use `StoryGraphCache` with `StoryGraphContext`, and give each story its own KB. | D17, D26, D13 |
| Every AI call gets its client from `IChatClientProvider.GetClientAsync(model)`, and only verified models are offered. The one exception is the capability probe, which builds its own client from the unsaved settings (§5.9). Image, speech and video clients come from `IMediaClientProvider` instead, which returns null when the feature is off (SM14). | D9, D10, D35 |
| KB tools available to story AI are prefixed `kb_` and offered only when **Search knowledgebase** (paragraph AI prompt) or **Include Knowledgebase** (Story Chat) is checked, except Story Chat's `kb_delete_page` and `kb_delete_folder`, which are always offered when the KB has pages (Q21). Story Chat's page edits (`kb_create_page`, `kb_update_page`, `kb_delete_page`) and folder tools (`kb_create_folder`, `kb_rename_folder`, `kb_move_folder`, `kb_delete_folder`) only propose; nothing is written until the user clicks Apply. The paragraph retriever gets read tools only. | D14, Q19, Q20, Q21 |
| No CDN or third-party scripts and no external fonts. Vendor everything into `wwwroot`. | D18, §9 |
| Never put API keys, passwords, real hostnames or personal data in code, tests, logs, docs or commits. Exceptions: code may hold public, user-clicked links and public AI-provider endpoints (for example `LexicalFingerprintDefaults.ToolUrl`); docs may link to a provider's public sign-up, key, billing, download and help pages (KH-D1). Private hosts and resource names stay placeholders. | §9, LF15, KH-D1 |
| Use Radzen.Blazor components (pinned at `[12.1.9]`), Material icon names and the `--asb-*` tokens in `Shared/wwwroot/app.css` | DESIGN.md |
| MCP tools live in `Shared/Mcp` as `AIFunction`s. Only the Windows project references `ModelContextProtocol.AspNetCore` and ASP.NET Core; Shared and the browser app never do. No MCP tool reads or returns an API key, and paid tools go through `EstimateLedger`. | MC-D5, MC-D7, MC-D4 |
| The browser app offers the same tools through WebMCP ([WM](Docs/Architecture.md#webmcp-in-the-browser-app-wm)). Agent access is off by default in both apps. Give every new tool a group. Groups and confirmations are enforced in Shared (`AgentGate`), never in a host or in JavaScript. All WebMCP API code stays in `webmcp-bridge.js`. | WM-D1–WM-D4 |
| Register shared services in `Shared/Hosting/ServiceCollectionExtensions.cs`, and host services in `MauiProgram.cs` or `AIStoryBuildersV2.Web/Program.cs` | §5.3 |

## Reference code (read-only, outside this repo)

The docs link to these on GitHub; check them out locally as siblings ([Docs/README.md](Docs/README.md#reference-repositories)). If you can't reach them, stop and ask. Don't rebuild V1 from memory.

| Name | Path relative to this repo | Use it for |
|---|---|---|
| V1 | `../../ADefWebserver/AIStoryBuilders` | Features and behavior. **Source of truth.** |
| Online | `../AIStoryBuildersOnline` | Browser-safe adaptations: the zip lifecycle, browser embeddings, REST AI clients |
| KGB | `../../KnowledgeGraphBuilder` | Solution structure, AI Settings code, Knowledge Base code and tests |

Don't modify the reference repositories.

## Build notes

- After T0, the iOS, Android and Mac Catalyst targets build only when `-p:IncludeMobileTargets=true` is passed, and iOS and Mac Catalyst need macOS. Build the Windows TFM and the Web project on Windows.
- .NET 11 GA (SDK 11.0.100, D1) is in use. Package versions are in [V2 §6.6](Docs/Contracts.md#v2-66-apphost-and-build-configuration). Don't move to prereleases unless a build needs it, and if you do, say why in the commit.

## .NET MAUI CLI

Use the .NET MAUI CLI (`maui`) for environment checks, devices and app automation. It's a .NET global tool from
[dotnet/maui-labs](https://github.com/dotnet/maui-labs). It is experimental, so its commands can change between releases;
check `maui --help` if a command below fails.

Install or update it:

```bash
dotnet tool install -g Microsoft.Maui.Cli --prerelease
```

```bash
dotnet tool update -g Microsoft.Maui.Cli --prerelease
```

| Task | Command |
|---|---|
| Check the MAUI environment (SDK, workloads) before building, and after an SDK or Visual Studio update | `maui doctor` |
| Show the CLI version | `maui version` |
| List devices and emulators (add `--json` for scripts) | `maui device list` |
| Profile app startup | `maui profile startup` |
| Inspect a running app: visual tree, screenshot, Blazor WebView | `maui devflow MAUI tree`, `maui devflow MAUI screenshot`, `maui devflow cdp` |

Rules:

- Build and test with the `dotnet` commands in "How to work". The MAUI CLI does not replace them.
- Run the MAUI app with `dotnet run --project AIStoryBuildersV2 -f net11.0-windows10.0.19041.0`, not `dotnet build -t:Run`.
- If the MAUI build fails on the environment (for example `NETSDK1147`), run `maui doctor` first, then follow [DE §2](Docs/Development-And-Testing.md#de-2-workloads-t0). Don't let `maui doctor` install the Tizen or mobile workloads; only `maui-windows` is needed.
- `maui devflow` needs the `Microsoft.Maui.DevFlow.Agent` package in the app. It isn't referenced today. Don't add it without recording the decision in [V2 §14](Docs/Decisions.md#v2-14-open-questions), and never ship it in a Release build.
