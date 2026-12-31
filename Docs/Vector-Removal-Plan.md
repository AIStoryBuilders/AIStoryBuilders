# Remove the embedding vectors: plan (VR)

Part code **VR**. Tasks VR-T1 to VR-T9 (this repo), PRO-T1 and PRO-T2 (AIStoryBuildersPro), WLD-T1 (AIStoryBuildersWorlds). Decisions VR-D1 to VR-D14. Open questions VR Q1 to VR Q6.
Read [AGENTS.md](../AGENTS.md) first; its hard rules apply, except where [§3](#3-decisions) changes one.

Links into the other two repositories are relative and work only when they are checked out as siblings of this repo (`../AIStoryBuildersPro`, `../AIStoryBuildersWorlds`).

## 1. Summary

**Question 1: do we need the code that creates vectors for Retrieval Augmented Generation (RAG)? Can we just use the knowledge graph?**

We don't need the vectors, but the graph as it is today can't replace them alone.

| Fact | Evidence |
|---|---|
| Stored vectors have **one** use: picking up to 10 passages from earlier chapters for the "write this section" AI prompt | [`GetRelatedParagraphs`](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.MasterStory.cs#L101) |
| Character, location and chapter vectors are written and never used | The reader discards or ignores them ([StoryFolderReader.cs](../AIStoryBuildersV2.StoryFiles/Stories/StoryFolderReader.cs#L117)) |
| Story Chat, the graph tools and knowledge base search use no vectors | [StoryChatService.cs](../AIStoryBuildersV2.Shared/StoryChat/StoryChatService.cs), [`SearchAsync`](../AIStoryBuildersV2.Shared/Knowledge/KnowledgeGraphService.cs#L136) scores matching words |
| The graph is **already** in that prompt, as a timeline summary, but it holds no prose | [`BuildTimelineSummaryAsync`](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.MasterStory.cs#L78), [TimelineSummaryGenerator.cs](../AIStoryBuildersV2.Shared/StoryGraph/TimelineSummaryGenerator.cs#L56) |
| The passages picked by vectors are the **only** way prose from earlier chapters reaches the prompt | [ParagraphAiHelper.cs](../AIStoryBuildersV2.Shared/Stories/ParagraphAiHelper.cs#L25) sends previous paragraphs of the current chapter only |
| No graph query ranks passages by relevance | [GraphQueryService.cs](../AIStoryBuildersV2.Shared/StoryGraph/GraphQueryService.cs) |

So this plan replaces the vector ranking with a small scorer that uses **the facts the graph is built from** (characters, location, timeline, chapter order) **plus matching words**. It compares the two on real stories, and only then deletes the vector code.

**Question 2: how does that affect Pro and Worlds?**

| Product | Breaks? | Why | Work |
|---|---|---|---|
| **AIStoryBuildersPro** | No, if V2 writes an **empty** field and not `[]` | Pro never searches with vectors. It strips them on import and makes its own only for `.stybld` export. | Optional: accept `[]` (PRO-T1), then stop making vectors (PRO-T2) |
| **AIStoryBuildersWorlds** | No | Worlds reuses a file's vector if there is one and otherwise [makes its own](../../AIStoryBuildersWorlds/src/Worlds.Core/Services/ImportService.cs#L45). Reader chat needs them, so **Worlds keeps its embedder**. | Tests and a missing-model warning (WLD-T1) |

What we gain in V2:

| Gain | Size or effect |
|---|---|
| Windows app | About 105 MB less, uncompressed: model 90,893,304 bytes, vocab 262,030, `onnxruntime.dll` 14,203,936 |
| Browser app | About 36 MB of lazily loaded files gone (model 22,972,370 bytes, ONNX runtime 12,666,427, and small files) |
| Story files | 4–5 KB less per section, chapter, character detail and location detail, which matters for the browser's storage quota |
| A data-loss bug disappears | If the model fails to load, [`UpdateParagraph`](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Edit.cs#L350) logs the error and never writes the file, so the user's edit is lost |
| Half-done timeline renames disappear | The same kind of failure can stop a rename part way ([Entities.cs](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Entities.cs#L103)) |
| Speed | Saves, renames and imports no longer run a model |

What we lose: passages that are related only by theme or paraphrase, with no shared character, place, timeline or word. The comparison in VR-T2 measures how much that matters.

## 2. Goals and non-goals

| # | Goal |
|---|---|
| G1 | The section-writing prompt still gets up to 10 relevant passages from earlier chapters, without a model |
| G2 | V2 creates and reads no vectors, and ships no embedding model or ONNX runtime |
| G3 | Vectors are deleted only after a person has compared old and new picks on real stories |
| G4 | Every existing story opens unchanged. Files V2 writes open in V1, Pro and Worlds. |
| G5 | Pro stops making vectors that nothing reads, after V2 has stopped reading them |

| Non-goal | Why |
|---|---|
| Removing vectors from Worlds | Reader chat, games and fan fiction rank with them ([ChatService.cs](../../AIStoryBuildersWorlds/src/Worlds.Core/Services/ChatService.cs#L22)); the owner chose to keep them |
| New node or edge types in the story graph | A golden test compares `graph.json` exactly ([GraphTests.cs](../AIStoryBuildersV2.Tests/GraphTests.cs#L22)), and V1 reads the same file |
| A manuscript search tool for Story Chat or MCP | Useful, but a separate feature (VR Q3) |
| Rewriting git history to drop the model files | The clone stays large; it can be done separately |
| Changing the `.stybld` version | Pro and Worlds both have version gates ([§6.4](#64-story-file-format)) |

## 3. Decisions

Owner = chosen by the owner when this plan was written. Planner = chosen by the author of this plan.

| ID | Decision | Rejected alternative | Why | By |
|---|---|---|---|---|
| VR-D1 | Rank earlier sections by shared characters, location, timeline, nearness **and matching words** | Graph facts only | Sections with the same cast and place would tie, and a prompt such as "the necklace he lost" would match nothing | Owner |
| VR-D2 | Same as VR-D1 | Send no passages; or let the model fetch them with tools | No passages removes all earlier prose. Tool calls add cost and delay to every Generate and need a model with tool support. | Owner |
| VR-D3 | Build the new picker beside the old one, compare, then delete ([§6.3](#63-the-comparison-vr-t2)) | Delete at once; or keep both behind a setting | No test today measures the quality of the picks. A setting would keep the model in the download. | Owner |
| VR-D4 | A file's vector is **blanked when V2 next writes that file**. Re-load Story blanks the rest. | Blank everything on open; or keep a vector while the text is unchanged | Opening a story must not rewrite it. Keeping vectors leaves mixed files for good. | Owner |
| VR-D5 | Order across repos: V2 first, then Pro. Worlds keeps its embedder. | V2 only; or all three | A released V2 that still ranks with vectors would find nothing in Pro exports that have none | Owner |
| VR-D6 | "Blank" means an **empty field with its `\|` kept** | `[]`; dropping the field; 384 zeros | `[]` ends up in Pro's text ([§4.3](#43-pro)) and makes V1's similarity loop throw ([V1F §5](File-Formats.md#v1f-5-vector-serialization)). A dropped field makes V1 skip the rest of the chapter. Zeros count as a valid vector in Worlds. V2 already writes an empty field for a new section ([`AddParagraph`](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Edit.cs#L328)). | Planner |
| VR-D7 | The picker reads characters, location and timeline from the **story files**, not from graph nodes | Query `StoryGraph` | They are the same facts: the graph is built from them. The saved graph can be older than the story on first use in a session ([ReEmbed.cs](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.ReEmbed.cs#L148)). Graph ids also turn `-` and `_` into spaces ([GraphBuilder.cs](../AIStoryBuildersV2.Shared/StoryGraph/GraphBuilder.cs#L391)) while [queries don't](../AIStoryBuildersV2.Shared/StoryGraph/GraphQueryService.cs#L123), so a name like "Jean-Luc" is missed. | Planner |
| VR-D8 | Scores stay between 0 and 1 | Any scale | [`TrimToFit`](../AIStoryBuildersV2.Shared/Stories/MasterStoryBuilder.cs#L28) pools previous and related passages and keeps the highest `relevance_score`. Previous passages score 0–1. | Planner |
| VR-D9 | Passages carry their **real** location, timeline, characters, chapter and section number | Keep today's blank location and characters and the current timeline's name | Today a passage from another timeline is labelled with the current one ([MasterStory.cs](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.MasterStory.cs#L214)), while the prompt tells the model not to use other timelines | Planner |
| VR-D10 | Leave the `AIStoryBuildersV2.StoryFiles` project **unchanged**, including `ParseVector`, `FormatVector` and `VectorContent` | Delete the vector members | Worlds uses it as a package and calls `ParseVector` ([StoryFile.cs](../../AIStoryBuildersWorlds/src/Worlds.StoryFiles/StoryFile.cs#L112)). V2 also needs the parser to open old files. | Planner |
| VR-D11 | Remove the chat tool `ReEmbedStory`. Keep `ReloadStoryAsync`, the **Re-load Story** button and the MCP tool `reload_story`, with new wording. | Remove Re-load Story too | Re-load also saves every file, rebuilds the graph and reloads the story | Planner |
| VR-D12 | `reload_story` stops being a paid tool and moves to the **Edit** group | Keep the estimate | It costs nothing. The estimate it shows today counts embedding characters ([McpToolCatalog.More.cs](../AIStoryBuildersV2.Shared/Mcp/McpToolCatalog.More.cs#L46)). | Planner |
| VR-D13 | Keep the build target `DropWindowsMLOnnxRuntime`, with a new comment | Delete it with the ONNX package | Windows App SDK ships its own `onnxruntime.dll` (21,659,280 bytes for win-x64). Without the target it would come back into the app and undo part of the saving ([csproj](../AIStoryBuildersV2/AIStoryBuildersV2.csproj#L103)). | Planner |
| VR-D14 | This changes AGENTS.md's rule "Never change V1's file formats" only this far: vector fields may be empty | A new format version | V1 already writes and reads an empty paragraph vector ([V1F §5](File-Formats.md#v1f-5-vector-serialization)) and never parses the other three | Owner, through VR-D4 |

VR-D4, VR-D6 and VR-D14 replace the vector part of **D30**. VR-T7 retires **D18** and **D28**. VR-T8 records all of this in [Decisions.md](Decisions.md).

## 4. Current state

Shorthand: `S/` = `AIStoryBuildersV2.Shared/`.

### 4.1 V2: who makes vectors

| What | Where | If the model fails |
|---|---|---|
| Windows generator (ONNX, 384 numbers) | [LocalEmbeddingGenerator.cs](../AIStoryBuildersV2.Embeddings.Onnx/LocalEmbeddingGenerator.cs), registered in [MauiProgram.cs](../AIStoryBuildersV2/MauiProgram.cs#L49) | Throws |
| Browser generator | [BrowserEmbeddingGenerator.cs](../AIStoryBuildersV2.Web/Services/BrowserEmbeddingGenerator.cs), [embedding.js](../AIStoryBuildersV2.Web/wwwroot/js/embedding.js), registered in [Program.cs](../AIStoryBuildersV2.Web/Program.cs#L38) | Throws |
| Fallback | [UnavailableEmbeddingGenerator.cs](../AIStoryBuildersV2.Shared/AI/UnavailableEmbeddingGenerator.cs), registered in [ServiceCollectionExtensions.cs](../AIStoryBuildersV2.Shared/Hosting/ServiceCollectionExtensions.cs#L33) | Always throws |
| Helpers | [`GetVectorEmbedding`](../AIStoryBuildersV2.Shared/AI/OrchestratorMethods.cs#L53), [`GetBatchEmbeddings`](../AIStoryBuildersV2.Shared/AI/OrchestratorMethods.cs#L66), `CosineSimilarity` (no callers) | |
| New story | [Edit.cs L60, L75, L104, L112](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Edit.cs#L60) | Throws; the unfinished story is removed |
| Chapter save | [Edit.cs L286](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Edit.cs#L286) | Throws |
| **Section save** | [Edit.cs L356](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Edit.cs#L356) | **Logged only; the edit is lost** |
| Location save | [Entities.cs L230](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Entities.cs#L230) | Logged only |
| **Timeline rename or delete** | [Entities.cs L103](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Entities.cs#L103) | Logged only, **after** the sections and `Timelines.csv` were rewritten, so the change is left half done |
| Character rename (changed prose) | [Entities.cs L294](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Entities.cs#L294) | Throws part way through |
| Character save | [Entities.cs L332](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Entities.cs#L332) | Throws |
| Manuscript import | [ManuscriptImport.cs L87, L102, L116, L122](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.ManuscriptImport.cs#L87) | Throws; the story is removed |
| Re-load Story, `ReEmbedStory` | [ReEmbed.cs L71](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.ReEmbed.cs#L71) | Throws |

### 4.2 V2: who reads them

| What | Where | Notes |
|---|---|---|
| `GetAllParagraphVectorsForChapter` | [Story.cs L104](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Story.cs#L104) | Skips a section with no valid vector |
| `GetRelatedParagraphs` | [MasterStory.cs L101](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.MasterStory.cs#L101) | Embeds the section text and the author's prompt. Compares with earlier chapters only. Same timeline × 1.0, others × 0.7. Best 10, no minimum. |
| `CreateMasterStory` | [MasterStory.cs L23](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.MasterStory.cs#L23) | The only caller. Reached from the section editor and from the MCP tool `ai_write_section`, both through [ParagraphAiHelper](../AIStoryBuildersV2.Shared/Stories/ParagraphAiHelper.cs#L22). |
| Prompt | [WriteParagraph.cs L66](../AIStoryBuildersV2.Shared/AI/OrchestratorMethods.WriteParagraph.cs#L66), [PromptTemplateService.cs L34](../AIStoryBuildersV2.Shared/AI/PromptTemplateService.cs#L34) | `<related_paragraphs>` |
| No callers | [`GetParagraphVectors`, `GetAllParagraphVectors`](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Story.cs#L99), [`ClearEmbeddingCache`](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.MasterStory.cs#L21), [`MaxEmbeddingChars`](../AIStoryBuildersV2.Shared/Stories/TextSanitiser.cs#L11) | Dead code |

### 4.3 Pro

| What | Where |
|---|---|
| Uses of vectors for search, chat, reports or continuity | None. [GraphQueryService.cs](../../AIStoryBuildersPro/AIStoryBuildersPro.Web/Services/Services/GraphQueryService.cs) searches by exact phrase; [ContinuityAnalyzer.cs](../../AIStoryBuildersPro/AIStoryBuildersPro.Web/Services/Services/ContinuityAnalyzer.cs) uses only the graph. |
| Shared code with this repo | None. The only link is the `.stybld` format. |
| Only place it makes vectors | `.stybld` export: [`PersistAsStybldAsync`](../../AIStoryBuildersPro/AIStoryBuildersPro.Web/Services/Services/ManuscriptImportService.cs#L307). Project files (`.stybldpro`) have none already. |
| Import of sections | [`ReadText`](../../AIStoryBuildersPro/AIStoryBuildersPro.Web/Services/Services/StoryPackageFormat.cs#L55) drops a last field that is empty or looks like numbers in brackets |
| **Trap** | The pattern `^\[\s*-?[\d.][\d.,eE+\-\s]*\]$` ([line 116](../../AIStoryBuildersPro/AIStoryBuildersPro.Web/Services/Services/StoryPackageFormat.cs#L116)) needs at least one digit or dot, so `[]` isn't dropped and `\|[]` becomes part of the text. Hence VR-D6. |
| Model | `all-MiniLM-L6-v2.onnx`, 90,405,214 bytes, in [EmbeddingAssets](../../AIStoryBuildersPro/AIStoryBuildersPro.Web/Models/EmbeddingAssets/README.md). The Job project references Web, so it ships there too. |
| **Trap** | The same folder holds the spell-check dictionary, which is in use ([SpellCheckService.cs](../../AIStoryBuildersPro/AIStoryBuildersPro.Web/Services/Services/SpellCheckService.cs#L53)) |

### 4.4 Worlds

| What | Where |
|---|---|
| Import | [`s.Vector ?? embedder.Embed(s.Text)`](../../AIStoryBuildersWorlds/src/Worlds.Core/Services/ImportService.cs#L45): a file's valid vector is used, anything else is made on the server |
| Character, location and chapter vectors | Never read |
| Search | [`StorySearch.FindAsync`](../../AIStoryBuildersWorlds/src/Worlds.Core/Services/ChatService.cs#L22): share of matching words + 1.5 × similarity. Spoiler limits are applied before scoring and don't depend on vectors. |
| If its model is missing | [`Embed`](../../AIStoryBuildersWorlds/src/Worlds.Core/Ai/Embedder.cs#L27) returns null. The import succeeds, search uses words only, nothing is logged by the class, and the section's vector is never filled in later. |
| Its copy of V2's reader | Package `AIStoryBuilders.StoryFiles`, pinned to `[1.0.0]` ([Directory.Packages.props](../../AIStoryBuildersWorlds/Directory.Packages.props#L6)) |
| Export | Hands back the author's original file, so empty vectors stay empty |
| Test for files without vectors | [AiTests.cs](../../AIStoryBuildersWorlds/tests/Worlds.Tests/AiTests.cs), `Search_goes_by_meaning_when_the_file_has_no_search_numbers` |

## 5. Design

Today:

```mermaid
flowchart LR
  subgraph Save
    SV["Section, chapter, character or location saved"] --> EM["Embedding model (ONNX)"]
    EM --> F1["Story file with vector"]
  end
  subgraph Generate
    Q["Section text and author's prompt"] --> EM2["Embedding model (ONNX)"]
    F1 --> COS["Cosine similarity"]
    EM2 --> COS
    COS --> RP["Up to 10 passages"]
    GR["Story graph"] --> TS["Timeline summary, no prose"]
  end
  RP --> PR["AI prompt"]
  TS --> PR
```

After:

```mermaid
flowchart LR
  subgraph Save
    SV["Section, chapter, character or location saved"] --> F1["Story file, vector field empty"]
  end
  subgraph Generate
    Q["Section text, author's prompt, tags"] --> PK["RelatedParagraphPicker (NEW)"]
    F1 -- "text, characters, location, timeline, order" --> PK
    PK --> RP["Up to 10 passages, real labels"]
    GR["Story graph"] --> TS["Timeline summary, no prose"]
  end
  RP --> PR["AI prompt"]
  TS --> PR
```

| Piece | Change |
|---|---|
| `RelatedParagraphPicker` | New static class in Shared. Pure function: no files, no DI, no AI. |
| `AIStoryBuildersService.PickRelatedParagraphsAsync` | New. Reads earlier chapters and calls the picker. |
| `CreateMasterStory` | Calls it in place of `GetRelatedParagraphs` (VR-T3) |
| Every writer in §4.1 | Writes an empty vector field (VR-T4) |
| Generators, the ONNX project, model files, self-test | Deleted (VR-T6, VR-T7) |
| Chat, MCP, UI text | No more mention of embeddings (VR-T5) |

## 6. Contracts

### 6.1 `RelatedParagraphPicker` (new, `S/Stories/RelatedParagraphPicker.cs`)

```csharp
/// <summary>What the author is about to write.</summary>
public sealed record RelatedQuery(
    int ChapterSequence,
    string Timeline,                              // "" when the section has none
    IReadOnlyCollection<string> Characters,       // tagged on the section
    string Location,                              // tagged on the section
    string SectionText,                           // current text, may be ""
    string Prompt,                                // the author's prompt, may be ""
    IReadOnlyCollection<string> KnownCharacters,  // every character name in the story
    IReadOnlyCollection<string> KnownLocations);  // every location name in the story

/// <summary>A picked section. Paragraph is the original object, with its real labels.</summary>
public sealed record RelatedPick(int ChapterSequence, Paragraph Paragraph, float Score);

public static class RelatedParagraphPicker
{
    public const int MaxPicks = 10;
    public const float OtherTimelineFactor = 0.7f;   // as today
    public const float MinWordScore = 0.10f;
    public const float WordWeight = 0.45f, CharacterWeight = 0.25f, LocationWeight = 0.20f, NearnessWeight = 0.10f;

    /// <summary>Best first. Candidates at or after the query's chapter are ignored. Never throws for blank or null fields.</summary>
    public static IReadOnlyList<RelatedPick> Pick(RelatedQuery query, IReadOnlyList<(int ChapterSequence, Paragraph Paragraph)> candidates);

    internal static IReadOnlySet<string> Words(string? text);

    /// <summary>The weighted score. Null means the query has no such signal.</summary>
    internal static float Combine(float? words, float? characters, float? location, float nearness, bool sameTimeline);
}
```

New method on `AIStoryBuildersService` (in `AIStoryBuildersService.MasterStory.cs`). It reads the files inside `Task.Run`, because the editor calls it from the UI thread and a file held by OneDrive can be slow:

```csharp
/// <summary>Up to 10 sections from earlier chapters that fit the section being written (VR-D1).</summary>
public Task<IReadOnlyList<RelatedPick>> PickRelatedParagraphsAsync(Chapter chapter, Paragraph paragraph, AIPrompt prompt);
```

It builds the query from [`GetCharacters`](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Story.cs#L67) and `GetLocations` (names only), and the candidates from [`GetChapters`](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Story.cs#L71) and [`GetParagraphs`](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.Story.cs#L81) for chapters with a lower `Sequence`. If there are none, it returns an empty list without reading characters or locations.

#### Preparing the query

| Step | Rule |
|---|---|
| Tags | Compare names trimmed and case-insensitively. Ignore blank names and `Unknown`. |
| Query characters | Tagged characters, plus every known character whose full name appears in the prompt or the section text as a whole word **with the same upper and lower case**. Otherwise a character called Will, Rose or Hope would match ordinary words. "Will" at the start of a sentence still matches; accepted. |
| Query locations | The tagged location, plus every known location found the same way |
| Whole word | The character before and after the match isn't a letter or digit |
| Words | Lower-case (invariant), split at anything that isn't a letter or digit, drop words of one character, distinct |

#### Scoring one candidate

Skip a candidate whose text is blank.

| Signal | Value, 0 to 1 | Available when | Weight |
|---|---|---|---|
| Words | The higher of *coverage(prompt)* and *coverage(section text)* | The prompt or the text has at least one word | 0.45 |
| Characters | Query characters tagged on the candidate ÷ query characters | There is at least one query character | 0.25 |
| Location | 1 if the candidate's location is a query location, else 0 | There is at least one query location | 0.20 |
| Nearness | 1 ÷ (query chapter − candidate chapter) | Always | 0.10 |

```text
weightOf(word)  = ln(1 + (N - df + 0.5) / (df + 0.5))      N = candidates with text, df = candidates containing the word
coverage(T)     = sum of weightOf(w) for w in T that the candidate contains
                  / sum of weightOf(w) for all w in T        (words no candidate has stay in the lower sum)
raw             = sum(weight * signal) / sum(weight)         over available signals only
score           = raw * (same timeline ? 1.0 : 0.7)          compared like names; two blank timelines are the same
```

| Rule | Detail |
|---|---|
| Must match something | Keep a candidate only if characters > 0, or location = 1, or words ≥ `MinWordScore`. Nearness and timeline alone aren't enough. |
| No signals | No words, no query characters and no query locations: return an empty list |
| Order | Score, then later chapter, then later section. The result is always the same for the same input. |
| Duplicates | Keep the first of any sections with identical text, **before** the limit is applied. Today they are removed after it, so fewer than 10 can come back. |
| Limit | `MaxPicks` |

The rare-word weighting is why no list of common words ("the", "and") is needed, in any language.

#### Worked example

The author is in chapter 4, timeline `Morning`, with `Ada` and `Tom` tagged at `Lighthouse`. The prompt is "Ada looks for the brass key".

| Candidate | Words | Characters | Location | Nearness | Raw | Timeline | Score |
|---|---|---|---|---|---|---|---|
| Ch 2, `[Ada]`, Lighthouse, Morning | 0.60 | 0.50 | 1 | 0.50 | 0.645 | × 1.0 | **0.645** |
| Ch 3, `[Ada,Tom]`, Harbor, Evening | 0.20 | 1.00 | 0 | 1.00 | 0.440 | × 0.7 | **0.308** |
| Ch 1, `[Mara]`, Harbor, Morning | 0.05 | 0 | 0 | 0.33 | — | — | Not kept |

### 6.2 What the model sees

[`JSONParagraphs`](../AIStoryBuildersV2.Shared/Models/JSON/JSONChapters.cs#L15) gets one new property, `public int chapter { get; set; }`. The `RelatedParagraphs` projection in [WriteParagraph.cs](../AIStoryBuildersV2.Shared/AI/OrchestratorMethods.WriteParagraph.cs#L66) becomes `new { p.chapter, p.sequence, p.contents, p.location_name, p.timeline_name, p.character_names }`. The `PreviousParagraphs` projection doesn't change.

Before (`sequence` is the rank, the timeline is always the current one):

```json
[{ "sequence": 0, "contents": "The key was gone.", "location_name": "", "timeline_name": "Morning", "character_names": [] }]
```

After:

```json
[{ "chapter": 2, "sequence": 5, "contents": "The key was gone.", "location_name": "Lighthouse", "timeline_name": "Evening", "character_names": ["Ada"] }]
```

The template text doesn't change. The passages stay in score order.

### 6.3 The comparison (VR-T2)

An opt-in test class, `AIStoryBuildersV2.Tests/RelatedComparisonTests.cs`, in the style of [LiveProviderTests.cs](../AIStoryBuildersV2.Tests/LiveProviderTests.cs#L15) (`[SkippableFact]`, skipped unless the variable is set). It is deleted in VR-T6.

| Variable | Type | Default | Meaning |
|---|---|---|---|
| `ASB_COMPARE_DIR` | Folder path | Not set: skip | A **copy** of a stories folder (with `AIStoryBuildersStories.csv`), plus `cases.csv`. Must be outside the repo; the test fails if it is inside, or if it is the real `Documents\AIStoryBuilders` folder. |

`cases.csv`, written by a person, UTF-8, one case per line, from at least 3 stories, one of them an imported manuscript:

```text
Id|Title|Chapter|Section|Start|Kind|Prompt
c01|The Lighthouse|4|3|empty|facts|Ada looks for the brass key
c02|The Lighthouse|6|1|stored|theme|Let this echo the night she first felt alone
```

| Column | Rule |
|---|---|
| `Id` | Unique, and never reused or changed |
| `Chapter` | 2 or later |
| `Start` | `empty`: the section's text is treated as blank, which is how a new section is written. `stored`: its text is used, which is how a section is rewritten. |
| `Kind` | `facts` (names a person, place or thing) or `theme` (mood, idea or paraphrase) |
| `Prompt` | Required when `Start` is `empty` |
| Numbers | At least 30 cases, at least 15 `empty` and at least 10 `theme` |

Wiring: `ServiceFixture` always uses its own temporary folder and a fake generator ([TestSupport.cs](../AIStoryBuildersV2.Tests/TestSupport.cs#L130)), so the test builds its own `AIStoryBuildersService` and `OrchestratorMethods`. Use the same stand-ins as `ServiceFixture`, but with `ASB_COMPARE_DIR` as the root and a real `LocalEmbeddingGenerator`.

| Test | Does |
|---|---|
| `Compare_writes_a_blind_report` | (1) If a story in the copy has sections without a valid vector, calls `ReloadStoryAsync` on it, because the old method can't see those sections. Nobody has to open the app. (2) Runs `GetRelatedParagraphs` and `PickRelatedParagraphsAsync` for each case. (3) Writes `report.md`, `key.csv` and `answers.csv`. |
| `Answers_meet_the_bar` | Skips while `answers.csv` is missing or has blanks. Otherwise writes `result.md` and checks the bar. |

| File | Content |
|---|---|
| `report.md` | Per case: the prompt, the section's tags, its current text when `Start` is `stored`, and lists A and B with **passage text only**. No labels, scores or section numbers: old picks have blank labels, which would give them away. |
| `key.csv` | `Id\|A\|B\|Lists\|OldScores\|NewScores`. `A` and `B` are `old` or `new`; `Lists` is a hash of both lists. A is `new` when the first byte of SHA-256(`Id`) is even, so a second run gives the same order. |
| `answers.csv` | `Id\|Better` with `A`, `B` or `same`. Existing answers are **never overwritten**; new cases are added as blank lines. If the lists of an answered case have changed, the run stops and writes nothing. |
| `result.md` | Counts per group, and the median and range of both methods' scores (R2) |

If the weights change, delete `answers.csv` by hand and judge again. The judge reads each case and picks the list that would help more to write that section.

**The bar:** the new list is better or the same in at least **80%** of all cases, **and** at least 80% of the `empty` cases, **and** at least half of the `theme` cases.

| Outcome | Next step |
|---|---|
| Passes | Record the counts (no story text) in the VR-T2 PR. Continue with VR-T3. |
| Fails | Change only the weights or `MinWordScore`, then judge again with at least 10 **new** cases added, so the weights aren't fitted to one set |
| Fails a second time | Stop. Tell the owner the counts. VR-T3 and later don't start. The new picker isn't used by the app, so nothing needs undoing. |

The reports contain manuscript text. They stay in `ASB_COMPARE_DIR` and are never committed or sent to a provider.

#### Result (2026-12-31)

The bar is met. 39 cases from 3 stories (13 each; one is an imported manuscript), with the weights of VR-T1 unchanged.

| Cases | Count | New better | Same | Old better | New better or the same | Bar |
|---|---|---|---|---|---|---|
| All | 39 | 32 | 1 | 6 | 84.6% | 80% |
| Empty | 27 | 22 | 0 | 5 | 81.5% | 80% |
| Stored | 12 | 10 | 1 | 1 | 91.7% | None |
| Facts | 24 | 19 | 1 | 4 | 83.3% | None |
| Theme | 15 | 13 | 0 | 2 | 86.7% | 50% |

| Scores | Median | Lowest | Highest |
|---|---|---|---|
| Old | 0.28 | 0.09 | 0.93 |
| New | 0.26 | 0.10 | 0.46 |

The medians are within 0.15 of each other (R2).

- **Judged by AI, not a person.** At the owner's request, Claude judged the report: six independent judges each read a part of it, and none of them opened `key.csv`. The answers were written to `answers.csv` before the key was read. Two cases were judged a second time, and the answers matched.
- **The margin on the empty cases is one case.** With one more empty case lost, the share would be 77.8%. Some answers on both sides were close calls.
- **Where the old list won:** five empty cases (three facts, two theme) and one stored facts case. In one of them, only the old list held the earlier event that the prompt depends on.
- **Where the new list won clearly:** in the two stories with many one-line sections, the old list was often ten short lines of dialogue with nothing to use.

### 6.4 Story file format

| File | Before | After VR-T4 |
|---|---|---|
| `Characters/{Name}.csv` | `Type\|Timeline\|Description\|[v1,…,v384]` | `Type\|Timeline\|Description\|` |
| `Locations/{Name}.csv` | `Description\|Timeline\|[v1,…,v384]` | `Description\|Timeline\|` |
| `Chapters/ChapterN/ChapterN.txt` | `Synopsis\|[v1,…,v384]` | `Synopsis\|` |
| `Chapters/ChapterN/ParagraphM.txt` | `Loc\|Timeline\|[A,B]\|Text\|[v1,…,v384]` | `Loc\|Timeline\|[A,B]\|Text\|` |

Line ends, blank lines between records, cleaning of `|` and everything else stay exactly as they are.

| Reader | An empty vector field |
|---|---|
| V2 | Reads fine ([`ParseParagraph`](../AIStoryBuildersV2.StoryFiles/Stories/StoryFormat.cs#L154)) |
| V1 | Reads fine; the section is skipped when V1 looks for related passages ([V1F §3.10](File-Formats.md)) |
| V2 5.1 and older | Same as V1 |
| Pro | Exact text; same layout as Pro's own project files |
| Worlds | Makes the vector on the server |

| Don't | Why |
|---|---|
| Raise `StybldFormatVersion` | It is `03.62.00` ([StoryStorageConstants.cs](../AIStoryBuildersV2.StoryFiles/Stories/StoryStorageConstants.cs)). V1 and Worlds refuse anything higher. |
| Write `[]` or zeros | VR-D6 |

### 6.5 Signatures that change

| Type | Before | After |
|---|---|---|
| `OrchestratorMethods` constructor | `(LogService, IEmbeddingGenerator<…>, IChatClientProvider, IAppSettingsService)` | `(LogService, IChatClientProvider, IAppSettingsService)` (VR-T6) |
| `AIStoryBuildersService` constructor | Has `IEmbeddingGenerator<…>` as 5th argument (stored, never used) | Without it (VR-T6) |
| `WriteChapterFileAsync`, `WriteLocationFileAsync`, `WriteCharacterFileAsync` (private) | `async Task` | `void`, renamed without `Async` (VR-T4) |
| Public `…Async` methods and `Task UpdateParagraph` | — | **Unchanged** signatures, so no caller changes. Return `Task.CompletedTask` or keep `async` where something is still awaited. |
| `AIStoryBuildersService.ReEmbedStory(Story)` | Public | Removed (VR-T5) |
| `IGraphMutationService.ReEmbedStoryAsync(bool)` | [Line 32](../AIStoryBuildersV2.Shared/StoryGraph/GraphMutationService.cs#L32) | Removed (VR-T5) |
| `MutationResult.EmbeddingsUpdated` | [ChatModels.cs](../AIStoryBuildersV2.Shared/Models/ChatModels.cs#L177) | Removed (VR-T5) |
| MCP `reload_story` | `(title, estimateId?)`, paid | `(title)`, Edit group (VR-T5) |

No configuration keys or command-line parameters are added to the app.

`reload_story` returns the same final result as today:

```json
{ "reloaded": true, "steps": ["Step 1/5: Saving all story files…", "Step 2/5: Saving sections…"] }
```

### 6.6 UI and tool text

| Where | New text |
|---|---|
| [DetailsTab.razor](../AIStoryBuildersV2.Shared/Components/Workspace/DetailsTab.razor#L287) confirmation | This will save every story file again and rebuild the Knowledge Graph. Continue? |
| [ReloadProgressDialog.razor](../AIStoryBuildersV2.Shared/Components/Workspace/ReloadProgressDialog.razor#L37) | Delete the "Loading the embedding model…" branch |
| Same, success message | Story files saved and Knowledge Graph rebuilt. |
| [ReEmbed.cs](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.ReEmbed.cs#L75) progress | `Step 2/5: Saving sections…`, `Step 3/5: Saving chapters, characters, locations…`, `Saving section {n}/{total}…`, `Saving chapter…`, `Saving character…`, `Saving location…` |
| Same, last step text | Re-load complete — story files saved, Knowledge Graph rebuilt. |
| [Settings.razor](../AIStoryBuildersV2.Shared/Pages/Settings.razor#L7) subtitle | Connect an AI provider. |
| [LlmSettingsForm.razor](../AIStoryBuildersV2.Shared/Components/Settings/LlmSettingsForm.razor) note "Embeddings are handled locally…" | Delete the line |
| [ManuscriptParsingService.cs](../AIStoryBuildersV2.Shared/Stories/ManuscriptParsingService.cs#L361) | Assembling story… |
| [Story Chat system prompt](../AIStoryBuildersV2.Shared/StoryChat/StoryChatService.cs#L95) | `Explain what the proposal changes and what files will be affected.` |
| `reload_story` description | Re-load Story, as on the Details tab: saves every story file again and rebuilds the story graph. |
| [GraphMutationService.cs](../AIStoryBuildersV2.Shared/StoryGraph/GraphMutationService.cs#L153) `AffectedFiles` | Delete the entries that say embeddings are regenerated (L153, and near L399 and L428); where the entry also names files that change, keep the file part |

## 7. Flows

### 7.1 Generate a section (after VR-T3)

```mermaid
sequenceDiagram
  autonumber
  participant U as Author
  participant H as ParagraphAiHelper
  participant S as AIStoryBuildersService
  participant P as RelatedParagraphPicker
  participant B as MasterStoryBuilder
  participant AI as AI provider
  U->>H: Generate (or ai_write_section)
  H->>S: CreateMasterStory
  S->>S: read earlier chapters
  alt no earlier chapter
    S->>S: no passages
  else
    S->>P: Pick(query, candidates)
    P-->>S: 0 to 10 passages with scores
  end
  S->>S: timeline summary from the graph
  S-->>H: master story
  H->>B: TrimToFit, lowest scores dropped first
  B-->>H: fits the model
  H->>AI: prompt
  AI-->>U: new text
```

### 7.2 Failure paths in Generate

```mermaid
flowchart TD
  A["PickRelatedParagraphsAsync"] --> B{"Files readable?"}
  B -- "one bad section" --> C["Reader skips it and logs, as today"]
  B -- "error reading a folder" --> D["Catch, log, return no passages"]
  B -- yes --> E{"Any signal in the query?"}
  C --> E
  E -- "no text, prompt or tags" --> F["No passages"]
  E -- yes --> G{"Any candidate kept?"}
  G -- no --> F
  G -- yes --> H["Up to 10 passages"]
  D --> I["Prompt is built and sent"]
  F --> I
  H --> I
```

`PickRelatedParagraphsAsync` catches exceptions, writes `PickRelatedParagraphsAsync failed: {message}` to the log and returns an empty list, like `BuildTimelineSummaryAsync`. Today a model failure stops Generate completely.

### 7.3 Saving, and what happens to old vectors

```mermaid
flowchart TD
  O["Open an old story"] --> N["Nothing is written"]
  N --> E{"What does the user do?"}
  E -- "saves a section, chapter, character or location" --> S1["That file: vector emptied"]
  E -- "renames or deletes a timeline" --> S2["Matching sections, all characters and all locations: emptied"]
  E -- "renames or deletes a character" --> S3["All sections: emptied"]
  E -- "renames or deletes a location" --> S6["Matching sections: emptied"]
  E -- "Re-load Story" --> S4["Every file: emptied"]
  E -- "exports .stybld" --> S5["Files copied as they are"]
  S1 --> M["Mixed story: fully usable"]
  S2 --> M
  S3 --> M
  S6 --> M
  S5 --> M
  S4 --> C["No vectors left"]
```

Failure: a write error is handled as today by each method. `UpdateParagraph` still logs and swallows it, but a missing model is no longer a cause. Changing that catch is outside this plan (VR Q4).

### 7.4 A story file moving between the apps

```mermaid
flowchart LR
  V2["V2: empty vector field"] -- ".stybld" --> PRO["Pro import"]
  V2 -- ".stybld" --> W["Worlds import"]
  V2 -- ".stybld" --> OLD["V1 or V2 5.1"]
  PRO --> P1["Exact text, no change"]
  W --> W1{"Worlds model present?"}
  W1 -- yes --> W2["Vector made on the server"]
  W1 -- no --> W3["Import works, search by words only"]
  OLD --> O1["Opens; no related passages for these sections"]
  PRO -- "export after PRO-T2" --> V2
  W -- "original file back" --> V2
```

### 7.5 Order of work and the gate

```mermaid
flowchart TD
  T1["VR-T1: picker"] --> T2["VR-T2: comparison"]
  T2 --> G{"Bar met?"}
  G -- "no, first time" --> TU["Tune weights, add new cases"]
  TU --> T2
  G -- "no, second time" --> X["Stop, ask the owner"]
  G -- yes --> T3["VR-T3: use the picker"]
  T3 --> T4["VR-T4: write empty vectors"]
  T4 --> T5["VR-T5: chat, MCP and UI text"]
  T5 --> T6["VR-T6: delete vector code"]
  T6 --> T7["VR-T7: delete model and runtime"]
  T7 --> T8["VR-T8: docs"]
  T8 --> T9["VR-T9: release checks"]
  T9 --> P2["PRO-T2: Pro stops making vectors"]
  P1["PRO-T1: Pro accepts empty brackets"] --> P2
  WL["WLD-T1: Worlds tests and warning"] --> T9
```

VR-T5 comes before VR-T6 so that nothing still refers to embedding when the generators go. **Don't release between VR-T4 and VR-T5:** the app would still say that it regenerates embeddings.

## 8. File-by-file changes

### 8.1 This repo

| File | New/Modified | Change |
|---|---|---|
| `S/Stories/RelatedParagraphPicker.cs` | New | §6.1 (T1) |
| `S/Stories/AIStoryBuildersService.MasterStory.cs` | Modified | Add `PickRelatedParagraphsAsync` (T1). `CreateMasterStory` uses it (T3). Delete `GetRelatedParagraphs`, the embedding cache, `ComputeContentHash`, `CalculateSimilarities`, `CosineSimilarityStatic` and `ClearEmbeddingCache` (T6, because the comparison needs them until then). |
| `S/Models/JSON/JSONChapters.cs`, `S/AI/OrchestratorMethods.WriteParagraph.cs` | Modified | `chapter` in related passages (T3) |
| `S/Stories/AIStoryBuildersService.Edit.cs` | Modified | Empty vectors in new story, chapter and section writes (T4) |
| `S/Stories/AIStoryBuildersService.Entities.cs` | Modified | Empty vectors in character and location writes. `WriteParagraphRecord` always passes `""` as the vector, which covers every rename and delete. Remove the re-embed in `UpdateCharacterNameAsync` (T4). |
| `S/Stories/AIStoryBuildersService.ManuscriptImport.cs` | Modified | Empty vectors (T4) |
| `S/Stories/AIStoryBuildersService.ReEmbed.cs` | Modified, renamed | `ReEmbedFilesAsync` becomes `RewriteFilesAsync`: rewrites every section that parses, **including ones with blank text**, which are skipped today (T4). Remove `ReEmbedStory`, new texts, rename the file to `AIStoryBuildersService.Reload.cs` (T5). |
| `S/Stories/AIStoryBuildersService.Story.cs` | Modified | Delete `GetParagraphVectors`, `GetAllParagraphVectors`, `GetAllParagraphVectorsForChapter`, `GetParagraphVectorsInternal` (T6) |
| `S/Stories/AIStoryBuildersService.cs` | Modified | Constructor and field (T6) |
| `S/AI/OrchestratorMethods.cs` | Modified | Constructor; delete `GetVectorEmbedding`, `GetVectorEmbeddingAsFloats`, `GetBatchEmbeddings`, `CosineSimilarity` (T6) |
| `S/Models/AIParagraph.cs`, `S/Models/ParagraphVectorEntry.cs`, `S/AI/UnavailableEmbeddingGenerator.cs`, `S/AI/EmbeddingSelfTest.cs`, `S/Components/Settings/EmbeddingSelfTestPanel.razor` | Deleted | (T6) |
| `S/Pages/Settings.razor` | Modified | Subtitle (T5); self-test panel and, if unused, `IsDebug` (T6) |
| `S/Stories/TextSanitiser.cs` | Modified | Delete `MaxEmbeddingChars` (T6) |
| `S/Hosting/ServiceCollectionExtensions.cs` | Modified | Remove the fallback registration (T6) |
| `S/AIStoryBuildersV2.Shared.csproj` | Modified | Remove the DEBUG `embeddings.json` resource (T6) |
| `S/StoryChat/StoryChatService.cs`, `S/StoryGraph/GraphMutationService.cs`, `S/Models/ChatModels.cs` | Modified | Remove the `ReEmbedStory` tool, method and `EmbeddingsUpdated`; new texts (T5) |
| `S/Mcp/McpToolCatalog.More.cs`, `S/Mcp/McpToolCatalog.cs` | Modified | `reload_story` through `Edit(…)`/`Write(…)`; remove it from the `AiWriting` line of `GroupOf` (T5) |
| `S/Components/Workspace/DetailsTab.razor`, `ReloadProgressDialog.razor`, `S/Components/Settings/LlmSettingsForm.razor`, `S/Stories/ManuscriptParsingService.cs` | Modified | Texts in §6.6 (T5) |
| `AIStoryBuildersV2.Embeddings.Onnx/**` | Deleted | Whole project (T7) |
| `AIStoryBuildersV2.slnx`, `AIStoryBuildersV2/AIStoryBuildersV2.csproj`, `AIStoryBuildersV2.Tests/AIStoryBuildersV2.Tests.csproj` | Modified | Remove the project references. In the app's csproj, keep `DropWindowsMLOnnxRuntime` and replace its comment (VR-D13) (T7). |
| `AIStoryBuildersV2/MauiProgram.cs`, `AIStoryBuildersV2.Web/Program.cs` | Modified | Remove the registrations (T6) |
| `AIStoryBuildersV2.Web/Services/BrowserEmbeddingGenerator.cs`, `wwwroot/js/embedding.js`, `wwwroot/js/tokenizer.js`, `wwwroot/js/ort/**`, `wwwroot/models/**` | Deleted | (T7) |
| `AIStoryBuildersV2.Web/web.config` | Modified | Remove the `.onnx` and `.mjs` MIME entries (4 lines) and fix the two comments. **Keep `'wasm-unsafe-eval'`**: .NET needs it (T7). |
| `.gitattributes` | Modified | Remove `*.onnx binary` (T7) |
| `AIStoryBuildersV2.StoryFiles/**` | **Unchanged** | VR-D10 |
| Tests | See [§10](#10-test-plan) | |
| Docs, AGENTS.md, README.md | Modified | See VR-T8 |

### 8.2 AIStoryBuildersPro

| File | New/Modified | Change |
|---|---|---|
| `AIStoryBuildersPro.Web/Services/Services/StoryPackageFormat.cs` | Modified | `Vector()` also matches `[]` and `[ ]` (PRO-T1). **Keep the reader** for old files. |
| `AIStoryBuildersPro.Tests/ProjectFileTests.cs` | Modified | New `[]` case (T1). `ExportKeepsTheVectorsAndTheFullText` becomes "export has the full text and an empty vector field" (T2). |
| `AIStoryBuildersPro.Web/Services/Services/ManuscriptImportService.cs` | Modified | Remove `VectorAsync`, the generator and the "embedding failed" catches. Chapter files become `summary\|`, so all four file types keep the empty field (PRO-T2). |
| `AIStoryBuildersPro.Web/AI/LocalEmbeddingGenerator.cs`, `Models/EmbeddingAssets/all-MiniLM-L6-v2.onnx`, `vocab.txt`, `README.md` | Deleted | **Keep `Models/EmbeddingAssets/SpellCheck/`** and its `Content` line in the csproj (PRO-T2) |
| `AIStoryBuildersPro.Web/Program.cs`, `AIStoryBuildersPro.Job/JobServiceRegistration.cs`, `AIStoryBuildersPro.Job/JobWebHostEnvironment.cs` | Modified | Remove the registrations, the startup check and the outdated comment (PRO-T2) |
| `AIStoryBuildersPro.Web/AIStoryBuildersPro.Web.csproj` | Modified | Remove `Microsoft.ML.OnnxRuntime` (PRO-T2) |
| `AIStoryBuildersPro.Web/Services/ExportProgress.cs` | **Unchanged** | The enum's numbers are the progress steps. Only change the messages in `ManuscriptImportService.cs` and the "Generating Search Data" label in `Services/Services/Animation/StepDefinitionRegistry.cs` to "Writing characters and locations" (PRO-T2). |
| `AIStoryBuildersPro.Tests/StybldStreamWriterTests.cs`, `ProjectFileTests.cs` | Modified | Constructor calls (PRO-T2) |
| `AIStoryBuildersPro.Web/Services/Services/IManuscriptImportService.cs` | Modified | Two comments that say exports have vectors (PRO-T2) |

### 8.3 AIStoryBuildersWorlds

| File | New/Modified | Change |
|---|---|---|
| `src/Worlds.Core/Ai/Embedder.cs`, `src/Worlds.Core/Setup.cs` | Modified | A small hosted service, registered in `Setup.cs`, logs one warning at startup if the model folder, a `.onnx` file or `vocab.txt` is missing. It checks **only that the files exist**. Don't call `Ready`: it loads the whole model ([Embedder.cs](../../AIStoryBuildersWorlds/src/Worlds.Core/Ai/Embedder.cs#L13)) and would throw at startup if the file is damaged. |
| `tests/Worlds.Tests/AiTests.cs` | Modified | Cases for `[]`, a missing last field and a valid file vector being reused |
| `docs/08-Story-Files.md` | Modified | Say that vectors are optional and are made at import when missing |

## 9. Security and privacy

| Topic | Effect |
|---|---|
| Data sent to AI providers | Same kind and amount: up to 10 passages of the user's own story. New: each passage's real location, timeline, characters and chapter number. |
| Prompt injection | Unchanged. Passages were already in the prompt and stay in the same tag. |
| Attack surface | Smaller: one native library, one WebAssembly runtime and two model files fewer to update and trust |
| Content-Security-Policy | Not loosened. `'wasm-unsafe-eval'` stays because .NET uses it. |
| Agent access | `reload_story` moves from **AI writing** to **Edit**, so a user who allows only Edit now offers it. It rewrites files with the same content and spends nothing. |
| Comparison reports | Contain manuscript text. Outside the repo, never committed, never sent anywhere (§6.3). |
| "Search data is made on your own computer" in the user guide | Becomes "The app needs no search data" (VR-T8) |

## 10. Test plan

| Area | Test | Expected |
|---|---|---|
| Picker | `RelatedParagraphPickerTests` (new) | The §6.1 worked example's order; each signal alone; missing signals leave the scale at 0–1; other timeline × 0.7; blank and `Unknown` names ignored; a character named in the prompt but not tagged counts; "Ann" doesn't match "Annex"; "Jean-Luc" matches; a character called Will isn't found in "she will go" |
| Picker | Limits | Sections in the current or later chapters never appear; at most 10; identical text once; same input gives the same order |
| Picker | Empty input | No words, characters or locations gives an empty list; null fields don't throw |
| Service | Replace [`CreateMasterStory_finds_related_paragraphs_in_earlier_chapters`](../AIStoryBuildersV2.Tests/OrchestratorTests.cs#L242) | Same first result, plus real location, timeline, characters and chapter; works with `Embeddings.Fail = true` (drop that part in VR-T6) |
| Service | Unreadable chapter folder | Generate continues with no passages and one log line |
| Trimming | Existing `TrimToFit` tests | Pass unchanged |
| Format | Exact-byte tests in `EntityMutationTests` and `StoryEditTests` | Expect an empty last field |
| Format | New: one test per writer in §4.1 | Every written record ends in an empty field with its `\|`; no file contains `[]` as a vector |
| Format | New: old files | Opening and exporting a story with vectors changes no byte; Re-load Story leaves no vector, also in a section with blank text, and keeps multi-line text |
| Golden | [V1TreeComparer.cs](../AIStoryBuildersV2.Tests/V1TreeComparer.cs#L53): blank the vectors on the expected (V1) side. On V2's side, blank a vector only if the same file on V1's side has exactly that vector text (a file the operation didn't touch); report any other as "new vector". Update `Different_vectors_with_valid_format_match_but_text_changes_do_not` to match. | A V2 file that still gets a new vector fails. The golden operation tests **skip today**, because their `after-*` folders haven't been made (task T2b), so the comparer's own tests must cover this. |
| Reader | `ReaderToleranceTests`, `StoryReadTests` | Keep every old-file case. Where a test calls `GetAllParagraphVectorsForChapter`, check `StoryFormat.ParseParagraph` and `ParseVector` instead. |
| Import (VR-T4) | [`An_import_that_fails_while_saving_leaves_no_story_behind`](../AIStoryBuildersV2.Tests/ManuscriptImportTests.cs#L46) fails the import through the generator, which import no longer calls | Give the imported story a character with a 300-letter name instead. Writing its file throws an `IOException` **after** the story row is written ([ManuscriptImport.cs](../AIStoryBuildersV2.Shared/Stories/AIStoryBuildersService.ManuscriptImport.cs#L62)), so the clean-up of the row and the folder is tested. Then import again with a normal name. |
| MCP | [`Reload_story_and_attribute_detection_only_estimate_without_an_id`](../AIStoryBuildersV2.Tests/Mcp/McpToolTests.cs#L154), [`Every_app_feature_has_a_tool`](../AIStoryBuildersV2.Tests/Mcp/McpToolTests.cs#L116) | `reload_story` isn't paid, is in the Edit group and reloads on the first call |
| MarkDirty | [MarkDirtyCoverageTests.cs](../AIStoryBuildersV2.Tests/MarkDirtyCoverageTests.cs#L43) | Remove the `ReEmbedStory` case |
| Deleted (VR-T6) | `EmbeddingTests.cs`, `RelatedComparisonTests.cs`, `Fixtures/embeddings.json`, `FakeEmbeddingGenerator` | Keep `FixtureVectors`: fixtures must still contain old-style vectors |
| Constructor calls (VR-T6) | `TestSupport.cs` (`ServiceFixture`), `OrchestratorTests.cs`, `LiveProviderTests.cs`, `StybldTests.cs` | Compile and pass without the generator argument |
| Pro | `ProjectFileTests` | `[]` is dropped from the text; real vectors, empty and missing fields still work |
| Worlds | `AiTests` | §8.3 |
| By a person | VR-T2 judging; VR-T9 checks | §12 |

## 11. Risks and mitigations

| # | Risk | Likelihood | Mitigation |
|---|---|---|---|
| R1 | Passages related only by theme are missed, and continuity gets worse | Medium | The VR-T2 gate, with at least 10 theme cases |
| R2 | The new scores are higher or lower than the old ones, so trimming drops different previous passages | Medium, on models with a small context or in long chapters | Scores stay in 0–1 (VR-D8). `result.md` has the median and range of both scores; if the medians differ by more than 0.15, note it in the PR. |
| R3 | Badly tagged sections (often `Unknown` after a manuscript import) score low | Medium | Words carry the most weight, and names in the text count for the query. The comparison includes an imported manuscript. |
| R4 | Languages written without spaces (Chinese, Japanese, Thai) give few matching words | Medium for those users | The old model was no better suited: its vocabulary file is an English one **(assumed)**. Characters, location and timeline still work. VR Q2. |
| R5 | A user opens a story in V1 after V2 emptied its vectors and runs **V1's** Re-load Story to get them back. V1's Re-load **cuts every multi-line section to its first line** ([V1F §6](File-Formats.md#v1f-6-cascades)). | Low, but it destroys text | Say so in the user guide and release notes: "Don't use Re-load Story in version 1." V2 5.1's Re-load is safe. |
| R6 | We want vectors back | Low | Revert VR-T7, VR-T6, VR-T5, VR-T4 and VR-T3 in that order, then run Re-load Story. No text was lost, because vectors come only from text. |
| R7 | Pro stops writing vectors while users still run an older V2 | Medium | PRO-T2 starts only after the V2 release (VR-D5). Older versions still open the files and only lose related passages. |
| R8 | Worlds has more work at import, on one CPU thread per section | Low | Already the path for files without vectors. Time a 100,000-word story in WLD-T1; its job lease is 30 minutes ([JobService.cs](../../AIStoryBuildersWorlds/src/Worlds.Core/Services/JobService.cs#L14)). |
| R9 | The Windows app fails to start or to package without `onnxruntime.dll`, because the Windows ML component is still there | Low | Nothing in the app calls Windows ML **(assumed)**. VR-T7 starts the app and builds the MSIX before merging. |
| R10 | Reading all earlier chapters on each Generate is slow in a long novel | Low | Today's code reads the same files and parses 384 numbers per section as well. The reads run in `Task.Run`, so the Windows app stays responsive; the browser has one thread. VR-T9 checks both. |
| R11 | Someone "cleans up" the vector code in `StoryFiles` later | Medium | VR-D10 and a new AGENTS.md row |

## 12. Implementation tasks

Each task is one PR that builds and passes its tests. Every task except VR-T4 also leaves the app releasable. Run the three commands in [AGENTS.md](../AGENTS.md) for every task here.

- [x] **VR-T1: The picker.** Add `RelatedParagraphPicker` and `PickRelatedParagraphsAsync`, with their tests. Nothing calls them yet.
  *Done when:* `RelatedParagraphPickerTests` pass; `Combine(0.60f, 0.50f, 1f, 0.50f, true)` is 0.645 and `Combine(0.20f, 1f, 0f, 1f, false)` is 0.308 (± 0.001); a candidate with only a word score of 0.05 isn't kept; and the app behaves as before.
- [x] **VR-T2: The comparison.** Add `RelatedComparisonTests`. A person prepares the copy and `cases.csv`, and judges the report without looking at `key.csv`.
  *Done when:* `Answers_meet_the_bar` passes and the counts are in the PR. **This is a gate: don't start VR-T3 without it.** Needs a person. Passed on 2026-12-31 with AI judging; the counts are in [§6.3](#result-2026-12-31).
- [x] **VR-T3: Use the picker.** Switch `CreateMasterStory`, add `chapter` to related passages, and update the service test.
  *Done when:* Generate works with `Embeddings.Fail = true` in a test, and a passage from another timeline carries that timeline's name in the prompt.
- [x] **VR-T4: Write empty vectors.** All writers in §4.1, `WriteParagraphRecord` and `RewriteFilesAsync`, with the format tests, the comparer and the import-failure test (§10). In the same PR, so that no rule contradicts the code: the vector parts of [File-Formats.md](File-Formats.md#v1f-5-vector-serialization), D30, and the vector rule in [AGENTS.md](../AGENTS.md), which becomes "Leave vector fields empty and keep their `|`. Never write `[]`."
  *Done when:* no production code calls `GetVectorEmbedding`; the format tests in §10 pass; opening and exporting an old story changes no byte.
- [ ] **VR-T5: Chat, MCP and UI text.** §6.6, the `ReEmbedStory` tool, `EmbeddingsUpdated`, `reload_story`, and the file rename. In [Contracts.md](Contracts.md), remove `ReEmbedStory` from the MarkDirty list and move `reload_story` from the paid tools to **Edit stories**.
  *Done when:* searching `AIStoryBuildersV2.Shared` for `embed` finds only the code VR-T6 deletes and unrelated uses (embedded resources), and the MCP tests pass. First point at which a release is possible after VR-T3.
- [ ] **VR-T6: Delete the vector code.** Old retrieval, vector readers, helpers, constructor arguments, registrations, the self-test, the comparison test and the tests in §10. The ONNX project and browser assets stay, unused.
  *Done when:* no file outside `AIStoryBuildersV2.Embeddings.Onnx`, `AIStoryBuildersV2.Web/Services/BrowserEmbeddingGenerator.cs` and `AIStoryBuildersV2.StoryFiles` mentions `IEmbeddingGenerator`, `GetVectorEmbedding` or `ParseVector`, except tests that read old files.
- [ ] **VR-T7: Delete the model and runtime.** The ONNX project and its references, `BrowserEmbeddingGenerator`, the browser assets, the `web.config` entries and `.gitattributes`.
  *Done when:* searching the repo's code and project files for `onnx` (any case) finds only `DropWindowsMLOnnxRuntime`; the Windows app starts and generates a section; the MSIX builds; the published browser app opens, saves and generates with no 404 and no CSP error in the console.
- [ ] **VR-T8: Docs.** [Architecture.md](Architecture.md) (F7, F15, F19, the storage and hosting tables, R12), [Decisions.md](Decisions.md) (VR part; D18 and D28), [Contracts.md](Contracts.md), [UI-Behavior-Spec.md](UI-Behavior-Spec.md), [Development-And-Testing.md](Development-And-Testing.md) (TD §2, TD §8, fixtures), [SecurityReview.md](SecurityReview.md) (dependency tables), [Design/DESIGN.md](Design/DESIGN.md), [User-Guide.md](User-Guide.md) (the note near the top, Re-load Story, and the V1 warning from R5), [README.md](../README.md) and [Docs/README.md](README.md). In [AGENTS.md](../AGENTS.md), add "Keep the vector parser in `StoryFiles`: Worlds and old files need it."
  *Done when:* searching the docs for `embed` and `vector` finds only history, V1's format and unrelated uses, and the in-app Help shows the new guide.
- [ ] **VR-T9: Release checks.** Needs a person. (WLD-T1 first.)

  | Check | Pass |
  |---|---|
  | Size of the Windows package and the browser publish folder, before and after | Recorded in the release notes |
  | An old story with vectors: open, edit, rename a character and a timeline, export | Text and tags unchanged |
  | A story saved by this version, opened in V1 | Opens with every chapter, section, character and location |
  | The same `.stybld` uploaded to Pro | Section text ends with no `\|` or `[]` |
  | The same `.stybld` uploaded to a Worlds test site | Every section has a vector; reader chat finds a passage by meaning |
  | Generate in the last chapter of a story of about 100,000 words, in the browser and on Windows | Passages are picked in under 1 second, measured with a temporary log line. The Windows app keeps responding. |

  *Done when:* every row passes and the version is raised ([AppRelease.cs](../AIStoryBuildersV2.Shared/Hosting/AppRelease.cs), VR Q1).
- [ ] **WLD-T1: Worlds safety** (AIStoryBuildersWorlds; any time before VR-T9). §8.3.
  *Done when:* the new tests pass, starting the website and the worker without the model folder logs a warning and doesn't stop them, and the import time of a 100,000-word story without vectors is in the PR.
- [ ] **PRO-T1: Accept `[]`** (AIStoryBuildersPro; any time).
  *Done when:* a section ending in `|[]` imports as its exact text, and all other `ProjectFileTests` still pass.
- [ ] **PRO-T2: Stop making vectors** (AIStoryBuildersPro; **after the V2 release**). §8.2.
  *Done when:* an exported `.stybld` has an empty vector field in every section, chapter, character and location file, and opens in V2 with its text unchanged; spelling notes still appear in a report; the Web and Job publish folders contain no `.onnx` file.

## 13. Acceptance criteria

| # | Criterion |
|---|---|
| A1 | The comparison met the bar, and its counts are recorded |
| A2 | Generate sends up to 10 passages from earlier chapters with their real chapter, section, location, timeline and characters |
| A3 | Generate, saving, renaming, importing and Re-load Story work with no embedding model on the machine and with the network off (apart from the AI provider) |
| A4 | The Windows package and the browser publish folder contain no `.onnx` file and no native `onnxruntime.dll`. A small managed `Microsoft.ML.OnnxRuntime.dll` may remain in the Windows package, because Windows App SDK brings its own; it does nothing here **(assumed)**. |
| A5 | No file written by V2 contains a vector, `[]` as a vector, or a record with its last `\|` missing |
| A6 | A story with old vectors opens and exports byte for byte unchanged until it is edited |
| A7 | A `.stybld` from V2 imports into V1, Pro and Worlds with its exact text |
| A8 | Worlds reader chat still finds passages by meaning |
| A9 | `AIStoryBuildersV2.StoryFiles` has no code change |
| A10 | After PRO-T2, Pro ships no model and its spell check still works |

## 14. Open questions

| # | Question | Default if nobody answers |
|---|---|---|
| VR Q1 | What version number does this ship as? Today it is `5.1`. | `5.2` |
| VR Q2 | Should words be matched better for languages without spaces, for example by pairs of characters? | No; wait for a user to ask |
| VR Q3 | Should Story Chat and MCP get a "search the manuscript" tool built on the picker's word score? Neither has one today. | Separate plan |
| VR Q4 | `UpdateParagraph` still hides write errors such as a full disk. Fix it here? | No; separate fix |
| VR Q5 | Should a character's `Aliases` details also count as names in the prompt? | No. If theme or facts cases fail in VR-T2 because of nicknames, add it there. |
| VR Q6 | Should Worlds ignore vectors in files and always make its own? Files from the Windows app were made with a different copy of the model than Worlds uses. | Leave as it is; it fades out as files lose their vectors |
