# Show people where to get a provider key: plan (KH)

Part code **KH**. Tasks KH-T1 to KH-T5. Decisions KH-D1 to KH-D12. Open questions KH Q1 to KH Q4.
Builds on the Settings screen ([UI-Behavior-Spec.md §6](UI-Behavior-Spec.md#61-fields)), the media key panel ([SM](Decisions.md#story-media-sm)) and the Help page, which shows [User-Guide.md](User-Guide.md).
Read [AGENTS.md](../AGENTS.md) first; its hard rules apply, with the one change in KH-D1.

## 1. Summary

To use the app, a person needs a key from an outside company (or, for Ollama, a program on their own computer). Two things are missing:

| # | Feature | Today |
|---|---|---|
| 1 | Wherever the docs tell a person to get an outside key, link to the page where they get it | No doc links to a provider's key page |
| 2 | A **"?"** beside each place in the app that takes a key, opening a popup with the same information | Settings has one link button that disappears once a key is typed or saved. The media key rows have nothing. |

The approach is one text, used twice. The User Guide gets a section, **Get an API key**, with one short part per provider. The guide is already built into the app, so the popup shows that provider's part of the guide. Editing the guide changes both.

## 2. Goals and non-goals

| # | Goal |
|---|---|
| G1 | Every place in the docs listed in §6.5 that tells a person to get an outside key links to the provider's page, or to the guide's part for that provider |
| G2 | A "?" is beside every provider key field in Settings, in both apps, whether or not a key is saved |
| G3 | The popup and the User Guide can't say different things |
| G4 | Opening the popup never loses a key the user has typed but not saved |
| G5 | Tests catch a missing guide part, a key page link that differs between code and guide, and known outdated links |

| Non-goal | Reason |
|---|---|
| Creating accounts or keys for the user | They must do this on the provider's site |
| Checking at run time that a link still works | It would add a request to third parties; §7.3 covers moved pages |
| Prices, credit amounts and model names in the help | They change often. The text says whether payment is needed and links to the provider. |
| A "?" on fields that aren't about a provider key | Out of scope. The component can be reused later. |
| Links in every error message and toast | They already say to go to Settings, where the "?" is |
| Fixing [SEC-022](SecurityReview.md) (`window.open` without `noopener`) | It is a separate finding with its own fix. The new links aren't affected (§9). |

## 3. Decisions

| ID | Decision | Rejected alternative | Why |
|---|---|---|---|
| KH-D1 | Amend the hard rule: any doc may link to a provider's **public** sign-up, key, billing, download or help page. Private hosts, resource names, keys and personal data stay banned. | User-facing docs only; User Guide only | Feature 1 can't be done under the present rule ([AGENTS.md](../AGENTS.md), LF15), which says "never docs". Owner's choice. |
| KH-D2 | The text lives in `Docs/User-Guide.md`, and the popup renders the provider's part of it | Text in C# and again in the guide; or a popup that only links to Help | One text can't drift (G3). The guide is already embedded ([csproj](../AIStoryBuildersV2.Shared/AIStoryBuildersV2.Shared.csproj#L47)). Owner's choice. |
| KH-D3 | Keep the dark "Click here to get one" button and add the "?" | Replace the button; or make it open the popup | New users keep the one-click route and V1's wording (V2 Q9). The "?" is always there, including during **Replace**. Owner's choice. |
| KH-D4 | Cover seven topics: OpenAI, Azure OpenAI, Anthropic, Google AI, ElevenLabs, Blazor DataExchange, Ollama | Leave out Ollama and DataExchange | Every provider in the list gets an answer. Ollama explains the download and address. Owner's choice. |
| KH-D5 | Provider URLs used by code live in one class, `ProviderKeyHelp`. A test checks that the guide's part contains the same URL. | Read the URL out of the guide's first link | The dark button needs a URL without parsing Markdown, and a reordered link must not change it silently |
| KH-D6 | One `KeyHelpTopic` enum, mapped from both `LlmProvider` and `MediaProvider` | A parameter for each enum | Google AI and OpenAI are in both enums and need the same help |
| KH-D7 | Use a Radzen dialog | Tooltip or `RadzenPopup` | The app uses dialogs everywhere and has no tooltip or popup today. A dialog holds steps and links, works by keyboard and touch, and closes with Escape. |
| KH-D8 | Links open in a new tab (Windows: the system browser). The guide's provider parts contain no in-page links. | Allow "see also" links to other guide sections | An in-page link becomes `help#…` ([HelpMarkdown.cs](../AIStoryBuildersV2.Shared/Markdown/HelpMarkdown.cs#L90)). In the popup it would leave Settings and lose an unsaved key (G4). |
| KH-D9 | The DataExchange link comes from `DataExchangeOptions.TokensUrl` and is added below the guide text. No link when it is null. | A fixed URL | The address differs per installation (D34), and it isn't a public key page under KH-D1 |
| KH-D10 | The "?" is a sibling of the `<label>`, not inside it | Put it in the label | A button inside a label muddles clicks and what screen readers announce |
| KH-D11 | Update the outdated Anthropic and Google addresses | Leave them, since they still redirect | Anthropic's old address redirects twice today; redirects can end. See §6.1. |
| KH-D12 | Testable logic goes in plain C# classes, not in `.razor` files | Add bUnit | The test project never renders components. Adding a framework for one button isn't worth it. |

## 4. Current state

### 4.1 App

| What | Where | Notes |
|---|---|---|
| Chat key field | [LlmSettingsForm.razor](../AIStoryBuildersV2.Shared/Components/Settings/LlmSettingsForm.razor#L26) | Shown when `LlmDefaults.RequiresKey(provider)`. Three states: received from DataExchange, configured, entry. |
| Endpoint field | [LlmSettingsForm.razor](../AIStoryBuildersV2.Shared/Components/Settings/LlmSettingsForm.razor#L74) | Azure OpenAI, Ollama and DataExchange. Ollama has no key field, only this one. |
| Dark button | [`ShowGetKey`](../AIStoryBuildersV2.Shared/Components/Settings/LlmSettingsForm.razor#L269) | Hidden once a key is typed or saved, during **Replace**, and always for DataExchange |
| Key page addresses | [`ConsoleUrl`](../AIStoryBuildersV2.Shared/Components/Settings/LlmSettingsForm.razor#L280) | Private to the component. The `_` case returns the Google address for every other provider. |
| Opening the page | [`OpenConsoleAsync`](../AIStoryBuildersV2.Shared/Components/Settings/LlmSettingsForm.razor#L539) → [`BrowserInterop.OpenUrlAsync`](../AIStoryBuildersV2.Shared/Services/BrowserInterop.cs#L82) | JavaScript `open` |
| "Get a token" | [LlmSettingsForm.razor](../AIStoryBuildersV2.Shared/Components/Settings/LlmSettingsForm.razor#L124) | DataExchange only, when [`TokensUrl`](../AIStoryBuildersV2.Shared/Llm/DataExchangeOptions.cs#L37) isn't null |
| Media key rows | [MediaSettingsPanel.razor](../AIStoryBuildersV2.Shared/Components/Settings/MediaSettingsPanel.razor#L12) | One `.asb-mk` row per provider. No link to any key page. |
| Second use of the form | [ConnectDataExchange.razor](../AIStoryBuildersV2.Shared/Pages/ConnectDataExchange.razor) | Embeds `LlmSettingsForm`, so it gets the "?" too, and may hold an unsaved key |
| Provider lists | [`LlmDefaults`](../AIStoryBuildersV2.Shared/Llm/ChatClientFactory.cs#L18), [`MediaCatalog`](../AIStoryBuildersV2.Shared/Media/Settings/MediaCatalog.cs#L4) | Both add `Fake` in DEBUG builds only |
| Dialog options | [`DialogExtensions.Options`](../AIStoryBuildersV2.Shared/Components/Common/DialogExtensions.cs#L13) | Private; closes on Escape, shows a close button |
| Icon button style | [`.asb-icon-btn`](../AIStoryBuildersV2.Shared/wwwroot/app.css#L111) | 34 px, for `RadzenButton` |
| Field label style | [`.asb-field > label`](../AIStoryBuildersV2.Shared/wwwroot/app.css#L142) | Direct child only, so a wrapped label loses its style |

### 4.2 Help page and tests

| What | Where | Notes |
|---|---|---|
| Guide in the app | [`HelpMarkdown.LoadGuide`](../AIStoryBuildersV2.Shared/Markdown/HelpMarkdown.cs#L32) | Reads the embedded guide. It can't return a single section today. |
| External links | [`LinkRenderer`](../AIStoryBuildersV2.Shared/Markdown/HelpMarkdown.cs#L72) | `http`, `https` and `mailto` become `target="_blank" rel="noopener noreferrer"`. Raw HTML is disabled. |
| Bare addresses | [`Render`](../AIStoryBuildersV2.Shared/Markdown/HelpMarkdown.cs#L40) | The autolink renderer is removed, so write `[text](url)`, never a bare address |
| Guide style | [`.asb-help-doc`](../AIStoryBuildersV2.Shared/wwwroot/app.css#L441) | Has its own border and padding |
| Help tests | [HelpMarkdownTests.cs](../AIStoryBuildersV2.Tests/HelpMarkdownTests.cs) | In-page links must have targets. No test covers external links. |
| External links on Windows | [LF14](Decisions.md#lexical-fingerprint-lf) | A `target="_blank"` link opens the system browser; the owner checked this on 2026-11-15 for the fingerprint link |

### 4.3 What the app asks of a key

| Provider | Fact | Proof | What the help must say |
|---|---|---|---|
| Anthropic | The app sends no workspace header | [AnthropicChatClient.cs](../AIStoryBuildersV2.Shared/Llm/AnthropicChatClient.cs#L41) | Choose one workspace as the key's scope, not the whole organization. Anthropic's docs say an organization key needs a workspace header, so it should fail here **(assumed; not tried)**. |
| ElevenLabs | Calls `v1/text-to-speech`, `v2/voices` and, on Windows, `v1/lipsync` | [ElevenLabsSpeechClient.cs](../AIStoryBuildersV2.Shared/Media/Clients/ElevenLabsSpeechClient.cs#L20), [ElevenLabsLipSyncClient.cs](../AIStoryBuildersV2.Shared/Media/Clients/ElevenLabsLipSyncClient.cs#L18) | Allow Text to Speech and read access to Voices. The name of the lip sync permission is unknown (KH Q1). |
| OpenAI | Rejects a key that doesn't start with `sk-` | [`KeyError`](../AIStoryBuildersV2.Shared/Components/Settings/LlmSettingsForm.razor#L289) | Copy the whole key |
| Azure OpenAI | Needs a key, an endpoint and a deployment name | [LlmSettingsForm.razor](../AIStoryBuildersV2.Shared/Components/Settings/LlmSettingsForm.razor#L243) | Where to find all three |

## 5. Design

```mermaid
flowchart LR
  subgraph Docs
    UG["User-Guide.md<br/>Get an API key (NEW)"]
    OD["README and<br/>developer docs"]
  end
  subgraph Shared
    HM["HelpMarkdown<br/>LoadSection (NEW)"]
    PKH["ProviderKeyHelp (NEW)<br/>topics and addresses"]
    DXO["DataExchangeOptions<br/>TokensUrl"]
  end
  subgraph Settings
    LSF["LlmSettingsForm"]
    MSP["MediaSettingsPanel"]
    KHB["KeyHelpButton (NEW)"]
    KHD["KeyHelpDialog (NEW)"]
  end
  UG -- "embedded at build" --> HM
  OD -- "link to" --> UG
  LSF --> KHB
  MSP --> KHB
  LSF -- "dark button address" --> PKH
  KHB --> PKH
  KHB --> HM
  KHB --> DXO
  KHB -- "opens" --> KHD
```

| Piece | Responsibility |
|---|---|
| `ProviderKeyHelp` | Maps a provider to a topic, and a topic to its title, guide heading id and key page address |
| `HelpMarkdown.LoadSection` | Returns the HTML of one level-3 section of the guide, without its heading |
| `KeyHelpButton` | The "?" button. Renders nothing when there is no topic (`Fake`). Loads the section and opens the dialog. |
| `KeyHelpDialog` | Shows the section, an optional extra link, and **Close** |

Where the "?" goes:

| Place | Position | Shown |
|---|---|---|
| Chat key | On the label row, right after "API Key:" | In all three key states |
| Ollama | On the label row, right after "Endpoint" | When the provider is Ollama. Azure OpenAI and DataExchange have it on the key row, and one is enough. |
| Media keys | In each provider row, inside `.asb-mk-n`, directly after `<b>` ([line 16](../AIStoryBuildersV2.Shared/Components/Settings/MediaSettingsPanel.razor#L16)). After the span it would be pushed to the far side. | In every state except `Fake` |

## 6. Contracts

### 6.1 `ProviderKeyHelp` (new, `AIStoryBuildersV2.Shared/Settings/ProviderKeyHelp.cs`)

```csharp
namespace AIStoryBuildersV2.Shared.Settings;

public enum KeyHelpTopic { OpenAI, AzureOpenAI, Anthropic, GoogleAI, ElevenLabs, DataExchange, Ollama }

/// <param name="Title">The dialog's title.</param>
/// <param name="HeadingId">The id of the level-3 heading in Docs/User-Guide.md.</param>
/// <param name="PageUrl">The provider's public page; null for DataExchange (D34).</param>
public sealed record KeyHelpEntry(KeyHelpTopic Topic, string Title, string HeadingId, string? PageUrl);

public static class ProviderKeyHelp
{
    public static KeyHelpTopic? TopicFor(LlmProvider provider);     // null for Fake
    public static KeyHelpTopic? TopicFor(MediaProvider provider);   // null for Fake
    public static KeyHelpEntry Get(KeyHelpTopic topic);
}
```

| Topic | Title | HeadingId | PageUrl |
|---|---|---|---|
| `OpenAI` | Get an OpenAI API key | `openai-key` | `https://platform.openai.com/api-keys` |
| `AzureOpenAI` | Get an Azure OpenAI key and endpoint | `azure-openai-key` | `https://portal.azure.com/` |
| `Anthropic` | Get an Anthropic API key | `anthropic-key` | `https://platform.claude.com/keys/api-keys` |
| `GoogleAI` | Get a Google AI API key | `google-ai-key` | `https://aistudio.google.com/apikey` |
| `ElevenLabs` | Get an ElevenLabs API key | `elevenlabs-key` | `https://elevenlabs.io/app/developers/api-keys` |
| `DataExchange` | Get a Blazor DataExchange token | `blazor-dataexchange-token` | null |
| `Ollama` | Set up Ollama | `ollama-setup` | `https://ollama.com/download` |

Addresses checked 2026-12-31 without signing in:

| Address | Result |
|---|---|
| OpenAI, Anthropic, ElevenLabs, Ollama | Open with no redirect |
| Google AI | Goes to Google sign-in, then back to the key page |
| Azure portal | Refused the script (403). Check it in a browser during KH-T5. |
| `console.anthropic.com/settings/keys` (in the app today) | Redirects to the new address |
| `aistudio.google.com/app/apikey` (in the app today) | Still works; Google's docs link to `/apikey` |

### 6.2 `HelpMarkdown` (two new methods)

```csharp
/// <summary>The HTML under one level-3 heading of the guide, without the heading, or null when there is no such heading.</summary>
public static string? LoadSection(string headingId);

/// <summary>As LoadSection, for any Markdown. Used by tests.</summary>
public static string? RenderSection(string markdown, string headingId, string pagePath = "help");
```

| Rule | Detail |
|---|---|
| Start | The level-3 heading whose generated id equals `headingId` (ordinal) |
| Finish | The next heading of level 3 or higher rank (levels 1 to 3), or the end of the document |
| Parsing | Parse the **whole** document, then render only the section's blocks, so ids and link references match the Help page |
| Rendering | Use the same pipeline and renderers as `Render`. Move the renderer setup into one private helper that both use. |
| Not found, or wrong level | `null`, no exception |
| Guide missing from the build | `LoadSection` throws, as [`LoadGuide`](../AIStoryBuildersV2.Shared/Markdown/HelpMarkdown.cs#L32) does. `KeyHelpButton` catches any exception, writes one line to `LogService`, and passes `Html = null`. |

Sample:

```csharp
HelpMarkdown.RenderSection("### A key\n\n1. Open the [key page](https://example.com/k).\n\n### B key\n\nText", "a-key")
// <ol>
// <li>Open the <a href="https://example.com/k" target="_blank" rel="noopener noreferrer">key page</a>.</li>
// </ol>
```

### 6.3 Components (new, `AIStoryBuildersV2.Shared/Components/Settings/`)

```csharp
// KeyHelpButton.razor
[Parameter, EditorRequired] public KeyHelpTopic? Topic { get; set; }   // null: renders nothing

// KeyHelpDialog.razor
[Parameter] public string? Html { get; set; }        // null: shows the fallback text
[Parameter] public string? LinkUrl { get; set; }     // null: no extra link
[Parameter] public string LinkText { get; set; } = "";
```

```csharp
// DialogExtensions.cs
public static Task ShowKeyHelpAsync(this DialogService dialogs, string title, string? html, string? linkUrl, string linkText);
```

| Item | Value |
|---|---|
| Button | `RadzenButton`, `Icon="help_outline"`, `ButtonStyle.Light`, `class="asb-icon-btn asb-key-help-btn"` |
| Button `aria-label` and `title` | "Help: {Title}", for example "Help: Get an Anthropic API key" |
| Dialog title | `KeyHelpEntry.Title` |
| Dialog options | The existing `Options("min(560px, 94vw)")`, then set `AutoFocusFirstElement = false` on the result. Otherwise Radzen focuses the first link, so a second Enter would open the provider's site. |
| First focus | The dialog body `<div>` has `tabindex="-1"`, and `KeyHelpDialog` calls `FocusAsync()` on it after its first render, so a screen reader starts with the text |
| Body | `(MarkupString)Html` in `<div class="asb-help-doc asb-key-help">` |
| Extra link, DataExchange | When `DataExchangeOptions.TokensUrl` isn't null: `RadzenLink`, "Get a token", `target="_blank" rel="noopener noreferrer"`, icon `open_in_new` |
| Extra link, others | Only when `Html` is null and `PageUrl` isn't: "Open the provider's page" |
| Fallback text | "This help couldn't be loaded. You can also find it under Help, in Get an API key." |
| Footer | **Close** (`ButtonStyle.Light`), in `.asb-dialog-actions` |

### 6.4 Styles (`wwwroot/app.css`)

| Selector | Purpose |
|---|---|
| `.asb-field-head` | Row that holds the label and the "?" (flex, centered, 6 px gap) |
| `.asb-field > label, .asb-field-head > label` | Extends the current label rule to the wrapped label |
| `.asb-icon-btn.asb-key-help-btn.rz-button` | Smaller (26 px), no border; keeps the visible focus outline |
| `.asb-help-doc.asb-key-help` | Removes the border, padding and background of `.asb-help-doc` inside the dialog. Keep both classes in the selector: a later media query sets `.asb-help-doc` padding again on narrow windows. |

Use the `--asb-*` tokens only.

### 6.5 Docs that get links

| File | Place | Change |
|---|---|---|
| [User-Guide.md](User-Guide.md#L18) | "Before you start": AI provider, Azure OpenAI, Ollama and media rows | Link each company's name to its page. Azure and DataExchange link to their part of the new section. |
| [User-Guide.md](User-Guide.md#L51) | New `## Get an API key` just before `## 1. Connect an AI provider` | Text in §6.6 |
| [User-Guide.md](User-Guide.md#L62) | Section 1, step 3 | Mention the "?" and link to the new section |
| [User-Guide.md](User-Guide.md#L82) | Connect with Blazor DataExchange | Link to its part |
| [User-Guide.md](User-Guide.md#L406) | Section 13, "Turn it on" | Link the three providers and mention the "?" |
| [User-Guide.md](User-Guide.md#L676) | Troubleshooting, the Fix column of lines 676, 681, 687 and 688 (invalid prefix, rejected, "Add an API key in Settings", authentication failed) | Link to the new section |
| [README.md](../README.md) | "All of it is optional and uses your own key…" and the Blazor DataExchange section | Link Google AI, OpenAI and ElevenLabs; link to the guide's new section |
| [Development-And-Testing.md](Development-And-Testing.md#de-6-environment-variables-opt-in-live-tests) | DE §6 (`ASB_LIVE_KEY`), the DE §5 rows that need real keys (T5/T6/T7b/T16, B4, T21h, T21v), and the SM §10 "Live (opt-in)" row (`ASB_LIVE_MEDIA_*`) | Link to the guide's new section |
| [tools/QuickStartVideo/README.md](../tools/QuickStartVideo/README.md) | The narration step's `ApiKey` | Link to the ElevenLabs key page |

Text that only says how keys are stored or sent isn't changed.

### 6.6 The new guide section

Use this text. It follows each provider's own docs as read on 2026-12-31. Steps on signed-in pages weren't seen; KH-T5 checks them.

```markdown
## Get an API key

An API key lets the app use an AI company's service on your account, and that company charges you directly.
A key works like a password: don't share it, and set a spending limit if the company offers one.
In the app, click **?** beside a key to see the same steps.

### OpenAI key

1. Open the [OpenAI API keys page](https://platform.openai.com/api-keys) and sign in, or create an account.
2. Click **Create new secret key** and leave the permissions on **All**.
3. Copy the key now. It starts with `sk-` and is shown only once.
4. Add credit under **Billing**. A ChatGPT subscription doesn't pay for API use.

For pictures, OpenAI may first ask you to [verify your organization](https://help.openai.com/en/articles/10910291-api-organization-verification).

### Azure OpenAI key

You need an Azure subscription, and three things from it: a key, an endpoint and a deployment name.

1. Open the [Azure portal](https://portal.azure.com/) and create an **Azure OpenAI** resource.
   Microsoft's [step-by-step guide](https://learn.microsoft.com/azure/foundry-classic/openai/how-to/create-resource) shows how.
2. Deploy a model and note its **deployment name**. The app asks for that name, not the model's.
3. In the resource, open **Resource Management**, then **Keys and Endpoint**.
4. Copy **KEY 1** or **KEY 2**, and the **Endpoint**, which looks like `https://<resource>.openai.azure.com/`.

### Anthropic key

1. Open the [Anthropic API keys page](https://platform.claude.com/keys/api-keys) and sign in, or create an account.
2. Click **Create key** and give it a name.
3. For its scope, choose one workspace, not the whole organization.
4. Copy the key now. It is shown only once.
5. Buy credits on the [billing page](https://platform.claude.com/spending/billing). The key doesn't work without them.

### Google AI key

1. Open the [Google AI Studio API keys page](https://aistudio.google.com/apikey), sign in with a Google account and accept the terms.
2. Copy the key that is already there, or click **Create API key**.
3. For pictures and motion clips, [set up billing](https://aistudio.google.com/docs/billing). The free tier doesn't include them.

A new key can take a minute to start working. If an older key is refused, create a new one.

### ElevenLabs key

1. Open the [ElevenLabs API keys page](https://elevenlabs.io/app/developers/api-keys) and sign in, or create an account.
2. Create a key. New keys are restricted, so allow **Text to Speech** and read access to **Voices**.
3. Copy the key now. It is shown only once.

### Blazor DataExchange token

One token works with OpenAI, Anthropic and Google models, paid from prepaid credits.

1. Sign in to Blazor DataExchange and buy credits.
2. In the browser version, click **Use in AIStoryBuilders** there. It sets up everything for you.
3. Otherwise, open the exchange's token list, create a token and copy it. It starts with `dx_`.

If the app doesn't show **Get a token**, ask whoever runs your exchange for its address.

### Ollama setup

Ollama runs AI models on your own computer. It needs no key and costs nothing to use.

1. [Download Ollama](https://ollama.com/download), install it and start it.
2. Download a model that can call tools.
3. In the app, enter Ollama's address. On the same computer it is `http://localhost:11434/`.

For the browser version, also set `OLLAMA_ORIGINS` to the app's address on the computer that runs Ollama.
```

Rules for this section, enforced by tests: the headings keep these exact names; external links only, no in-page links (KH-D8); no images.

### 6.7 Hard rule text (KH-D1)

| File | New text |
|---|---|
| [AGENTS.md](../AGENTS.md#L64) | "Never put API keys, passwords, real hostnames or personal data in code, tests, logs, docs or commits. Exceptions: code may hold public, user-clicked links and public AI-provider endpoints (for example `LexicalFingerprintDefaults.ToolUrl`); docs may link to a provider's public sign-up, key, billing, download and help pages (KH-D1). Private hosts and resource names stay placeholders." Refs: §9, LF15, KH-D1. |
| [Decisions.md LF15](Decisions.md#lexical-fingerprint-lf) | Append: "KH-D1 later allowed links to providers' public pages in docs." |
| [Architecture.md, line 617](Architecture.md#L617) | Append the same sentence |
| [Architecture.md, line 907](Architecture.md#L907) | "Docs name API hosts by placeholder; links to providers' public pages are allowed (KH-D1)." |

There are no new settings, stored data or command-line parameters.

## 7. Flows

### 7.1 Opening the popup

```mermaid
flowchart TD
  C["User clicks the ? button"] --> E["ProviderKeyHelp.Get(topic)"]
  E --> L["HelpMarkdown.LoadSection"]
  L -- "found" --> H["Dialog shows the guide's steps"]
  L -- "null or throws" --> F["Dialog shows the fallback text"]
  F --> P{"PageUrl set?"}
  P -- yes --> PL["Add: Open the provider's page"]
  P -- no --> T
  H --> T{"DataExchange with TokensUrl?"}
  T -- yes --> TL["Add: Get a token"]
  T -- no --> X["User reads, then closes with Close, X or Escape"]
  PL --> X
  TL --> X
  X --> K["Settings unchanged, typed key still there"]
```

### 7.2 Getting a key

```mermaid
sequenceDiagram
  autonumber
  participant U as User
  participant S as Settings
  participant D as Help dialog
  participant P as Provider site
  U->>S: picks a provider, clicks ?
  S->>D: opens with that provider's steps
  U->>D: clicks the key page link
  D->>P: opens a new tab or the system browser
  alt page opens
    P-->>U: signs in, creates and copies a key
    U->>D: closes the dialog
    U->>S: pastes the key, clicks Save
    S-->>U: tests the model, as today
  else page is blocked, moved or down
    P-->>U: error in the other tab
    U->>S: app is unchanged and the dialog is still open
  end
```

### 7.3 A provider moves its key page

```mermaid
flowchart TD
  A["Someone reports a dead link"] --> B["Change the address in ProviderKeyHelp"]
  B --> C["Run the tests"]
  C --> D["Test fails: guide has the old address"]
  D --> E["Change User-Guide.md"]
  E --> F["Add the old address to the test's outdated list"]
  F --> G["Test fails for any other doc that still has it"]
  G --> H["Fix those docs, tests pass, release"]
```

The installed app keeps the old link until the user updates.

## 8. File-by-file changes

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

## 9. Security and privacy

| Concern | Handling |
|---|---|
| A fake or changed link leads to a site that steals keys | Addresses are constants or guide text, reviewed in Git, and never come from settings, stories or AI. A test allows only `https` links to a fixed list of hosts in the new section. |
| DataExchange's link comes from configuration | As today. `TokensUrl` accepts only `http` and `https`. |
| The opened page controls the app's tab | Dialog links use `rel="noopener noreferrer"`. The dark button still uses `window.open` without it ([SEC-022](SecurityReview.md), open, Low). |
| HTML injection through `MarkupString` | The only input is the embedded guide. Raw HTML is disabled, and the link renderer allows only safe schemes. |
| Key exposure | The button and dialog never receive the key. Nothing is logged. |
| Privacy | The app makes no new requests. The provider's site is contacted only when the user clicks. |
| Hostnames in docs | Only public provider pages (KH-D1). This plan holds those addresses for the same reason. Azure resources and gateways stay placeholders. |

## 10. Test plan

`ProviderKeyHelpTests.cs`:

| Test | Asserts |
|---|---|
| `Every_provider_has_a_topic_except_Fake` | Over all values of both enums: `Fake` gives null, every other value gives a topic |
| `Shared_providers_share_a_topic` | Google AI and OpenAI give the same topic from both enums |
| `Every_topic_has_a_guide_section` | `LoadSection(HeadingId)` isn't null or blank for all seven topics |
| `The_guide_links_to_the_same_page_as_the_app` | Each section contains `href="{PageUrl}"` when `PageUrl` isn't null |
| `Sections_never_leave_the_page` | No section contains `href="help` or `<img` |
| `Section_links_go_to_known_hosts` | Every `href` is `https` and its host is in the test's list: the hosts of `PageUrl`, plus `help.openai.com` and `learn.microsoft.com` |
| `Docs_have_no_outdated_key_pages` | The four files in §6.5 don't contain `console.anthropic.com` or `aistudio.google.com/app/apikey`. Find the repository root as `LoadGuide_EveryScreenshotIsShipped` does. |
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

## 11. Risks and mitigations

| Risk | Likelihood | Mitigation |
|---|---|---|
| A provider moves or redesigns its key page | High over time | One constant per provider, tests that find every copy, and steps that use few button names (§7.3) |
| Renaming a guide heading breaks a popup | Medium | `Every_topic_has_a_guide_section` fails; the fallback text still helps |
| The `RenderSection` refactor changes the Help page | Low | Existing Help tests, plus comparing the page's HTML before and after |
| Focus doesn't return to the "?" after closing | Low: Radzen 12.1.9's own script remembers the focused element when a dialog opens and restores it on close (read in the package source, not tried here) | M6, KH Q3 |
| An AI agent's question opens over the popup | Low | Both use `DialogService`. Radzen is expected to stack them **(assumed)**; check once in the browser app during KH-T4. |
| The label row looks different from other fields | Low | §6.4 extends the same label rule |
| A key with too few ElevenLabs permissions fails later | Medium | The steps name the permissions. **Check** only lists voices ([MediaSettingsService.cs](../AIStoryBuildersV2.Shared/Media/Settings/MediaSettingsService.cs#L86)), so a key without Text to Speech passes and fails at the first recording. |

## 12. Implementation tasks

Each task is one PR. Run the three commands in [AGENTS.md](../AGENTS.md) before ticking.

- [x] **KH-T1 Rule and records.** The §6.7 edits; the KH parts in Decisions.md and Implementation-Tasks.md; the KH row and infographic in Docs/README.md. *Done when:* no doc still says provider links are never allowed in docs, and every KH ID can be found from Docs/README.md.
- [x] **KH-T2 Guide and doc links.** The new guide section (§6.6) and every row of §6.5, leaving out only the mentions of the "?", which KH-T4 adds. *Done when:* existing Help tests pass, and the Help page lists **Get an API key** and its links open.
- [x] **KH-T3 Shared logic.** `ProviderKeyHelp`, `LoadSection`, `RenderSection`, the switch of `ConsoleUrl` to `ProviderKeyHelp`, every unit test in §10, the §6.1 and §6.2 contracts in Contracts.md, and the §10 test plan in Development-And-Testing.md. *Done when:* all tests pass, and the dark button opens the §6.1 address for all four providers.
- [x] **KH-T4 The "?" and its popup.** Both components, `ShowKeyHelpAsync`, the styles, the two settings panels, the guide's mentions of the "?", the UI-Behavior-Spec, Contracts (§6.3), DESIGN and Architecture V2 §5.6 edits, and a DE §5 row for KH-T5. *Done when:* M1, M2 and M5 to M8 pass in the browser app.
- [ ] **KH-T5 Checks by a person, and screenshots.** M1 to M8 in the Windows app, M3 and M4 also in the browser app, M9 for each provider; correct any step that differs; retake the four screenshots with no key or account name visible. *Done when:* the results are recorded in Development-And-Testing.md, screenshots 01, 03 and 04 show the "?", and 64 lists **Get an API key**. Leave it unticked, with the reason, for any provider nobody could sign in to. **Still open (31 December 2026):** M3 with a real key in the browser app, M8 in a Windows Release build, and M9, which needs someone signed in to each provider. The rest is done; results are in [KH §10](Development-And-Testing.md#kh-10-test-plan).

## 13. Acceptance criteria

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

## 14. Open questions

| # | Question | Default if unanswered |
|---|---|---|
| KH Q1 | Which ElevenLabs permission does lip sync need? Its public docs weren't conclusive. | Leave it out of the steps. If M9 finds the name, add it as "for lip sync in the Windows app". |
| KH Q2 | Should SEC-022 be fixed in the same release? The fix is one line, but the Windows app must be checked again. | No: keep it separate |
| KH Q3 | Radzen should return focus to the "?" when the dialog closes. If M6 shows it doesn't, should the button do it? | Yes: focus the button after the dialog closes, in KH-T4. Add no code for it otherwise. |
| KH Q4 | Should the Quick Start video be recorded again to show the "?"? | No |
