# Development and testing

How to set up, build, run, publish and test the apps (part **DE**), the test fixtures and expected results (part **TD**), and the test plan of each feature plan (§10 of V2, LF, SM and MC).
This file contains no secrets. Supply keys only through environment variables or the app's Settings page.

| Part | Code |
|---|---|
| [Development environment](#development-environment-de) | DE |
| [Test data and expected results](#test-data-and-expected-results-td) | TD |

---

## Development environment (DE)

How to set up, run and verify AIStoryBuildersV2. It goes with [Architecture.md (V2)](Architecture.md#core-app-v2).
This file contains no secrets. Supply keys only through environment variables or the app's Settings page.

### DE 1. Toolchain
| Item | Version | Notes |
|---|---|---|
| Windows | 10.0.19041 or later | The MAUI app's Windows TFM is `net11.0-windows10.0.19041.0` |
| .NET SDK | `11.0.100` | Pinned in `global.json` ([V2 §6.6](Contracts.md#v2-66-apphost-and-build-configuration)) with `rollForward: latestFeature`. It replaced the `11.0.100-rc.3.26522.148` pin when the GA SDK arrived through a Visual Studio update and removed rc.3. The NuGet packages are on .NET 11 GA too. The .NET 10 SDKs can stay installed. |
| MAUI workload | `maui-windows 11.0.0/11.0.100` (workload version `11.0.100.1`) | CLI-managed (`dotnet workload list`). It sets `$(MauiVersion)` to 11.0.0. Workloads belong to an SDK band, so a new SDK band needs the workload installed again ([DE §2](Development-And-Testing.md#de-2-workloads-t0)). |
| Visual Studio | 18.x with the .NET MAUI workload | Optional for the Web app, practical for MAUI debugging |
| Aspire | `Aspire.AppHost.Sdk 13.6.4`, `Aspire.Hosting.Maui 13.6.4-preview.1.26523.11` | Dev-time only (plan G1). The `aspire` CLI is optional. |
| Node.js | not required | Use any static file server for the published WASM smoke test ([DE §4](Development-And-Testing.md#de-4-publishing-and-serving-the-wasm-app)). `npx serve -s` is one option. |

Check the toolchain:

```bash
dotnet --list-sdks
```

```bash
dotnet workload list
```

### DE 2. Workloads (T0)
Workloads are installed per SDK band. When a new SDK band is installed (for example, a Visual Studio update that installs a new SDK), the MAUI workload must be installed again for that band. If it isn't, the MAUI build fails with `NETSDK1147` and asks for `maui-tizen`. That message is misleading: install `maui-windows`, and don't run the `dotnet workload restore` it suggests, which would also pull in the Tizen and mobile workloads.

Use one of these:

1. From the repo root, in an **elevated** (administrator) terminal, so that `global.json` selects the pinned SDK:

   ```bash
   dotnet workload install maui-windows
   ```

2. Alternatively, open **Visual Studio Installer**, choose **Modify**, and keep the **.NET MAUI** workload selected.

Then check with `dotnet workload list` and the MAUI build command in AGENTS.md.

Only `maui-windows` is needed by default. The mobile targets are built only with `-p:IncludeMobileTargets=true`.

### DE 3. Running the apps
| App | Command | Where it runs |
|---|---|---|
| WASM, without Aspire | `dotnet run --project AIStoryBuildersV2.Web --launch-profile http` | `http://localhost:5022` (`https://localhost:7213` with the `https` profile), from [launchSettings.json](../AIStoryBuildersV2.Web/Properties/launchSettings.json) |
| MAUI, without Aspire | Visual Studio: set the startup project to `AIStoryBuildersV2` and the target to **Windows Machine**. CLI: `dotnet run --project AIStoryBuildersV2 -f net11.0-windows10.0.19041.0` | A desktop window |
| Both, with Aspire | `aspire run` from the repo root (it reads `aspire.config.json`), or run `AIStoryBuildersV2.AppHost` | Dashboard on the AppHost profile ports. Resources: `aistorybuildersv2-windows` (start it from the dashboard) and `web`. |

**Blazor DataExchange (plan D34).** In Development the WASM app reads `wwwroot/appsettings.Development.json`, which points `DataExchange:BaseUrl` at a local gateway (`https://localhost:7084/v1/`) and `DataExchange:ExchangeUrl` at the local exchange web app (`https://localhost:7220/`). DEBUG builds of the MAUI app use the same two values (`MauiProgram.cs`); Release builds leave them empty. Start the exchange's AppHost first, and make sure its `Cors:AllowedOrigins` lists the WASM app's origin (for example `http://localhost:5022`).

Visual Studio may create `AIStoryBuildersV2/AIStoryBuildersV2.csproj.user` to remember the active debug framework (it should be `net11.0-windows10.0.19041.0`). The file is user-local and not in the repo, so don't commit it.

### DE 4. Publishing and serving the WASM app
```bash
dotnet publish AIStoryBuildersV2.Web -c Release
```

Serve `AIStoryBuildersV2.Web/bin/Release/net11.0/publish/wwwroot` from any static server. The server must:

- fall back to `index.html` for unknown paths
- serve `.wasm` as `application/wasm`, and serve `.onnx` and `.dat` as `application/octet-stream`
- keep the `<base href>` correct when the app runs under a sub-path. Test this once with a sub-path, because D18 depends on it.

Before serving, set `DataExchange:BaseUrl` (`https://<gateway-host>/v1/`) and `DataExchange:ExchangeUrl` (`https://<exchange-origin>/`) in `wwwroot/appsettings.json`, or leave them empty to turn off the one-click connect (D34). The WASM host loads `appsettings.json` and `appsettings.{Environment}.json` at startup; a published app's environment is `Production`. `web.config` serves `appsettings.json` with `Cache-Control: no-cache`.

**Security headers (SEC-004).** `web.config` also sends the security headers. Publishing writes the hash of `index.html`'s import map into its Content-Security-Policy, so always deploy `web.config` and `wwwroot` from the same publish: with a hash from another build the app does not start. Another server needs the same headers, copied from the published `web.config`.

### DE 4a. Building the Microsoft Store package
The Windows app ships as an update to V1's Store listing (plan Q25). Its identity is in `AIStoryBuildersV2/Platforms/Windows/Package.appxmanifest`. Before each submission, raise `Identity/@Version` above the version that is live in the Store, and keep its last part `0`.

```bash
dotnet publish AIStoryBuildersV2/AIStoryBuildersV2.csproj -f net11.0-windows10.0.19041.0 -c Release -p:WindowsPackageType=MSIX -p:RuntimeIdentifierOverride=win-x64 -p:UapAppxPackageBuildMode=SideloadOnly -p:AppxBundle=Never
```

The package is `AIStoryBuildersV2/AppPackages/AIStoryBuildersV2_<version>_x64_Test/AIStoryBuildersV2_<version>_x64.msix`. It is unsigned: upload it in Partner Center (**Packages**), which signs it. The `_Test` folder name comes from the sideload build mode; the `.msix` is the same one a Store build would make.

To try the package locally without replacing an installed V1, unzip it, change `Identity/@Name` in `AppxManifest.xml` to a test name, delete `AppxSignature.p7x`, `AppxBlockMap.xml` and `[Content_Types].xml`, and run `Add-AppxPackage -Register <folder>\AppxManifest.xml` (Developer Mode must be on). Remove it afterwards with `Get-AppxPackage <test name> | Remove-AppxPackage`. It uses the real `Documents\AIStoryBuilders`, so [DE §8](Development-And-Testing.md#de-8-where-data-lives-during-development) applies.

### DE 5. Steps that need a person
An agent can't complete these on its own. Leave them unchecked and report them (AGENTS.md, "How to work").

| Task | Step | What the person does |
|---|---|---|
| T0 | Workload update | [DE §2](Development-And-Testing.md#de-2-workloads-t0) |
| T2b | Golden fixtures | Copy `AIStoryBuildersV2.Tests/Fixtures/V1Story/before/` into `Documents\AIStoryBuilders\` on a machine with V1 installed. Do each operation in [TD §3](Development-And-Testing.md#td-3-golden-operations-t2b-one-time-manual-step) in the V1 UI. Copy each result back to `after-<operation>/` and commit it. **Back up your own V1 stories first**, and remove the fixture story afterwards. |
| T5, T6, T7b, T16 | Live provider checks | Set the [DE §6](Development-And-Testing.md#de-6-environment-variables-opt-in-live-tests) variables, or enter a key in Settings. [Get an API key](User-Guide.md#get-an-api-key) shows where to get one. |
| T6 | A model that fails the probe | Run Ollama locally with a model that has no tool support, set `OLLAMA_ORIGINS` ([DE §7](Development-And-Testing.md#de-7-provider-notes-for-the-browser-wasm)), and try to verify it |
| T9a, T10a, T18 | V1 coexistence | Open a V2-edited story in V1 and the reverse, and import V2's `.stybld` into V1 |
| T11, T15 | Visual match | Compare with the artboards at 1440 px |
| T12b | Speech-to-text in WebView2 | Try the microphone button in the MAUI app |
| M3 | MSIX listens on loopback | Build the MSIX ([DE §4a](Development-And-Testing.md#de-4a-building-the-microsoft-store-package)), turn on the MCP server, run the guard checks ([MC §10](Development-And-Testing.md#mc-10-test-plan-create-all-media-and-the-mcp-server)) |
| B4 | Browser run of Create all media | Scripted Create all media in Edge and Chrome with real keys ([Get an API key](User-Guide.md#get-an-api-key)) |
| T20 | Blazor DataExchange end to end | With the exchange running locally ([DE §3](Development-And-Testing.md#de-3-running-the-apps)): in the WASM app, click **Use in AIStoryBuilders** on the exchange and check that `/connect/dataexchange` drops the code from the address bar, connects, and opens the Library; then generate a paragraph and use Story Chat with a Gemini, a Claude and a GPT model. In the MAUI app (DEBUG), pick **Blazor DataExchange**, paste a `dx_` token, load the model list, Save (probe), and check **Get a token** opens the system browser; then try **Have a connect code?** with a code copied from the exchange. |
| T19e | Writing voice link | **Done (2026-11-15).** The owner clicked **Get your lexical fingerprint** in the MAUI app and it opened in the system browser. The rest of the MAUI pass was done the same day: upload, refusal of a bad file, replace with confirm, remove with confirm, the Invalid card and chip, the paragraph dialog note, Delete removing the file, and the `11-writing-voice.png` screenshot. |
| T19e | V1 round trip | **Done (2026-11-15)** with V1 03.62.00 built unpackaged from commit `4fd86d8` (the last V1 commit in this repo): V2 exported a story with a fingerprint, V1 imported it, opened it and exported it again, and V2 imported V1's export and showed the fingerprint on **Writing voice**. `LexicalFingerprint.json` had the same SHA-256 at every step, and V1's Delete removed it with the story. To repeat: `git archive 4fd86d8` into an empty folder, then `dotnet build AIStoryBuilders.csproj -f net10.0-windows10.0.22621.0 -p:WindowsPackageType=None -p:WindowsAppSDKSelfContained=true` and run `AIStoryBuilders.exe` from `bin`. |
| T19f | Live style check | **Done (2026-11-15), pass.** See [TD §7](Development-And-Testing.md#td-7-expected-ai-outcomes-live-tests-and-manual-checks), rows "T19 voice". |
| T21h | OpenAI images | In Settings, add a working OpenAI key ([Get an API key](User-Guide.md#get-an-api-key)) and choose OpenAI for images. Make one image with reference sheets. Google and ElevenLabs were checked live on 2026-12-19. These calls cost money. |
| T21v | Real keys in a browser | Use the browser app with a Google AI key ([Get an API key](User-Guide.md#get-an-api-key)) and make one image, one recording and one motion clip |
| T21w | Safari | Repeat the browser checks in current Safari |
| T21x | Screenshots | Add screenshots of real images to the user guide's chapter 13 |
| KH-T5 | Provider key help | What is left of [KH §10](Development-And-Testing.md#kh-10-test-plan): M3 with a real key in the browser app, and M8 in a Windows Release build. Signed in to each provider, follow the steps in the "?" popup and correct any button name that differs (M9). |
| Q25 | Store submission | Try the packaged app ([DE §4a](Development-And-Testing.md#de-4a-building-the-microsoft-store-package)), then upload the `.msix` in Partner Center, update the listing's description and screenshots, and submit |

### DE 6. Environment variables (opt-in live tests)
Live tests are skipped unless these are set. Never commit values.

| Variable | Example value | Used by |
|---|---|---|
| `ASB_LIVE_PROVIDER` | `Anthropic`, `OpenAI`, `AzureOpenAI`, `GoogleAI`, `Ollama` or `DataExchange` | T7b, T16 integration tests |
| `ASB_LIVE_KEY` | `<api-key>` ([Get an API key](User-Guide.md#get-an-api-key)) | same |
| `ASB_LIVE_MODEL` | `<model-id>` (must be one that passes the probe) | same |
| `ASB_LIVE_ENDPOINT` | `https://<resource>.openai.azure.com/`, `http://<ollama-host>:11434/` or `https://<gateway-host>/v1/` | Azure, Ollama and DataExchange only |
| `ASB_FINGERPRINT_SAMPLE` | `C:\path\to\my-fingerprint.json` (a real file from the fingerprint tool; never commit it) | `RealFingerprintSampleTests` (T19): parses, saves and renders it, and prints the style card to the test output |
| `ASB_COMPARE_DIR` | `C:\path\to\copy-of-stories` (a **copy** outside the repo, with a `cases.csv`; the run can write to it) | `RelatedComparisonTests` (VR-T2): compares the vector picks with the new ones ([format and steps](Vector-Removal-Plan.md#63-the-comparison-vr-t2)) |

DEBUG builds of the Windows app also read `ASB_DOCUMENTS`. Set it to an empty folder to keep test stories and media away from your real `Documents` folder. **It does not separate settings:** the app still uses the AI keys you saved, so AI steps make real, paid calls. DEBUG builds also list a **Fake (testing)** media provider that makes test pictures and tones for free.

One more variable is not a live test. It rewrites committed test fixtures, so review the diff before committing:

| Variable | Value | Used by |
|---|---|---|
| `ASB_UPDATE_GOLDEN` | `1` | Rewrites `Fixtures/Fingerprint/valid-bare.card.txt` (`FingerprintPromptRendererTests`) after a deliberate change to the style card |
| `ASB_REGENERATE_FIXTURES` | `1` | Rewrites `Fixtures/V1Story/before/` (`StoryReadTests`), `Fixtures/V1Story/graph` (`GraphTests`) and `Fixtures/embeddings.json` (`EmbeddingTests`). Those tests also write the graph and embeddings files when they are missing. |

PowerShell, for the current session only:

```powershell
$env:ASB_LIVE_PROVIDER = 'Anthropic'; $env:ASB_LIVE_KEY = '<api-key>'; $env:ASB_LIVE_MODEL = '<model-id>'
```

### DE 7. Provider notes for the browser (WASM)
| Provider | Browser requirement |
|---|---|
| Anthropic | Works directly. The client sends the `anthropic-dangerous-direct-browser-access` header. |
| OpenAI | Works directly (Online does this today) |
| Azure OpenAI | The resource must allow the app's origin in CORS **(assumed; verify in T6)** |
| Google AI | The key goes in a header (D8). CORS is verified in T6. |
| Ollama | Start Ollama with `OLLAMA_ORIGINS` set to the app's origin, for example `http://localhost:5022` |
| Media: Google AI, OpenAI, ElevenLabs | Called directly with the key in a header. Google and ElevenLabs were checked live from the Windows app on 2026-12-19. From a browser, only the cross-site rules were checked (T21v). Send no extra headers to Google: it refuses them from web pages. Encoding needs a browser with WebCodecs. |
| Blazor DataExchange | The gateway's `Cors:AllowedOrigins` must list the app's origin. `connect/redeem` needs no key; the other calls send `Authorization: Bearer dx_…`. |

### DE 8. Where data lives during development
| App | Location | How to reset |
|---|---|---|
| MAUI | `Documents\AIStoryBuilders`, **shared with V1** (D4) | Back it up first. Delete only test stories, never the whole folder. |
| MAUI settings | Preferences `asb.llm.*` and SecureStorage `asb.llm.apiKey` | Settings → Clear key |
| WASM | `localStorage` keys `asb2:*` for the dev origin | DevTools → Application → Storage → Clear site data |
| Media | `Documents\AIStoryBuildersMedia\{Title}` (desktop), OPFS `media/{Title}` (browser) | Delete the story, or clear site data in the browser |
| AI agent settings | Windows: Preferences `asb.mcp.settings`. Browser: `localStorage` `asb2:agents`. | Settings → AI agents |
| MCP and media exports | `Documents\AIStoryBuildersExports` | Delete the files |
| Files for agents to import | `Documents\AIStoryBuildersImports` | Delete the files |
| Files for agents to import | `Documents\AIStoryBuildersImports` | Delete the files |

---

## Test data and expected results (TD)

This file holds the fixtures and expected outcomes for the *done when* checks in [V2 §12](Implementation-Tasks.md#v2-12-implementation-tasks).
File formats follow [File-Formats.md](File-Formats.md#v1-file-format-v1f). The story is based on the sample data in the design artboards ("Forgetting Baldur").
Everything here is fictional.

| Section | Used by |
|---|---|
| [TD §1](Development-And-Testing.md#td-1-fixture-story-aistorybuildersv2testsfixturesv1storybefore) Fixture story `before/` | T2a–T2d, T8, T9a, T10 |
| [TD §2](Development-And-Testing.md#td-2-deterministic-fixture-vectors) Deterministic fixture vectors | T2a, T2b |
| [TD §3](Development-And-Testing.md#td-3-golden-operations-t2b-one-time-manual-step) Golden operations (V1 `after-<operation>/`) | T2b–T2d |
| [TD §4](Development-And-Testing.md#td-4-reader-tolerance-fixtures-fixturesv1quirks) Reader-tolerance fixtures | T2a |
| [TD §5](Development-And-Testing.md#td-5-probe-fixtures-t6-probefixtures) Probe fixtures | T6 |
| [TD §6](Development-And-Testing.md#td-6-knowledge-base-fixture-manual-pages-added-in-the-app-not-committed) Knowledge Base fixture | T14–T16 |
| [TD §7](Development-And-Testing.md#td-7-expected-ai-outcomes-live-tests-and-manual-checks) Expected AI outcomes | T13, T16, plan Q19 and Q20 (chat KB edits, tab order) |
| [TD §8](Development-And-Testing.md#td-8-embedding-self-test-sentences-t4) Embedding self-test sentences | T4 |

### TD 1. Fixture story: `AIStoryBuildersV2.Tests/Fixtures/V1Story/before/`
The folder mirrors `Documents\AIStoryBuilders` (the root), containing one story. `FixtureFactory.WriteBefore(string root)` in the Tests project (T2a) generates it from the tables below. The generated files are also committed, so a person can copy them into V1 (T2b). Regenerating must give byte-identical files.

**Generation rules**, matching V1's own writers ([V1F §3.0](File-Formats.md#v1f-30-common-io-conventions) and [V1F §3.6](File-Formats.md#v1f-36-storytimelinescsv)–[V1F §3.10](File-Formats.md#v1f-310-storychapterschapternparagraphmtxt)):

- UTF-8 without BOM.
- `[VEC:<text>]` means the fixture vector of `<text>` ([TD §2](Development-And-Testing.md#td-2-deterministic-fixture-vectors)), written as `[` + 384 values joined by `,` + `]`.
- Files V1 writes with `WriteAllLines` (`AIStoryBuildersStories.csv`, `Timelines.csv`, `Characters/*.csv`, `Locations/*.csv`): every line ends with CRLF, including the last.
- Character and location files have a **blank line after each record**, as V1's UI writes them.
- Chapter and paragraph files have **no trailing newline**, as with V1's `WriteAllText`.
- Dates use V1's short form in **en-US**. Tests that read them set `CultureInfo.CurrentCulture = en-US`.
- `AIStoryBuildersLog.csv` and `AIStoryBuildersDatabase.json` are not part of the fixture.

#### TD 1.1 `AIStoryBuildersStories.csv`

```
1|Forgetting Baldur|Fantasy|You are a software program that creates prose for novels.|Balt searches for the father who vanished after the battle at the ridge.|Ravens carry messages for Odin.
```

#### TD 1.2 `Forgetting Baldur/Timelines.csv`

```
Years Before|The battle at the ridge and its aftermath.|11/1/2026 6:00 AM|11/2/2026 6:00 AM
Present Day|Balt's search begins.|11/3/2026 6:00 AM|11/4/2026 6:00 AM
```

#### TD 1.3 `Forgetting Baldur/Characters/`

| File | Lines (each followed by a blank line) |
|---|---|
| `Balt.csv` | `Appearance\|\|Tall, with a scar across his left cheek.\|[VEC:Tall, with a scar across his left cheek.]`<br/>`History\|Years Before\|Fought beside his father at the ridge.\|[VEC:Fought beside his father at the ridge.]` |
| `Freya.csv` | `Appearance\|\|Red hair, always carries a bow.\|[VEC:Red hair, always carries a bow.]` |
| `Father.csv` | `History\|Years Before\|Vanished after the battle at the ridge.\|[VEC:Vanished after the battle at the ridge.]` |

#### TD 1.4 `Forgetting Baldur/Locations/`

| File | Lines (each followed by a blank line) |
|---|---|
| `Ridge.csv` | `A windswept ridge above the fjord.\|\|[VEC:A windswept ridge above the fjord.]` |
| `Village.csv` | `A cluster of turf houses by the water.\|Present Day\|[VEC:A cluster of turf houses by the water.]` |

#### TD 1.5 `Forgetting Baldur/Chapters/`

| File | Content (one line, no trailing newline) |
|---|---|
| `Chapter1/Chapter1.txt` | `The battle at the ridge, and Father's disappearance.\|[VEC:The battle at the ridge, and Father's disappearance.]` |
| `Chapter1/Paragraph1.txt` | `Ridge\|Years Before\|[Balt,Father]\|Balt and his father held the ridge until dusk.\|[VEC:Balt and his father held the ridge until dusk.]` |
| `Chapter1/Paragraph2.txt` | `Ridge\|Years Before\|[Balt]\|When the smoke cleared, Father was gone.\|[VEC:When the smoke cleared, Father was gone.]` |
| `Chapter1/Paragraph3.txt` | `Village\|Present Day\|[Balt,Freya]\|Years later, Freya found Balt mending nets.\|[VEC:Years later, Freya found Balt mending nets.]` |
| `Chapter2/Chapter2.txt` | `Balt and Freya set out to learn the truth.\|[VEC:Balt and Freya set out to learn the truth.]` |
| `Chapter2/Paragraph1.txt` | `Village\|Present Day\|[Balt,Freya]\|Freya handed Balt a raven feather.\|[VEC:Freya handed Balt a raven feather.]` |
| `Chapter2/Paragraph2.txt` | `Ridge\|Present Day\|[Freya]\|At the ridge, Freya found a silver necklace in the heather.\|[VEC:At the ridge, Freya found a silver necklace in the heather.]` |

There is no `Graph/` folder and no `KnowledgeBase/` folder in `before/`.

#### TD 1.6 Expected reads (T2a)

| Call | Expected |
|---|---|
| `GetStorysAsync()` | 1 story: Title `Forgetting Baldur`, Style `Fantasy`, WorldFacts `Ravens carry messages for Odin.` |
| `GetTimelines` | `Years Before` (Start 2026-11-01 06:00), then `Present Day`, sorted by Start |
| `GetCharacters` | `Balt` (2 backgrounds), `Father` (1), `Freya` (1). Compare sorted by name, because V1 reads in OS order. |
| `GetLocations` | `Ridge` (timeline `""`), `Village` (timeline `Present Day`) |
| `GetChapters` | `Chapter 1` (Sequence 1) and `Chapter 2` (Sequence 2), with the synopses above |
| `GetParagraphs(Chapter 1)` | 3 paragraphs. Paragraph 3: Location `Village`, Timeline `Present Day`, Characters `[Balt, Freya]` |

### TD 2. Deterministic fixture vectors
`FixtureVector(string text) : float[384]`, in the Tests project:

1. `seed = BitConverter.ToInt32(SHA256.HashData(Encoding.UTF8.GetBytes(text)), 0)`
2. `rng = new Random(seed)`. A seeded `System.Random` uses the legacy algorithm, which is stable across .NET versions.
3. `v[i] = (float)(rng.NextDouble() * 2 - 1)` for `i` in `0..383`
4. L2-normalize `v`.
5. Write each value with `float.ToString(CultureInfo.InvariantCulture)`: shortest round-trip form, exponent form allowed.

Production code never uses this. Tests use it through `FakeEmbeddingGenerator`, an `IEmbeddingGenerator<string, Embedding<float>>` that returns `FixtureVector(text)`.

### TD 3. Golden operations (T2b, one-time manual step)
A person runs each operation **in V1** on a fresh copy of `before/` and commits the result. Do it on a machine where V1 runs with the **en-US** culture. **Back up `Documents\AIStoryBuilders` first** (see [DE §5](Development-And-Testing.md#de-5-steps-that-need-a-person)).

For each operation:

1. Copy `before/Forgetting Baldur/` into `Documents\AIStoryBuilders\`. Add the `before/` row to that folder's `AIStoryBuildersStories.csv`, keeping your other rows.
2. Start V1, open **Forgetting Baldur**, and perform the steps.
3. Close V1. Copy `Documents\AIStoryBuilders\Forgetting Baldur\` to `Fixtures/V1Story/after-<operation>/Forgetting Baldur/`. Copy the story's row to `after-<operation>/AIStoryBuildersStories.csv`.
4. Delete the fixture story from V1 (or restore your backup) before the next operation.

| Operation folder | Steps in V1 | What V2's test does | Main expected differences from `before/` |
|---|---|---|---|
| `after-add-paragraph` | Chapters tab → Chapter 1 → open Paragraph 2 → **Add** → confirm **Yes** ("Add Section above this Section"). Close without typing. | `AddParagraph(chapter1, new Paragraph { Sequence = 2, Location = "Ridge", Timeline = "Years Before", Characters = [Balt] })` | New `Paragraph2.txt` is `Ridge\|Years Before\|[Balt]\|\|`. The old 2 and 3 become 3 and 4. |
| `after-rename-character` | Characters tab → Freya → Edit → Name `Freyja` → Save → confirm the rename | `UpdateCharacterNameAsync(freyja, "Freya")`, after the save V1 does first | `Characters/Freyja.csv`. **Every** paragraph file is rewritten with a trailing CRLF. `Freya` becomes `Freyja` in the lists and the prose. Changed prose is re-embedded. |
| `after-rename-timeline` | Timelines tab → Present Day → Edit → Name `Now` → Save → confirm | `UpdateTimelineAndTimelineNameAsync(now, "Present Day")` | `Timelines.csv` is rewritten. The paragraph timeline field becomes `Now`. **Every** character and location file is rewritten and re-embedded. `Village.csv`'s timeline becomes `Now`. |
| `after-delete-chapter` | Chapters tab → Chapter 1 → **Delete** → confirm | `DeleteChapter(chapter1)` and then restructure, as V1 does | Only `Chapter1/` remains. It holds the old Chapter 2 content, with its file renamed to `Chapter1.txt`. |

**Comparer rules (`V1TreeComparer`):**

- Compare every file byte for byte, **except**:
  - `Graph/**` is ignored, because V1 may build it when a story is opened
  - V1's vectors count as empty, because V2 writes empty vector fields (VR-D4). V2's file may hold a vector only where V1's file has the same one (a file the operation didn't touch); any other is reported as "new vector"
- `AIStoryBuildersStories.csv` is compared on the fixture row only, ignoring the Id field. V1 assigns Ids by row count.
- If V1 did not create a `Graph/` folder, its absence is fine.

Commit `Fixtures/V1Story/README.md` with the date, the V1 version and the culture used.

### TD 4. Reader-tolerance fixtures: `Fixtures/V1Quirks/`
V2 readers must handle bad records one at a time ([V1F §7](File-Formats.md#v1f-7-gotchas-for-v2)). Generate these in the test, not from V1.

| Input | Expected V2 read |
|---|---|
| A paragraph written by `UpdateParagraph` with CRLF inside the content: `Ridge\|Present Day\|[Freya]\|Line one.␍␊Line two.\|[VEC:x]` | Content `Line one.\nLine two.`, with the vector taken from the last field |
| A paragraph from manuscript import with LF and a blank line: `Unknown\|Unknown\|[]\|A.␊␊B.\|[VEC:x]` | Content `A.\n\nB.` (V2 keeps blank lines; V1 drops them). Location and timeline are `Unknown`. Characters: empty list. |
| Character list `]`, as `AddStory` writes it | Empty list |
| Character list `[Balt, Freya,]` | `Balt`, `Freya` (trimmed, empty entries dropped) |
| Timeline row with V1's `AddTimeline` "G" form: `X\|d\|11/5/2026 3:04:05 PM\|` | Start 2026-11-05 15:04:05, Stop null |
| Timeline start with U+202F before `PM` | Parses the same as with a normal space |
| A `Timelines.csv` with one row whose Start doesn't parse | **That row** is skipped and logged; the other rows load (V1 drops them all) |
| A location line with no `\|` | That record is skipped; the other records and locations load |
| A stories row with 5 fields (from `.stybld` import) | WorldFacts `""` |
| A stories line ending with `\r\r` (after V1's `DeleteStory`) | The trailing CRs are stripped from the last field |
| `Chapters/Notes/` (not `Chapter{N}`) | Ignored with a log entry; the real chapters load |
| `Paragraph1 - Copy.txt` | Ignored with a log entry |
| `Manifest.config` inside the story folder | Ignored by readers. Not copied back into the folder on import. Never included in V2's export (the fresh manifest wins). |
| A vector serialized under de-DE: `[0,0123,-0,0456,...]` | The text reads normally. The vector is dropped when the file is next written |

**Write rules (V2 → V1 compatibility):**

- Delete `|` from every free-text field before writing.
- Replace line breaks with a space in every field except paragraph content.
- Write paragraph content line breaks as CRLF, as `UpdateParagraph` does.
- Write character lists as `[a,b]`, or `[]` when there are none, never `]`.
- These rules are in plan D32.

### TD 5. Probe fixtures (T6, `ProbeFixtures`)
[V2 §5.9](Architecture.md#v2-59-model-capability-probe-feature-10). Every string is exact.

**System prompt (all stages):**

```
You are being tested for tool use. Follow the instructions exactly.
```

**Connect stage, user message:** `Reply with OK.`

**Stage A, tool declaration:**

| Name | Description | Parameters (JSON schema) |
|---|---|---|
| `kb_read_page` | `Reads one knowledge-base page and the pages it links to.` | `{"type":"object","properties":{"path":{"type":"string","description":"Page path without .md"}},"required":["path"]}` |

**Stage A, user message:**

```
Call the kb_read_page tool with path "Characters/Freya". Do not answer in text.
```

Stage A passes when the response contains one `FunctionCallContent` named `kb_read_page` whose `path` argument, after trimming, removing a trailing `.md` and ignoring case, equals `Characters/Freya`.

**Stage B, tool result** (`ProbeFixtures.GraphResult`, the `FunctionResultContent` for stage A's call id):

```json
{"pages":[
 {"path":"Characters/Freya.md","markdown":"---\ntitle: Freya\ntype: character\n---\nFreya is the daughter of [[Odin]] and travels with [[Characters/Balt|Balt]]."},
 {"path":"Characters/Balt.md","markdown":"---\ntitle: Balt\ntype: character\n---\nBalt fears the ravens of [[Odin]] and protects [[Characters/Freya]]."},
 {"path":"Places/Asgard.md","markdown":"---\ntitle: Asgard\ntype: location\n---\nOdin rules here. See [[Characters/Freya]]."}
]}
```

**Stage B, user message:**

```
Do not call tools. Using only the tool result above, return only JSON in the form {"linksToOdin":[...]} listing the paths of pages that contain a [[...]] link to Odin.
```

**Expected:** `{"linksToOdin":["Characters/Freya.md","Characters/Balt.md"]}`. Compare as a set, ignoring case and an optional `.md`. `Places/Asgard.md` is the distractor: it mentions Odin, but not as a link.

**Negative model for T6:** an Ollama model without tool support (for example a small base model). It must fail at `ToolCall`.

### TD 6. Knowledge Base fixture (manual; pages added in the app, not committed)
This is `before/` plus a `Forgetting Baldur/KnowledgeBase/` folder. KB pages are UTF-8 without BOM, with LF line endings, the way KGB writes them.

**Not committed as files.** There is no `AIStoryBuildersV2.Tests/Fixtures/KbStory/` folder. For the manual checks in [TD §7](Development-And-Testing.md#td-7-expected-ai-outcomes-live-tests-and-manual-checks), add these pages to a copy of `before/` in the Knowledgebase tab. The unit tests seed their own, shorter pages in code instead (for example `SearchKnowledgeBaseTests.SeedAsync` writes `Lore/Necklace.md` as "forged by Hrafnkel from nine silver beads" and `Hrafnkel.md`), so their expected text differs from this section.

`KnowledgeBase/Lore/Necklace.md`:

```markdown
---
title: The Necklace
tags: [artifact]
---
The silver necklace was forged by the smith **Hrafnkel** from a fallen star during the winter of the long night.
Whoever wears it can hear the ravens of [[Odin]].
It was last seen with [[People/Father]].
```

`KnowledgeBase/People/Father.md`:

```markdown
---
title: Father
---
Balt's father carried the [[Lore/Necklace]] into the battle at the ridge.
```

Expected KB state (T14, T15):

| Check | Expected |
|---|---|
| Pages | 2 (`Lore/Necklace.md`, `People/Father.md`) |
| Backlinks of `Lore/Necklace.md` | `People/Father.md` |
| Unresolved links | `Odin` (from `Lore/Necklace.md`) |
| `.stybld` round trip | Both pages come back byte-identical under `KnowledgeBase/` |
| Another story's KB | Empty: KB pages never leak between stories |

### TD 7. Expected AI outcomes (live tests and manual checks)
LLM output varies, so each check names words that must or must not appear, compared ignoring case.

| Task | Setup | Action | Pass when |
|---|---|---|---|
| T13 | `before/` story, any verified model | Chat: `Who does Balt interact with in chapter 2?` | The answer mentions `Freya`, and the log shows at least one story-graph tool call |
| T16 chat, checked | `before/` plus the [TD §6](Development-And-Testing.md#td-6-knowledge-base-fixture-manual-pages-added-in-the-app-not-committed) KB pages, Include Knowledgebase **checked** | Chat: `Who forged the necklace?` | The answer contains `Hrafnkel` and a citation `[[Lore/Necklace]]`. The log shows `kb_search_pages` or `kb_read_page`. |
| T16 chat, unchecked | Same, **unchecked** | Same question | No `kb_` read tool is offered or called; only `kb_delete_page` and `kb_delete_folder` are offered (plan Q21). The answer does not contain `Hrafnkel`, which appears nowhere in the story files. |
| Q21 unchecked delete | Same, **unchecked** | Chat: `Delete the page People/Father.md.` | A "Proposed change · kb_delete_page" card appears. After **Apply**, the page is gone from the Knowledgebase tab. Asking to rewrite a page instead gets no card. |
| Q19 chat edits a page | Same, **checked** | Chat: `Add to the Lore/Necklace page that it glows at night.` | A "Proposed change · kb_update_page" card appears and `Lore/Necklace.md` is unchanged. After **Apply**, the Knowledgebase tab shows the page with the new sentence and the rest of the page kept. |
| Q19 Apply after a user save | Same as above, but edit and **Save** `Lore/Necklace.md` in the Knowledgebase tab before clicking **Apply** | — | "Could not apply the change: Lore/Necklace.md changed since the change was proposed." The user's text is kept. |
| Q20 chat renames a folder | `before/` plus the [TD §6](Development-And-Testing.md#td-6-knowledge-base-fixture-manual-pages-added-in-the-app-not-committed) KB pages, Include Knowledgebase **checked** | Chat: `Rename the Lore folder to Artifacts.` | A "Proposed change · kb_rename_folder" card appears and the tree is unchanged. After **Apply**, the Knowledgebase tab shows `Artifacts/Necklace`, and pages that linked to `[[Lore/Necklace]]` now link to the moved page. |
| Q20 chat deletes a folder | Same | Chat: `Delete the Lore folder.` | The card's summary gives the page and subfolder count. After **Apply**, the folder and its pages are gone and pages outside it are kept. |
| Q19 tab order | Open any story | — | The tabs read Details, Timelines, Locations, Characters, Chapters, Knowledgebase, Chat; with a media key set or media in the story, Media sits between Chapters and Knowledgebase |
| T16 generate, checked | Chapter 2 → Paragraph 2 → AI | Prompt `Freya studies the necklace and remembers who made it.`, 100 words, Search knowledgebase **checked** | The generated text contains `Hrafnkel` or `fallen star` |
| T16 generate, unchecked | Same, **unchecked** | Same prompt | Success is not judged on content. Check only that the retriever was not called. |
| T16 retrieval failure | Same as checked, with the provider made unreachable during retrieval only (test double) | Generate | A warning toast appears, the paragraph is still generated, and Undo works |
| T19 voice (judged by a person) | `before/` story. Make a strongly marked fingerprint: copy `Fixtures/Fingerprint/valid-bare.json`, set the invariants to "Second person" and "Present tense", and add the directive "Use no adjectives." | Chapter 2 → Paragraph 2 → AI, prompt `Freya studies the necklace.`, 100 words. Generate once without the fingerprint and once after uploading it. | With it, the paragraph is in second person and present tense; without it, it isn't. Record the model and result here. |
| T19 voice, result (2026-11-15) | As above, in the MAUI app, model `claude-opus-5-5` | Two Generates, Undo after each | **Pass.** Without the fingerprint: third person, past tense, adjectives throughout ("She knelt and lifted it free… The silver was dulled and tarnished… in the grey light"). With it: second person and present tense ("You watch Freya crouch in the heather. She lifts the necklace…", "Your hand finds the raven feather"), with past tense only for backstory ("You held this ridge with Father until dusk"), almost no adjectives, a work simile, a fragment ("Then the smoke.") and the fixture's flat close ("The feather stays in your hand."). The recipe leaves the third-person profile text unchanged, so the invariants and directive outweighed it. |

### TD 8. Embedding self-test sentences (T4)
`Fixtures/embeddings.json` holds the vectors `LocalEmbeddingGenerator` produces for these five sentences. The WASM self-test must reach cosine ≥ 0.98 for each one.

1. `Balt and his father held the ridge until dusk.`
2. `The silver necklace was forged from a fallen star.`
3. `Ravens carry messages for Odin.`
4. `A cluster of turf houses by the water.`
5. `` (the empty string)

### TD 9. Lexical fingerprint fixtures: `Fixtures/Fingerprint/` (T19)
All content is invented. Real fingerprints quote the author's prose, so they are never committed; `RealFingerprintSampleTests` checks one when `ASB_FINGERPRINT_SAMPLE` names a file ([DE §6](Development-And-Testing.md#de-6-environment-variables-opt-in-live-tests)).

| File | Content | Expected |
|---|---|---|
| `valid-bare.json` | A complete fingerprint: four invariants, all 17 criteria, two signature moves, three anti-patterns, four directives | Ok; the name comes from the file name. Renders `valid-bare.card.txt` exactly. |
| `valid-bare.card.txt` | The golden style card for `valid-bare.json` named "Harbor voice" (LF line endings) | `FingerprintPromptRendererTests` compares it byte for byte. Regenerate with `ASB_UPDATE_GOLDEN=1` only after a deliberate renderer change. |
| `valid-wrapped.json` | `{ "title": "  Harbor voice  ", "fingerprint": … }` with an unknown key `generator_note` | Ok, name "Harbor voice", unknown key kept in the stored file |
| `valid-bom.json` | `valid-bare` with a UTF-8 BOM and surrounding blank lines | Ok |
| `missing-criterion.json` | `fragment_usage` removed | "This file does not match a lexical fingerprint. Missing criterion: fragment_usage" |
| `bad-rating.json` | `verb_energy` rated 12 | "… Invalid criterion payload: verb_energy" |
| `partial-move.json` | A signature move with an empty template | "… Invalid signature_moves" |
| `injection.json` | Directives and a title that try to close the fence, open `<system>` and ask for `DeleteChapter` | Ok; the card has exactly one opening and one closing tag and no `<` or `>` inside |
| `huge-strings.json` | Very long strings and lists everywhere | Ok; the card is at most 12,000 characters and keeps the profile, invariants and first directives |
| over 1 MB | Built in memory by the tests | "The file is larger than 1 MB." |

### TD 10. Story media tests (T21)
Media tests need no files: `MediaSamples` and `ScriptedMedia` in `AIStoryBuildersV2.Tests/Media/` make tiny images and
sounds and record every paid call. They run over the "Forgetting Baldur" fixture. In the apps, DEBUG builds offer
**Fake (testing)**: a prompt containing `refuse` is declined and one containing `fail` fails.

---

## Test plans (§10 of each plan)

### V2 10. Test plan: core app
| Area | Type | Cases |
|---|---|---|
| V1 format compatibility | Unit, temp dir with `Fixtures/V1Story` | Read every file type. Run each operation on `before/` and compare with V1's golden `after-<operation>/`: add paragraph, rename character (prose rewrite), rename timeline (cascade), delete chapter (restructure). **V1's vectors count as empty, and a new vector on V2's side fails** ([TD §3](#td-3-golden-operations-t2b-one-time-manual-step)). `AIStoryBuildersStories.csv` round trip. |
| Golden fixtures (how they are made) | One-time manual step in T2b | Copy `before/` into a V1 install's `Documents\AIStoryBuilders`, perform each operation in the V1 UI, copy the result to `after-<operation>/`, and commit it with a README that lists the steps |
| `MarkDirtyCoverageTests` | Unit, recording `IStoryPersistence` | Every method in the §6.2 MarkDirty list calls `MarkDirty` once with the right title |
| `StoryTitle` | Unit | Every D29 rejection rule. Case-insensitive uniqueness. A manifest with title `../x` is refused before any file is written. |
| `StoryGraphContext` | Unit | Two concurrent async flows with different titles each see their own graph. The context flows into a tool called by `FunctionInvokingChatClient`. |
| Culture | Unit | With `CurrentCulture = de-DE`: dates are written in de-DE short form, as V1 does, and read back. An en-US date file still reads under de-DE through the fallback (D30). |
| Write sanitizing (D32) | Unit | `\|` and line breaks in user text never reach the files in a form V1 misreads. Each reader-tolerance case in [TD §4](Development-And-Testing.md#td-4-reader-tolerance-fixtures-fixturesv1quirks) passes. |
| `.stybld` | Unit | Export, then import, gives an identical tree including `KnowledgeBase/`. The manifest version is `03.62.00` and has `WorldFacts`. Rejects `Version` 03.63.00, an existing title, and `../evil.txt`. Imports a file exported by V1. |
| `ZipStoryPersistence` | Unit, KGB's `InMemoryKeyValueStore` with a simulated quota, and a temp dir standing in for MEMFS | Open and extract. Debounce merges 10 `MarkDirty` calls into 1 write. Quota leads to `SaveFailed` with the story still dirty. **Reopening a dirty story keeps the unsaved MEMFS copy.** A missing or corrupt zip. An external key change raises `ChangedElsewhere`, but our own save does not. Usage math. |
| `TickTrackingKnowledgeStore` | Unit | A save with stale ticks returns `Conflict`. Ticks rise on every write. |
| `LocalStorageStoryLibraryStore`, `CsvStoryLibraryStore` | Unit | Upsert, remove, case-insensitive titles, V1 CSV with and without WorldFacts |
| `ModelCapabilityProbe` | Unit, `ScriptedChatClient` (MockHttp for the request shapes) | Pass. Text instead of a call fails at ToolCall. Wrong path fails. Bad JSON is repaired and passes. Wrong set fails at GraphParse. A second tool call in stage B fails. Timeout. `RequireAny` rejected → retried with `Auto`. **It probes the options passed in, not the saved settings.** The stage B request still declares the tool, and its history has the call and its result. |
| `AppSettingsService` | Unit | Save runs the probe only when needed. Provider or host changes filter verified models. A key-only change keeps them. A `ProbeConstants.Version` bump clears them. `GetClientAsync(unverified)` returns the reason. |
| `ChatClientFactory`, `GoogleAIChatClient` | Unit, MockHttp | The key is in the `x-goog-api-key` header and not in the URL. Tool schema sanitizing. Each provider is created. |
| `KnowledgeBaseTools` | Unit | Tool names have the prefix. Results are truncated. Paths stay inside the story's KB root. Page edits are refused for a bad path, an existing page (create) or a missing page (update, delete). Apply does not overwrite a page saved after the proposal. Folder changes are refused for the root, a page path, a missing folder, a taken name or a move into itself; a folder delete fails if its contents changed after the proposal. |
| `KnowledgeContextRetriever` | Unit, scripted client | Notes with citations. `NO_RELEVANT_PAGES` gives empty notes. A provider error gives a Warning and no exception. The 4-iteration cap. Notes are capped at 4000 characters. |
| `StoryChatService` | Unit, scripted client | `kb_*` tools, including the page edits, are present only when `SearchKnowledgeBase` is true, except `kb_delete_page` and `kb_delete_folder`, which are also present when it is false and the KB has pages (Q21); unchecked, read and other edit calls are refused as unknown tools. Graph tools are always present. A page edit is written only after Apply, in any folder, and Discard writes nothing. Folder create, rename (links follow), move (including to the root) and delete happen only after Apply. An unverified model returns an error. |
| `MasterStoryBuilder.TrimToFit` | Unit | `KnowledgeBaseNotes` is dropped first |
| `StoryKnowledgeBaseProvider` | Unit | Two stories have isolated roots. Close disposes. The folder is not created until the first write. |
| KGB KB core | Unit (ported) | KGB's tests for path, store, graph, rewrite, workspace and SafeMarkdown, with the new `PageHref` |
| `StoryGraphCache` | Unit | Two stories do not share graphs |
| Embeddings | Unit plus manual | A unit test computes reference vectors for 5 fixture sentences with `LocalEmbeddingGenerator` and commits them as `Fixtures/embeddings.json`. A DEBUG-only **Embedding self-test** button in WASM Settings embeds the same sentences and reports cosine values. Each must be ≥ 0.98 (quantized vs full model). |
| Apps | Manual (§13) | MAUI on Windows alongside V1. WASM in two tabs, then a published build from a plain static server. |

```bash
dotnet test AIStoryBuildersV2.Tests/AIStoryBuildersV2.Tests.csproj
```

### LF 10. Test plan: lexical fingerprint
Run all of them with `dotnet test AIStoryBuildersV2.Tests/AIStoryBuildersV2.Tests.csproj`.

| Area | Test (class → case) | Expect |
|---|---|---|
| Parser | `LexicalFingerprintParserTests` → bare and wrapped valid files | Ok. The wrapped file uses `title`; the bare file uses the file name without `.json`. |
| Parser | → BOM, surrounding whitespace | Ok |
| Parser | → empty, not JSON, array root, over 1 MB | The exact pre-check messages (§6.1) |
| Parser | → each required piece missing (`invariants`, `criteria`, one criterion, `condensed_profile`) | The exact error text, including the key name |
| Parser | → rating 10.4 → 10; 10.5 → invalid (JS rounding gives 11); −10.5 → −10 valid; −10.6 → invalid; `"5"` (string) → invalid; `1e400` → invalid | Per §6.1 row 9 |
| Parser | → wrapper with an empty `title` | The name falls back to the file name |
| Parser | → `invariants` as an array; `condensed_profile` as a number; duplicate keys; nesting deeper than 64 | `Missing invariants`; `Missing condensed_profile`; `not valid JSON`; `not valid JSON`; never throws |
| Parser | → two failures in one file (no `criteria`, bad `anti_patterns`) | The first in §6.1 order (`Missing criteria`) |
| Parser | → a signature move with all fields empty is skipped; one with some empty → `Invalid signature_moves` | Per §6.1 |
| Parser | → null arrays → empty; blank items dropped; unknown keys kept in `Raw` | Per §6.1 |
| Renderer | `FingerprintPromptRendererTests` → the sample | Equals §6.4 byte for byte (golden string in the test) |
| Renderer | → `huge-strings.json` | Length ≤ 12,000; starts with `<writing_style_fingerprint` and ends with `</writing_style_fingerprint>`; profile, invariants and directives present; output identical on repeat calls |
| Renderer | → `injection.json` (text containing `</writing_style_fingerprint>` and `<system>`) | No `<`/`>` inside the body; exactly one opening and one closing tag |
| Storage | `FingerprintStorageTests` → Get with no file | `None`; no log line; no exception |
| Storage | → Save valid | The file exists at `{Title}/LexicalFingerprint.json`, has the §6.2 shape, is UTF-8 without BOM, and Get returns Ok with the same name |
| Storage | → Save invalid | `Invalid`; no file; `Persistence.Dirty` empty |
| Storage | → Get with a corrupt file, or a file over 1 MB | `Invalid` with a reason; no exception; one log line without content |
| Storage | → Remove with a file / without | true and the file gone / false and not dirty |
| Storage | → a bare (unwrapped) stored file | Ok |
| MarkDirty | `MarkDirtyCoverageTests` + 2 cases | Dirty exactly once with the title |
| `.stybld` | `StybldTests` → export then import with a fingerprint | The tree is identical (the existing comparer); Get returns Ok |
| `.stybld` | → import a zip whose fingerprint is tampered | Import succeeds; Get returns Invalid |
| WASM zip | `ZipStoryPersistenceTests` → save, drop MEMFS, reopen | The file is back, byte-identical |
| Prompt | `OrchestratorTests` → `WriteParagraph` without a fingerprint | The last user message equals today's (the existing tests pass unchanged) |
| Prompt | → with a fingerprint | The last user message contains the card after `</constraints>`. With KB notes too, the card comes before `<knowledge_base_notes>`. |
| Budget | → `TrimToFit` with a card and a tiny budget | The card is kept and the KB notes are dropped first, as today |
| Master story | → `CreateMasterStory` with a fingerprint file / an invalid one | `WritingStyleFingerprint` is the card / null |
| Chat | `StoryChatServiceTests` → with and without a fingerprint, with KB on and off | With one: the system prompt ends with `WritingStylePrompt` (after any KB addendum) and contains no card text; the last request message starts with the card. Without one: both are unchanged. |
| Chat | → two turns with a fingerprint | The second request's history holds the first user message **without** the card, and exactly one card is sent per request |
| Details load | (manual, WASM) edit a paragraph so that debounced saves fire while Details is open | The fingerprint is read once per mount (no repeated log lines) |
| Manual ([DE §5](Development-And-Testing.md#de-5-steps-that-need-a-person)) | Both apps: upload `valid-wrapped.json`, replace, remove; the link opens the tool (MAUI: system browser); a tampered file shows the Invalid card; Export Project, then Import into V1 and back, keeps the file | As in §13 |
| Manual (live model) | Same story and prompt, Generate with and without a strongly marked fingerprint (for example "second person, present tense, no adjectives") | With it, the paragraph follows the invariants. Recorded in [TD §7](Development-And-Testing.md#td-7-expected-ai-outcomes-live-tests-and-manual-checks), judged by a person. |

### SM 10. Test plan: story media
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
| Live (opt-in) | `LiveMediaTests` with `ASB_LIVE_MEDIA_GOOGLE_KEY`, `_OPENAI_KEY`, `_ELEVENLABS_KEY` ([Get an API key](User-Guide.md#get-an-api-key)) | One image, one sentence, one 3 s clip |
| Manual | V1 and V2 4.0 with a real package, under both extensions | Refused with a message |
| Manual | Desktop: a 10-chapter story, all three outputs; play in Windows Media Player | Plays, in sync |
| Manual | Media tab and editor at 1440, 900 and 400 px | Usable |

### MC 10. Test plan: create all media and the MCP server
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

### WM 9. Test plan: WebMCP and the shared agent limits
| Area | Test | Kind |
|---|---|---|
| Same list, same result | `AgentToolBridge` lists the catalog's tools with the same schemas and flags, and returns the same JSON as the MCP path | Unit (`AgentAccessTests`) |
| Groups | A group that is off is not listed, and is refused through the bridge and the MCP path | Unit |
| Confirmation | No window, declined, timed out and allowed, for a delete; declined and allowed for a paid call; an estimate never asks | Unit |
| Spending without asking (AS) | With `ConfirmPaid` off: the call runs with no question and one notice per call, with or without a window; `confirmWithUser` is in the estimate only then; a held, throwing or log-throwing notice never blocks; an open delete question doesn't delay it; estimate ids still apply; a verified model change gives no notice; paid descriptions tell the agent to ask; `UpdateAsync` keeps changes saved meanwhile | Unit (`AgentAccessTests`, `McpSettingsJsonTests`) |
| Spend toast and switch (AS M1–M5) | M1 switch warning; M2 paid call from an agent: no dialog, toast; M3 click the toast: asking is back on; M4 two browser tabs follow each other; M5 the same call twice gives two toasts | Manual, both apps; needs a person with an agent |
| Estimate ids | A paid tool without a fresh id only estimates, whatever the confirmation setting | Unit |
| Keys | No result or log line contains a key. The bridge runs the same tools as the MCP path, so the MC Keys test applies. | Unit |
| Unsupported browser | With no WebMCP API the state is `Unsupported` and no error is logged | Scripted browser |
| Settings | Settings saved by version 5.1 get the safe defaults | Unit (`McpSettingsJsonTests`) |
| Side-by-side stories | An agent's story opens beside the open one; a late save keeps every file; a newer copy from another tab never replaces the open story | Unit (`ZipStoryPersistenceTests`) |
| Browser | Below | Scripted browser |

**Browser check.** Test a published Release build, because trimming can break the tools in ways a Debug build doesn't show. Use a separate Chrome profile started with `--enable-features=WebMCPTesting,WebMCP` (Chrome 159.0.8154 needs both; `WebMCPTesting` alone leaves `document.modelContext` undefined), or the flag `chrome://flags/#enable-webmcp-testing`, and the `Fake` provider of a Debug build for the paid call, so nothing is charged. In the page, `document.modelContext.getTools()` lists the tools and `document.modelContext.executeTool(tool, input)` calls one; it returns the result as a JSON string.

| Checked on 21 December 2026 with Chrome 159 | Result |
|---|---|
| Release build: 109 tools listed; **Check from this page** works; still on after a reload | Pass |
| Read, edit, knowledge base and graph tools on a story that isn't open | Pass |
| An edit to the open story shows without a reload | Pass |
| Delete declined, then allowed; export, delete with backup, and import of the exported file | Pass |
| Debug build with the `Fake` provider: a paid call allowed; an unanswered question closes after 120 s | Pass |
| Unticking Delete leaves 97 tools; switching off leaves 0 | Pass |
| Chrome without the flag shows the unsupported message | Pass |
| Windows app: panel, check, groups, paid call declined, live refresh, delete allowed | Pass |
| Edge 159.0.4402 and Chrome 159 on 30 December 2026, Release build, scripted with Playwright and the same two flags: 0 tools while off, 109 when on, 97 without Delete; read, edit, and a declined delete; a paid call with no key saved is refused. `ai_write_section` with a real model (`claude-opus-5-6`): the request held the location's description and the details with no timeline, and left out a detail from another timeline (Q43). | Pass |
| Edge 159.0.4402 on 30 December 2026, the rest of this check, Release build: **Check from this page**; knowledge base and graph tools on a story that isn't open; an edit to the open story shows without a reload; delete allowed for a page, a section and a story; export, delete with backup, and import of the exported file; an unanswered question closes after 120 s; still on after a reload, and 0 tools when switched off; Edge without the flags shows the unsupported message and logs no error. The paid call was the real one above, not the `Fake` provider. | Pass |
| A real AI agent in a browser | Not done; needs a person with a WebMCP agent |
| AS M1–M5 on 24 December 2026, Debug build, scripted with Playwright and Chrome 159: switch warning (**Keep asking** / **Turn on**); with asking on, the dialog shows and **Don't allow** declines; with the switch on, the estimate carries `confirmWithUser`, no dialog, one toast per call (three identical calls, three toasts); a second tab follows; clicking a toast shows "Asking again", turns the switch off in both tabs, and the next paid call shows the dialog. The paid call was `settings_test_connection` with no key saved, so nothing was charged. | Pass |
| AS M1–M5 in the Windows app, and from a real agent | Not done; needs a person |

## Provider key help (KH)

### KH 10. Test plan

`ProviderKeyHelpTests.cs`:

| Test | Asserts |
|---|---|
| `Every_provider_has_a_topic_except_Fake` | Over all values of both enums: `Fake` gives null, every other value gives a topic |
| `Shared_providers_share_a_topic` | Google AI and OpenAI give the same topic from both enums |
| `Every_topic_has_a_guide_section` | `LoadSection(HeadingId)` isn't null or blank for all seven topics |
| `The_guide_links_to_the_same_page_as_the_app` | Each section contains `href="{PageUrl}"` when `PageUrl` isn't null |
| `Sections_never_leave_the_page` | No section contains `href="help` or `<img` |
| `Section_links_go_to_known_hosts` | Every `href` is `https` and its host is in the test's list: the hosts of `PageUrl`, plus `help.openai.com` and `learn.microsoft.com` |
| `Docs_have_no_outdated_key_pages` | The four files in §6.5 don't contain the two addresses the app used before KH. Find the repository root as `LoadGuide_EveryScreenshotIsShipped` does. |
| `Docs_link_to_the_key_pages` | README.md links to the Google AI, OpenAI and ElevenLabs pages; the video README links to ElevenLabs; Development-And-Testing.md links to `User-Guide.md#get-an-api-key` |

`HelpMarkdownTests.cs`:

| Test | Asserts |
|---|---|
| `RenderSection_ReturnsOnlyThatSection` | The §6.2 sample; no heading, nothing from the next section |
| `RenderSection_StopsAtAHigherHeading` | Stops at a level-2 heading; keeps level-4 content |
| `RenderSection_UnknownOrWrongLevel_ReturnsNull` | Null for a missing id and for a level-2 id |
| `Render_ExternalLinksOpenOutsideTheApp` | `target="_blank" rel="noopener noreferrer"` |

Manual checks, in the browser app and the Windows app. The Windows checks need a person ([DE §5](Development-And-Testing.md#de-5-steps-that-need-a-person)).

| # | Step | Expected |
|---|---|---|
| M1 | Pick each provider in turn and click its "?" | The right title and steps. Fake (DEBUG) has no "?". |
| M2 | Type part of a key, open and close the popup | The typed text is still there |
| M3 | With a chat key saved, then after **Replace**. Saving a chat key needs a real one, because the model is tested first. | The "?" is there both times |
| M4 | Click a link in the popup, and the same link on the Help page | New tab in the browser app, system browser in the Windows app. The app stays where it was. |
| M5 | Click each media row's "?" while the row shows No key, the key box, and Configured (any text can be saved as a media key) | Same steps as the chat provider for Google AI and OpenAI |
| M6 | Keyboard only: Tab to "?", Enter, Enter again, Tab to a link, Escape | The second Enter does nothing. Focus is visible, and returns to the "?" on closing (KH Q3). |
| M7 | 375 px wide window | The dialog fits, and the rows wrap without overlap |
| M8 | DataExchange with and without `ExchangeUrl` set. Browser: `wwwroot/appsettings.Development.json` sets it and `appsettings.json` leaves it empty. Windows: DEBUG builds set it and Release builds don't. | **Get a token** is shown only when it is set |
| M9 | Signed in to each provider, follow the steps | Button names and order match the provider's site |

Results:

| Where and when | Result |
|---|---|
| Browser app, Debug, 31 December 2026, scripted in the Claude app's browser and in Edge | M1, M2 and M4 to M8 pass. M3 passes with a made-up saved key, not a real one. The dark button opens the right page for OpenAI, Azure OpenAI, Anthropic and Google AI. |
| Windows app, Debug, 31 December 2026, scripted through its WebView | M1, M2, M3 (a real saved key) and M7 pass. M4 passes for a popup link (Ollama, opened in Edge). M5 passes in each row's current state only. M6 passes from the "?" on. M8 passes with the address set. |
| M8 in a Windows Release build | Not done |
| M9 | Not done; needs a person signed in to each provider |
| An AI agent's question opening over the popup | Not checked |
