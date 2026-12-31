# TechieRag — Developer Guide

| | |
|---|---|
| App | TechieRag |
| Kind | library |
| Size | Small |
| Phase | 3 of 3 |
| Verified on | 2026-11-13 |
| Date | 2026-11-13 |

This guide maps the eight public surfaces phase 3 changed to the code that serves them, read at file and line on 2026-10-06 and re-read on 2026-10-07 and 2026-10-08: workspace pinning and testing, connector run results, document replace on re-ingest, the tool registry, storage defaults, flow step names and model use, the local model fit check, and model routing (REQ-RAG-114 to REQ-RAG-127, BRD-174 to BRD-187; routing extended 2026-10-11 by REQ-RAG-130 to REQ-RAG-133). Added 2026-11-08: PostgreSQL end to end, the host data skill and image generation (REQ-RAG-152 to REQ-RAG-157). Updated 2026-11-11 for Sevak's 9 November report (TechieRag 1.1.10): the host data skill entry, and a new entry for Claude sampling options and tool requests written as text (REQ-RAG-158 to REQ-RAG-160, whose rows are in the phase-1 checklist); the Anthropic and agent-loop line numbers in other entries were re-read. Updated 2026-11-13 for Sevak's TR-RAG-059 and TR-RAG-060 and AstroLyfe's TR-RAG-001 (still TechieRag 1.1.10): a new entry for the vector index, usage by day and the model folder (REQ-RAG-161 to REQ-RAG-163, rows in the phase-1 checklist), and the PostgreSQL entry re-read. Later the same day: a new entry for Claude prices (REQ-RAG-164, Sevak TR-RAG-064). The other entries' files did not change that day except `TechieRagBuilder.cs`, whose lines moved by one or two; search for the function named. Phase-1 services are in `docs/TechieRag-DevGuide.md`, phase-2 services in `docs/TechieRag-P2-DevGuide.md`.

No sample calls any phase-3 surface: the probe (`samples/TechieRag.Probe`) only embeds, stores, searches and generates. So every entry is `static-only (unconfirmed)` at runtime. What was run on 2026-10-06 is the build (`bash .tfcore/utils/tf-build.sh`: PASS, rung 2, 0 warnings) and each requirement's tests, one filter per id (`~/.dotnet/dotnet test tests/TechieRag.Tests/TechieRag.Tests.csproj --no-build --filter "DisplayName~REQ-RAG-<id>"`): 53 tests, 0 failed. On 2026-10-07 the Sevak fixes (TR-RAG-049 in storage defaults, TR-RAG-047 as the new local model entry) were built and verified: build PASS, every test project run on its own, 0 failed. The other entries' file and line references were re-checked against the code that day and still hold. Each entry gives its counts. The images are the July 2026 screens of the sample application of that time (TechieDesk, now Sevak, in its own repository); they predate phase 3 and show where a host would use the surface, not the change itself. Line numbers are as of "Verified on"; when a line has moved, search for the function named in the same row.

## Architecture cheat-sheet

```mermaid
flowchart LR
  Host["Host application"] --> DI["AddTechieRag / TechieRagBuilder"]
  DI --> Client["TechieRagClient : ITechieRag"]
  DI --> IWM["IWorkspaceManager (stand-in or WorkspaceManager)"]
  IWM --> Client
  Client --> Store["IVectorStore.SearchDocumentsAsync (Sqlite, Pg, Qdrant)"]
  Host --> Ingest["IngestConnectorAsync"] --> Runner["ConnectorRunner"]
  Ingest --> Client
  Runner --> Mime["MimeParser (EmailConnector)"]
  DI --> Data["DataRoot: data/<app>/techierag.db"]
  Host --> Flow["FlowNodeCatalog / FlowDefinition"]
  Host --> Tools["ToolRegistry"] --> Loop["AgentLoopRunner"]
  Host --> Fit["LocalLlmProvider.IsRuntimeAvailable, LocalModel.EstimateRequiredMemoryBytes, AvailableMemory.Read"]
  Fit --> Gate["MemoryGate before the download"] --> Store2["LocalModelStore.EnsureAsync"]
  Host --> Route["LlmProviderFactory.ListModelsAsync / CreateForModel(endpoint)"] --> Lister["LlmModelLister"]
```

| Layer | Project or folder | What lives here |
|---|---|---|
| Public entry points | `src/TechieRag/ITechieRag.cs`, `TechieRagBuilder.cs`, `DependencyInjection/` | keyed `IngestTextAsync`, `UseSqliteVec()`, the `IWorkspaceManager` registration |
| Workspaces | `src/TechieRag/Services/WorkspaceManager.cs`, `Abstractions/IWorkspaceManager.cs` | pinned retrieval, the test seam |
| Search | `src/TechieRag/TechieRagClient.cs`, `Models/SearchOptions.cs`, `VectorStores/` | document-set search, rerank resolution |
| Connectors | `src/TechieRag/Connectors/`, `Connectors/Email/` | partial run results, item outcomes, mail parse notes |
| Storage defaults | `src/TechieRag/Models/DataRoot.cs`, `Persistence/Sqlite*Store.cs` | the per-app database location |
| Tools and flows | `src/TechieRag/Services/ToolRegistry.cs`, `Orchestration/` | tool replace, step names, model use |
| Model routing | `src/TechieRag/Llm/LlmProviderFactory.cs`, `Llm/LlmModelLister.cs` | model listing, the per-call endpoint |
| Local model fit check | `src/TechieRag.Local/` (`LocalLlmProvider.cs`, `LocalModel.cs`, `AvailableMemory.cs`, `LocalModelStore.cs`) | the pre-download reads, the early memory refusal, per-provider progress |
| Tests | `tests/TechieRag.Tests`, `tests/TechieRag.Local.Tests`, `tests/TechieRag.Agents.Tests` | the phase-3 test files named per entry, plus the shared overload check (`PublicApi/OverloadShapeCheck.cs`, linked into all three) |

## Screen-by-screen code map

### Workspace pinning and testing: `WorkspaceManager`, `IWorkspaceManager` (`TechieRag`)

![Sevak's chat screen, July 2026: a workspace answer whose context holds the pinned documents; it predates phase 3](screenshots/TechieRag/chat.png)

REQ-RAG-114, REQ-RAG-115, REQ-RAG-116. Covered by `tests/TechieRag.Tests/Services/WorkspacePinnedRetrievalTests.cs`.

**Runtime:** `static-only (unconfirmed)`; tests run 2026-10-06: REQ-RAG-114 4 passed, REQ-RAG-115 4 passed, REQ-RAG-116 3 passed.

**Call chain:** `WorkspaceManager.AskAsync` / `BuildContextAsync` → `ComposeContextAsync` → `ResolveScopeAsync` → `SearchInScopeAsync` → `CollectPinnedChunksAsync` → `TechieRagClient.SearchAsync(question, SearchOptions { DocumentFilters, Rerank })` → `ResolveRerank` → `IEmbeddingProvider.EmbedAsync` → `IVectorStore.SearchDocumentsAsync` (SQLite `DocumentId IN (...)`, Postgres `= ANY`, Qdrant `Should`) → `ApplyRerankAsync` when on → `ApplyContextBudget`. Stand-in: `AddTechieRag` → `TryAddSingleton<IWorkspaceManager>(ITechieRag.GetWorkspaceManager())`.

`CollectPinnedChunksAsync` sends every in-scope pinned id down as `DocumentFilters`, so five pinned documents cost one embedding and one store query. It asks for ids × 3 × 5 chunks, groups by document and keeps 3 each. A pinned document that won no slot is searched alone as a fallback, so it stays in context (BRD-44). Both searches pass `Workspace.RerankEnabled`, so the workspace switch decides reranking for pinned results in both directions, never the library default.

`IVectorStore.SearchDocumentsAsync` is a default interface method that loops per document; the three built-in stores override it with one filtered query. `IWorkspaceManager` mirrors `WorkspaceManager`'s public members; `GetWorkspaceManager()` still returns the concrete type (owner decision 2026-10-06), and `TryAdd` keeps a stand-in the host registered first.

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TechieRag/Services/WorkspaceManager.cs:711` | `CollectPinnedChunksAsync` | `pinnedIds` | distinct in-scope pinned ids; empty returns at line 709 |
| `src/TechieRag/Services/WorkspaceManager.cs:716` | `CollectPinnedChunksAsync` | `TopK`, `Rerank` | `pinnedIds.Count × 15`; `workspace.RerankEnabled` (line 718) |
| `src/TechieRag/Services/WorkspaceManager.cs:729` | `CollectPinnedChunksAsync` | `byDocument.TryGetValue` | true for every id in the usual case; false runs the fallback search |
| `src/TechieRag/TechieRagClient.cs:479` | `SearchAsync` | `options.DocumentFilters` | non-empty takes `SearchDocumentsAsync`; else `SearchAsync` with `DocumentFilter` |
| `src/TechieRag/VectorStores/SqliteVecStore.cs:389` | `ScoreAllChunks` | `sql` | `... AND DocumentId IN (?1, ..., ?n)` |
| `src/TechieRag/DependencyInjection/ServiceCollectionExtensions.cs:87` | `AddTechieRag` | the registered `IWorkspaceManager` | the host's stand-in when registered first, else the client's `WorkspaceManager` |

**Calculations on this service:** pinned `TopK` = pinned ids × `PinnedChunksPerDocument` (3) × `OversampleFactor` (5) (`WorkspaceManager.cs:47-48`, `:716`); `fetchCount` = max(topK, `Rerank.CandidateCount`) when reranking (`TechieRagClient.cs:476`).

### Connector run results: `ConnectorRunner`, `ConnectorItemFailure`, `MimeParser` (`TechieRag`)

![Sevak's ingestion screen, July 2026: where a host shows a sync's results; it predates phase 3](screenshots/TechieRag/ingestion.png)

REQ-RAG-117, REQ-RAG-118, REQ-RAG-119. Covered by `Connectors/ConnectorPartialRunTests.cs` and `Connectors/Email/MailParseNotesTests.cs`.

**Runtime:** `static-only (unconfirmed)`; tests run 2026-10-06: REQ-RAG-117 6 passed, REQ-RAG-118 5 passed, REQ-RAG-119 5 passed.

**Call chain:** `ConnectorIngestionExtensions.IngestConnectorAsync` → `ConnectorRunner.RunAsync` → `RunCoreAsync` → `IDataConnector.ListAsync` → size check → `IDataConnector.FetchAsync` (`EmailConnector.FetchAsync` → `MimeParser.Parse` → `ReadPart` → `AddNote`) → `onDocument` → `ITechieRag.IngestTextAsync`; on cancel `catch OperationCanceledException` → `BuildPartialResult` → `throw ConnectorRunCanceledException`; on failure `ConnectorException.PartialResult` set → rethrow; both re-wrapped by `IngestConnectorAsync` with `PartialIngestion`.

A cancelled run throws `ConnectorRunCanceledException`, an `OperationCanceledException`, so existing cancel handling still catches it; `PartialResult` holds the documents, failures and sync state so far. A run that fails part-way puts the same on `ConnectorException.PartialResult`. The partial sync keeps the previous run's `LastRunUtc`, since advancing it would hide unreached items, and keeps every item version finished this run, so the next run sees them as unchanged. Nothing is pruned.

`ConnectorItemFailure.Outcome` is `Failed` by default; an over-size item and an item with no text are `Skipped`. The size reason is built with the invariant culture: digits, no separator. `BuildMetadata` and `ConnectorDocumentKey` are public.

`MimeParser` records a part nested past `MaxNestingDepth` (10) as `MailParseCodes.NestingTooDeep`, and an attachment past 1,000 as `AttachmentLimitReached`, on `ParsedMailMessage.Notes`, at most 100 notes.

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TechieRag/Connectors/ConnectorRunner.cs:194` | `RunCoreAsync` | the `Reason` string | `Skipped: <size> bytes exceeds the <max>-byte limit for one item.`, plain digits; `Outcome` `Skipped` (198) |
| `src/TechieRag/Connectors/ConnectorRunner.cs:264` | `RunCoreAsync` | `sync.ItemVersions[item.Id]` | set only after a successful fetch and hand-over |
| `src/TechieRag/Connectors/ConnectorRunner.cs:294` | `RunCoreAsync` (cancel catch) | `fetchedCount` | items finished before the cancel; 3 in the acceptance case |
| `src/TechieRag/Connectors/ConnectorRunner.cs:358` | `BuildPartialResult` | `LastRunUtc` | `previousSync?.LastRunUtc`, never now |
| `src/TechieRag/Connectors/ConnectorIngestionExtensions.cs:87` | `IngestConnectorAsync` | `PartialIngestion` | ids ingested so far, run failures then ingestion skips, partial sync |
| `src/TechieRag/Connectors/Email/MimeParser.cs:301` | `ReadPart` | `depth` | above 10 adds a `NestingTooDeep` note (303) and returns |

**Calculations on this service:** none beyond counting; the note's `PartName` is the decoded file name, else the media type, else `(unlabelled)` (`MimeParser.cs:279-283`).

### Document replace on re-ingest: `ITechieRag.IngestTextAsync(text, name, sourceKey, metadata)` (`TechieRag`)

![Sevak's text ingestion screen, July 2026: the text path a keyed re-ingest replaces through; it predates phase 3](screenshots/TechieRag/text-ingestion.png)

REQ-RAG-120. Covered by `Ingestion/KeyedTextIngestionTests.cs`.

**Runtime:** `static-only (unconfirmed)`; tests run 2026-10-06: REQ-RAG-120 6 passed.

**Call chain:** `TechieRagClient.IngestTextAsync(text, documentName, sourceKey, metadata)` → `IngestTextCoreAsync` → `DocumentIdForKey(sourceKey)` → `TextChunker.ChunkText` → `EmbedAndStampAsync` → `IVectorStore.DeleteByDocumentAsync(documentId)` → `IVectorStore.UpsertBatchAsync`. Connectors: `IngestConnectorAsync` → `ConnectorDocumentKey(connector, item)` → the same overload.

The new overload sits beside the old one; a null or empty key behaves exactly like it, with a fresh GUID. With a key, the document id is a GUID built from the SHA-256 of `techierag-source-key:<key>`, so every call with that key addresses one document and its workspace memberships survive. The new text is chunked and embedded first; only then are the old chunks deleted and the new ones stored, so a failed embedding leaves the earlier copy rather than nothing. The key is stamped on each chunk as `DocumentMetadataKeys.SourceKey`.

`ITechieRag` carries a default implementation for third-party clients: it lists documents, deletes those whose `SourceKey` matches, then ingests with the key in the metadata. That order deletes before embedding, and the id is not stable.

Connector ingestion passes `connector:<source type>:<source name>:<item id>`, not the bare item id, so two connectors with an item called `INBOX/1` never replace each other.

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TechieRag/TechieRagClient.cs:253` | `IngestTextAsync` (keyed) | `sourceKey` | null for empty, otherwise unchanged |
| `src/TechieRag/TechieRagClient.cs:285` | `IngestTextCoreAsync` | `documentId` | same GUID for the same key on every call and process |
| `src/TechieRag/TechieRagClient.cs:332` | `IngestTextCoreAsync` | `chunk.Metadata["SourceKey"]` | the caller key |
| `src/TechieRag/TechieRagClient.cs:351` | `IngestTextCoreAsync` | `DeleteByDocumentAsync(documentId)` | reached only after `EmbedAndStampAsync` returned |
| `src/TechieRag/ITechieRag.cs:74` | `IngestTextAsync` (default) | `stored` | the listed document's `SourceKey`; equal to the key means deleted (77) |
| `src/TechieRag/Connectors/ConnectorIngestionExtensions.cs:130` | `ConnectorDocumentKey` | the return | `connector:Email:<name>:<item id>` for a mail item |

**Calculations on this service:** `DocumentIdForKey` (`TechieRagClient.cs:260`): the first 16 bytes of SHA-256(`"techierag-source-key:" + key`) as a GUID.

### Tool registry: `ToolRegistry.Register` (`TechieRag`)

![Sevak's tool demo screen, July 2026: a tool-calling loop whose tool list the registry supplies; it predates phase 3](screenshots/TechieRag/tool-demo.png)

REQ-RAG-121. Covered by `Services/ToolRegistryReplaceTests.cs`.

**Runtime:** `static-only (unconfirmed)`; tests run 2026-10-06: REQ-RAG-121 3 passed.

**Call chain:** `ToolRegistry.Register(name, description, parametersSchema, handler)` (the synchronous overload wraps its delegate and calls it) → `definitions.FindIndex` (case-insensitive) → replace in place or `Add` → `handlers[name] = handler`. At answer time: `AgentLoopRunner.BuildToolOptions` → `LlmCompletionOptions.Tools = toolHandler.ToolDefinitions` → the provider's tool list; `ToolRegistry.ExecuteToolAsync` → `handlers.TryGetValue`.

Before phase 3 a second registration replaced the handler but appended a second definition, so the model saw the name twice with the stale description. Now `Register` looks for an existing definition by name, ignoring case like the handler dictionary, and overwrites it at the same index, so the tool keeps its place in `ToolDefinitions` and the description the model reads belongs to the handler that runs. A new name is appended.

`ToolDefinitions` is the live list, not a copy; `GuardedToolHandler` and `CompositeToolHandler` read through it, so they see the replacement too.

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TechieRag/Services/ToolRegistry.cs:57` | `Register` | `existing` | −1 on the first registration; the earlier index on a repeat, any case |
| `src/TechieRag/Services/ToolRegistry.cs:60` | `Register` | `definitions[existing]` | the new description and schema |
| `src/TechieRag/Services/ToolRegistry.cs:67` | `Register` | `handlers.Count` | unchanged on a repeat (case-insensitive key) |
| `src/TechieRag/Services/AgentLoopRunner.cs:267` | `BuildToolOptions` | `Tools` | each registered name once |
| `src/TechieRag/Services/ToolRegistry.cs:90` | `ExecuteToolAsync` | `handler` | the last registered delegate for that name |

**Calculations on this service:** none.

### Storage defaults: `DataRoot`, `UseSqliteVec()`, `WithPersistence(provider, connectionString = null, defaultUserId)` (`TechieRag`)

![Sevak's settings screen, July 2026: where a host would otherwise name a database folder; it predates phase 3](screenshots/TechieRag/settings.png)

REQ-RAG-122. Covered by `Persistence/DefaultDatabaseLocationTests.cs`, `Persistence/PersistenceOverloadTests.cs` and `PublicApi/OverloadShapeTests.cs` (Sevak TR-RAG-049, 2026-10-07).

**Runtime:** `static-only (unconfirmed)`; tests run 2026-10-07: REQ-RAG-122 19 passed (18 in `TechieRag.Tests`, 1 in `TechieRag.Agents.Tests`).

**Call chain:** `TechieRagBuilder.UseSqliteVec()` → `UseVectorStoreAtDefaultLocation` → `Build` → `CreateVectorStore` → `config.VectorStore.IsConnectionStringSet` false → `DataRoot.ResolveDefaultConnectionString(logger)` → `ResolveDefaultDatabasePath` → `ResolveDatabasePath(Environment.CurrentDirectory, logger, createDirectory: true)` → `AppDirectory` → `Current` → `BesideModelRoot(ModelRoot.Current)` → `new SqliteVecStore`. Persistence: `WithPersistence(Sqlite, connectionString: null, defaultUserId)` (or the one-argument `WithPersistence(Sqlite)`) → `CreateWorkspaceStore` → `RequirePersistenceConnectionString` → the same resolver. Configuration: `TechieRagConfigMapper` → `UseVectorStoreAtDefaultLocation` or `WithPersistence(Sqlite, connectionString: null, defaultUserId)` when no connection string is given.

Resolution follows the models' order: a folder set with `DataRoot.Set`, else `data` beside `ModelRoot.Current` (so `ModelRoot.Set` or `TECHIERAG_MODEL_ROOT` move data too), else `<LocalApplicationData>/TechieRag/data` (iOS and Catalyst: `<home>/Library/Application Support/TechieRag/data`). The database is `<root>/<app name>/techierag.db`; the app name is `SetAppName`'s value, else the entry assembly name. An existing `techierag.db` in the run folder wins, with a warning naming the folder; nothing is moved. An explicit path or connection string, including `UseSqliteVec("x.db")`, is used as given. `DataRoot.DefaultDatabasePath` returns the location without creating or logging.

**One persistence method (TR-RAG-049).** 1.1.2's `WithPersistence(StoreProvider, string defaultUserId)` captured every existing `WithPersistence(provider, "Data Source=…")`, turning the connection string into a user id, so it is removed. The connection string is now optional: null means the per-app default (SQLite only). `IsConnectionStringSet` is public. `PublicOverloadsNeverGiveOneCallTwoMeanings` fails on any overload pair with the same argument types under different names.

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TechieRag/Models/DataRoot.cs:49` | `Current` | `configured` | the `DataRoot.Set` path, else `…/TechieRag/data` |
| `src/TechieRag/Models/DataRoot.cs:73` | `AppName` | `entry` | the entry assembly name, invalid characters as `_` |
| `src/TechieRag/Models/DataRoot.cs:154` | `ResolveDatabasePath` | `File.Exists(legacy)` | false for a new app; true logs the warning (156) and returns the run-folder file |
| `src/TechieRag/Models/DataRoot.cs:168` | `ResolveDatabasePath` | the return | `<data root>/<app name>/techierag.db`, folder created |
| `src/TechieRag/TechieRagBuilder.cs:1091` | `CreateVectorStore` | `IsConnectionStringSet` | false for `UseSqliteVec()`; true keeps the caller's string |
| `src/TechieRag/TechieRagBuilder.cs:961` | `RequirePersistenceConnectionString` | `config.Persistence.Provider` | `Sqlite` with no string resolves the default; others throw (966) |
| `src/TechieRag/TechieRagBuilder.cs:739` | `WithPersistence` | `connectionString` | the caller's string for a two-argument call; null only when named or omitted, and then `provider` must be `Sqlite` |
| `src/TechieRag/TechieRagConfig.cs:229` | `IsConnectionStringSet` | `connectionString` field | null until set; the getter (221) then returns the per-app default |
| `tests/TechieRag.Tests/PublicApi/OverloadShapeCheck.cs` | `FindConflictingArity` | `sameTypes`, `differentNames` | never both true for one arity in a shipped assembly |

**Calculations on this service:** `BesideModelRoot` (`DataRoot.cs:182`): the model root's parent plus `data`.

### Flow step names and model use: `FlowNodeCatalog.CreateNode`, `FlowDefinition.UsesLanguageModel` (`TechieRag`)

![Sevak's LLM playground, July 2026: the configured model a flow with an Agent step needs; it predates phase 3](screenshots/TechieRag/llm-playground.png)

REQ-RAG-123, REQ-RAG-124. Covered by `Orchestration/FlowStepNameAndModelUseTests.cs`.

**Runtime:** `static-only (unconfirmed)`; tests run 2026-10-06: REQ-RAG-123 3 passed, REQ-RAG-124 4 passed.

**Call chain:** `FlowNodeCatalog.CreateNode(kind, id, stepName)` (the two-argument overload passes null) → `Describe(kind).DisplayName` when the name is blank → `new FlowNode { Id, Kind, Name }`. Model use: `FlowDefinition.UsesLanguageModel()` → `GetLanguageModelSteps()` → `FlowNodeCatalog.Kinds` → `FlowNodeKindDescriptor.UsesLlm`.

`CreateNode` gained an optional step name. The library has no localisation, so its default name is the catalogue's English `DisplayName`; the doc comment tells a host to pass its own, localized name. A blank name falls back to the English one. The id rule is unchanged: the given id, or `<kind>-<guid>` cut to 24 characters.

`GetLanguageModelSteps()` returns, in declaration order, the nodes whose kind the catalogue marks `UsesLlm`; only `Agent` is marked (`FlowNodeCatalog.cs:123`), while `Tool`, `Condition`, `Handoff` and `Terminal` are not. `UsesLanguageModel()` is true when that list is not empty. Both are methods rather than properties so `FlowSerializer` never writes them into saved flow JSON, and they read the same flag the palette shows, so a host can decide whether a flow needs a configured model or may run offline.

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TechieRag/Orchestration/FlowNodeCatalog.cs:214` | `CreateNode(kind, id)` | `stepName` passed on | null, so the English display name |
| `src/TechieRag/Orchestration/FlowNodeCatalog.cs:231` | `CreateNode(kind, id, stepName)` | `Name` | the host's step name; blank gives `Describe(kind).DisplayName` |
| `src/TechieRag/Orchestration/FlowNodeCatalog.cs:229` | `CreateNode` | `Id` | the given id, else `agent-<guid>` cut to 24 characters |
| `src/TechieRag/Orchestration/FlowDefinition.cs:113` | `GetLanguageModelSteps` | the list | every `Agent` node; empty for a flow of tools and conditions |
| `src/TechieRag/Orchestration/FlowDefinition.cs:119` | `UsesLanguageModel` | the return | true with one Agent step |

**Calculations on this service:** none.

### Local model fit check: `LocalLlmProvider.IsRuntimeAvailable`, `LocalModel.EstimateRequiredMemoryBytes`, `AvailableMemory.Read` (`TechieRag.Local`)

![The probe's local-model screen on Mac Catalyst, September 2026: the load and generate path whose memory check now runs before the download; it predates this change](screenshots/TechieRag/probe-maccatalyst-generate.png)

REQ-RAG-125 (Sevak TR-RAG-047, added 2026-10-07). Covered by `tests/TechieRag.Local.Tests/PreDownloadFitTests.cs`.

**Runtime:** `static-only (unconfirmed)`: the probe (`LocalProbeRunner.cs`) loads and generates but calls none of the new reads. In the tests on Linux x64 the reads ran for real (`IsRuntimeAvailable` true, `AvailableMemory.Read()` above zero). Tests run 2026-10-07: REQ-RAG-125 10 passed (6 Local, 4 reference checks).

**Call chain:** `IsRuntimeAvailable` → `LocalRuntimeSelector.IsSupported`; `EstimateRequiredMemoryBytes` → variant `DownloadBytes` (or `FolderBytes`) → context size → `EstimateMemoryBytes`. Load: `LoadAsync` → `Resolve` → `IsOnDisk` false → `MemoryGate.Ensure` → `LocalModelStore.EnsureAsync` → `RequireTermsAsync` → `DownloadReportingAsync` → `ModelDownloadService.DownloadAsync` → `VerifyAsync` → `ApplyGenAiConfig` (Hugging Face) → `MemoryGate.Ensure` again → `runtime.Load`.

The reads are the ones the load uses, so a host's answer and the load agree. With files missing, the memory check runs before the terms and the first request. The later check stays: a Hugging Face model's cache size arrives in its `genai_config.json`, so its early estimate is a lower bound. A model on disk is checked once, as before.

`DownloadProgress` subscribes to the shared `ProgressChanged` only during this download, forwards events carrying this model's id, and reports copies (the service mutates one object). Downloads run one at a time, so the id separates them.

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TechieRag.Local/LocalLlmProvider.cs:113` | `IsRuntimeAvailable` | the return | false on an Intel Mac or in a browser; true on Windows and Linux x64/Arm64, Apple-silicon macOS, Android, iOS, Mac Catalyst |
| `src/TechieRag.Local/LocalModel.cs:377` | `EstimateRequiredMemoryBytes` | `weightBytes` | the catalogue variant's bytes; null for an unresolved Hugging Face model or a missing host folder |
| `src/TechieRag.Local/LocalModel.cs:391` | `EstimateRequiredMemoryBytes` | the return | weights + `KvBytesPerToken` × context + 256 MB (`RuntimeOverheadBytes`, line 29) |
| `src/TechieRag.Local/LocalLlmProvider.cs:196` | `LoadAsync` | `Model.EstimateMemoryBytes(...)` | reached only when `IsOnDisk` (194) is false; throws `LocalModelMemoryException` before line 201 when short |
| `src/TechieRag.Local/LocalLlmProvider.cs:206` | `LoadAsync` | `available` | the second check, with the full estimate after the download |
| `src/TechieRag.Local/LocalModelStore.cs:173` | `DownloadReportingAsync` (`Forward`) | `changed.ModelName` | this model's id; any other name is not reported |
| `src/TechieRag.Local/LocalModelStore.cs:186` | `DownloadReportingAsync` | the handler | removed in `finally`, so a later download of another model never reaches this provider's option |
| `src/TechieRag.Local/AvailableMemory.cs:28` | `Read` | the return | Linux and Android `MemAvailable`; Windows available physical memory; iOS `os_proc_available_memory()`; null when unreadable |

**Calculations on this service:** required bytes = weight bytes + `KvBytesPerToken` × context size + 256 MB (`LocalModel.cs:348`); context size = the asked size, else 2,048 on a phone and 4,096 elsewhere, never above `ContextLength` (`LocalModel.cs:385`).

### Local picture reading: `LocalModel.ReadsImages`, `LocalLlmProvider` as `IMultimodalLlmProvider` (`TechieRag.Local`)

![The fixed calendar page the live tests send to Phi-3.5 vision on this laptop, 2026-11-05; the model returned each meeting as "HH:MM - title"](screenshots/TechieRag/local-picture-calendar-page.png)

REQ-RAG-145 to REQ-RAG-151 (owner, 2026-11-05). Covered by `tests/TechieRag.Local.Tests/LocalPictureReadingTests.cs` and the live `tests/TechieRag.Local.Tests/Live/LiveVisionTests.cs`.

**Runtime:** live on this laptop's processor (WSL, Linux x64), 2026-11-05. The library downloaded Phi-3.5 vision (3.2 GB), checked every file and loaded it in 3 min 45 s. The calendar page in `tests/TechieRag.Local.Tests/Fixtures/calendar-page.png` came back as every meeting's time and title, in about 6 minutes.

**Sample: a picture in, text out, on the local provider.** The same `ChatImage` and `ChatMessage.UserWithImages` code goes to a hosted provider unchanged. The test `REQ-RAG-149 LiveDevGuideSamplePictureInTextOut` runs these lines.

```csharp
using var llm = new LocalLlmProvider(new LocalLlmOptions
{
    ReadsImages = true,   // no model named: Phi-3.5 vision on a desktop
    TermsAccepted = true, // the user accepted the model's MIT licence earlier
    ContextSize = 3072    // a page-sized picture takes about 2,000 tokens
});

var picture = await File.ReadAllBytesAsync(CalendarPicturePath());
var turn = ChatMessage.UserWithImages(
    "Describe this picture in two sentences.",
    ChatImage.FromBytes(picture, "image/png"));

var reply = await llm.ChatAsync([turn], new LlmCompletionOptions { MaxTokens = 120 });
Console.WriteLine(reply.Content);
```

**Call chain:** `ChatAsync` → `StreamCoreAsync` → `CollectImages` → `RefuseImagesIfUnreadable` (before the load) → `LoadCoreAsync` (a `RequiresGpu` model is refused here, before any download) → `RefuseImagesIfUnreadable` (again, for a model read from disk) → `ChatTemplateFormatter.Format` with `ImagePromptMarker` → `OnnxGenAiModel.GenerateAsync(prompt, images, …)` → `MultiModalProcessor.ProcessImages` → `Generator.SetInputs`.

A picture's tokens depend on its size, so the engine counts them after it has read the picture. The provider's check before that counts each picture at its fewest tokens. A prompt the engine finds too long comes back as `LocalPromptTooLongException`. Several pictures are written to a private temporary folder and deleted at once, because the engine's managed API loads only one picture from memory. A picture given as a web address is refused, because nothing is fetched.

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TechieRag.Local/LocalModel.cs:336` | `ReadsImages` | the return | true for Phi-3.5 vision and Phi-4 multimodal; from `genai_config.json` for folder and Hugging Face models |
| `src/TechieRag.Local/LocalModel.cs:519` | `DefaultFor(isPhone, readsImages)` | the return | `Phi35VisionInstruct` on a desktop; throws on a phone |
| `src/TechieRag.Local/LocalLlmProvider.cs:174` | `SupportsInput` | `Model.ReadsImages` | the same answer as the catalogue |
| `src/TechieRag.Local/LocalLlmProvider.cs:257` | `LoadCoreAsync` | `variant.RequiresGpu` | true for Phi-4 multimodal, which throws before the terms and the download |
| `src/TechieRag.Local/LocalLlmProvider.cs:596` | `StreamCoreAsync` | `promptTokens` | text tokens + 145 per picture (the lower bound) |
| `src/TechieRag.Local/LocalLlmProvider.cs:790` | `RefuseImagesIfUnreadable` | `Model.ReadsImages` | false throws `LocalModelInputNotSupportedException` naming the model |
| `src/TechieRag.Local/Runtime/OnnxGenAiModel.cs:140` | `GenerateAsync` (pictures) | `lastImagePromptTokens` | the engine's count, 1,975 for the calendar page with the live prompt |
| `src/TechieRag.Local/ChatTemplateFormatter.cs:171` | `TextOf` | the marker | `<|image_1|>` where the first picture sat |

**Calculations on this service:** memory for Phi-3.5 vision = 3,220,612,860 bytes of weights + 393,216 × context + 256 MB. That is about 4.7 GB at a 3,072-token context.

### Local model lifetime: `LocalLlmProvider.Dispose`, `DisposeAsync` (`TechieRag.Local`)

![The probe's local-model screen on Mac Catalyst, September 2026: the generate path a dispose now cancels safely; it predates this change](screenshots/TechieRag/probe-maccatalyst-generate.png)

REQ-RAG-129 (Sevak TR-RAG-053, added 2026-10-11). Covered by `tests/TechieRag.Local.Tests/LocalProviderDisposeTests.cs`.

**Runtime:** `static-only (unconfirmed)`: no sample disposes during a call. A scratch console app ran Sevak's case on 2026-10-11 with qwen2.5-0.5b on the real engine: one call generating, two queued, then `DisposeAsync`, five rounds each on Linux and Windows. Every call ended with `ObjectDisposedException` (one Windows call had finished first), the memory was freed 0.15 to 0.43 s later, and the process stayed alive. Phi-3, the model in Sevak's crash, did not fit the Windows laptop's free memory that day. Tests run 2026-10-11: REQ-RAG-129 4 passed, 20 repeat runs clean.

**Call chain:** a call: `StreamCoreAsync` → `Enter` (counts the call; refused once disposed) → `LoadCoreAsync` → `generateGate.WaitAsync` → `GenerateAsync` pieces, the flag checked after every await and every yield → `Exit`. Dispose: `Dispose` → flag set under `lifetimeLock` → `lifetime.Cancel()` → `ReleaseNative` now if no call is inside, else from the last `Exit`.

The token a call passes down links the caller's token with `lifetime`. A cancellation that comes from the dispose becomes `ObjectDisposedException` in `WhileAliveAsync`; one from the caller stays `OperationCanceledException`. A native token step cannot be interrupted, so the model waits for it rather than being freed under it. `OnnxGenAiModel` also refuses every member after its own dispose, as a second guard.

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TechieRag.Local/LocalLlmProvider.cs:503` | `StreamCoreAsync` | `activeCalls` | one more for each call inside |
| `src/TechieRag.Local/LocalLlmProvider.cs:404` | `Dispose` | `lifetime.IsCancellationRequested` | true; queued calls wake with `ObjectDisposedException` |
| `src/TechieRag.Local/LocalLlmProvider.cs:434` | `Exit` | `releaseNow` | true only for the last call leaving a disposed provider |
| `src/TechieRag.Local/LocalLlmProvider.cs:450` | `ReleaseNative` | `loaded` | disposed once, then null |
| `src/TechieRag.Local/LocalLlmProvider.cs:535` | `StreamCoreAsync` | `disposed` | checked after each token, before the model is used again |

**Calculations on this service:** none.

### Model routing: `LlmProviderFactory.ListModelsAsync`, `CreateForModel(…, endpoint)` (`TechieRag`)

![Sevak's LLM settings screen, July 2026: where a host lists a service's models and names its address; it predates this change](screenshots/TechieRag/llm-settings.png)

REQ-RAG-126, REQ-RAG-127 (Lekhak TR-RAG-004 and TR-RAG-005, added 2026-10-08). Covered by `tests/TechieRag.Tests/Llm/ModelListingAndEndpointTests.cs`.

**Runtime:** `static-only (unconfirmed)`: no sample lists models or passes an endpoint. The tests run both calls end to end against a loopback HTTP server. Tests run 2026-10-08: REQ-RAG-126 6 passed, REQ-RAG-127 3 passed.

**Call chain:** listing: `ListModelsAsync(route)` → `ListModelsAsync(connector)` → `WithEndpoint(connector, endpoint)` → `LlmModelLister.ListAsync` → key check → path by `Source` → `GET` → `LlmHttpGuard.EnsureSuccessAsync` → `ReadOpenAIModels` or `ReadOllamaModels` → distinct, sorted. Provider: `CreateForModel(…, endpoint)` → `ModelRouter.Require` → `WithEndpoint(route, endpoint)` → `Create`.

LM Studio answers `v1/models`, an OpenAI-compatible connector `models` under its own base path (so Groq's `/openai/v1` stays), Ollama `api/tags`, and an Anthropic or Anthropic-compatible connector `v1/models` with `x-api-key` (since 2026-10-11, REQ-RAG-130). A refusing or unreachable server throws; an empty list only ever means the server listed nothing. Gemini, subscription and in-process connectors throw `NotSupportedException`.

`CreateForModel` has two overloads. The new one ends with an optional `endpoint`. The 1.1.2 five-argument shape is kept with no defaults and hidden from IntelliSense, so code compiled against it still binds and every shorter call reaches the new one. `PublicOverloadsNeverGiveOneCallTwoMeanings` passes because both use the same names for the same positions.

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TechieRag/Llm/LlmProviderFactory.cs:119` | `CreateForModel` | `endpoint` | null keeps the catalog endpoint; a URL replaces it |
| `src/TechieRag/Llm/LlmProviderFactory.cs:213` | `WithEndpoint` | `uri.Scheme` | `http` or `https`; anything else throws `ArgumentException` |
| `src/TechieRag/Llm/LlmModelLister.cs:43` | `ListAsync` | `path` | `v1/models` (LM Studio), `models` (OpenAI-compatible), `api/tags` (Ollama) |
| `src/TechieRag/Llm/LlmModelLister.cs:54` | `ListAsync` | `request.RequestUri` | the endpoint plus the path, base path kept |
| `src/TechieRag/Llm/LlmModelLister.cs:79` | `ListAsync` | `response.StatusCode` | 2xx; 429 raises `LlmRateLimitException`, others `LlmHttpException` with the service's message (REQ-RAG-134) |
| `src/TechieRag/Llm/LlmModelLister.cs:65` | `ListAsync` | the return | the ids, distinct and sorted ordinally |

**Calculations on this service:** none.

### Generic routes, Venice and the connector list: `openai-compatible/`, `anthropic-compatible/`, `venice/`, `LlmConnectorCatalog.Describe()` (`TechieRag`)

![Sevak's LLM settings screen, July 2026: where a host shows the route hint and the Base URL field; it predates this change](screenshots/TechieRag/llm-settings.png)

REQ-RAG-130, REQ-RAG-131, REQ-RAG-132, REQ-RAG-133 (owner report from Lekhak's provider page, added 2026-10-11). Covered by `tests/TechieRag.Tests/Llm/GenericRoutesAndVeniceTests.cs`.

**Runtime:** `static-only (unconfirmed)`: no sample uses these routes, and no Venice or GLM key was on this machine, so no live chat ran. The tests send real HTTP to a loopback server under a base path. Venice's public `GET /api/v1/models` was called live on 2026-10-11: 130 text models, 125 with function calling, `zai-org-glm-5-1` among them. Tests run 2026-10-11: REQ-RAG-130 5 passed, REQ-RAG-131 2 passed, REQ-RAG-132 1 passed, REQ-RAG-133 1 passed.

**Call chain:** `CreateForModel(route, key, endpoint)` → `ModelRouter.Require` → `Resolve` → `LlmConnectorCatalog.Find` → `SplitEndpoint` (the first `@http://` or `@https://`) → `WithEndpoint(connector, suffix)` with `EndpointFromRoute` set → `WithEndpoint(route, endpoint)` (skipped when the route carried one) → `Create` → `RequiresEndpoint` with no endpoint → `EndpointRequired`; else the provider by `Source`. The OpenAI-compatible provider gets `BodyFields` from the connector's `RequestBodyFields`; `BuildRequest` adds them last with `TryAdd`, so a field the provider sets wins. The builder path is `UseLlmForModel` → `ApplyRoute` → `CreateLlmProviderFromConfig`, which refuses a generic connector with no endpoint and takes the connector's `Source` when configuration gave none.

`AnthropicLlmProvider` builds `messagesUri` once from `VersionedBase(endpoint)`: the endpoint plus `/v1/`, or plus `/` when it already ends in `/v1`. The earlier absolute `/v1/messages` replaced the endpoint's path. `Describe()` maps each descriptor to an `LlmConnectorInfo`, skipping subscription rows whose vendor forbids sign-in; the example route is `name/` + `DefaultModel ?? ExampleModel`, plus `@ExampleEndpoint` for a generic connector.

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TechieRag/Llm/ModelRouter.cs:47` | `Resolve` | `endpoint` | the URL after `@`, or null; `claude-3@20240229` gives null |
| `src/TechieRag/Llm/LlmProviderFactory.cs:210` | `WithEndpoint` | `route.EndpointFromRoute` | true keeps the route's endpoint over the app's |
| `src/TechieRag/Llm/LlmProviderFactory.cs:52` | `Create` | `connector.Endpoint` | non-empty for `openai-compatible` and `anthropic-compatible`, else `InvalidOperationException` |
| `src/TechieRag/Llm/LlmProviderFactory.cs:89` | `Create` | `connector.RequestBodyFields` | `venice_parameters` for `venice`; null for every other connector |
| `src/TechieRag/Llm/OpenAICompatibleLlmProvider.cs:386` | `BuildRequest` | `request` | carries `venice_parameters.include_venice_system_prompt: false` for Venice |
| `src/TechieRag/Llm/AnthropicLlmProvider.cs:80` | constructor | `messagesUri` | `{endpoint}/v1/messages`, path kept |
| `src/TechieRag/Llm/LlmModelLister.cs:49` | `ListAsync` | `path` | `models` under the `v1/` base for Anthropic-compatible |
| `src/TechieRag/TechieRagBuilder.cs:1010` | `CreateLlmProviderFromConfig` | `llmConfig.Endpoint` | non-empty for a generic connector, else the same refusal |
| `src/TechieRag/Llm/LlmConnectorCatalog.cs:268` | `Describe` | the return | every row's `ExampleRoute` resolves to its own `Name` |

**Calculations on this service:** none.

### Thinking text: `LlmStreamEventKind.Thinking`, `LlmResponse.Thinking`, `ThinkBlockSplitter` (`TechieRag`)

![Sevak's LLM settings screen, July 2026: where a host picks the reasoning model whose thinking it would show; it predates this change](screenshots/TechieRag/llm-settings.png)

REQ-RAG-137 (Chatur TR-RAG-008) and REQ-RAG-138 (Chatur TR-RAG-009), added 2026-10-29. Covered by `tests/TechieRag.Tests/Llm/ThinkingStreamTests.cs` and, for the Agent Framework adapter, `tests/TechieRag.Agents.Tests/Interop/LlmProviderChatClientTests.cs`.

**Runtime:** `static-only (unconfirmed)`: no sample streams a reasoning model. The tests feed the stream shapes Chatur recorded against OpenCode Go (kimi-k2.7-code's `reasoning_content`, minimax-m3's `<think>` block with both tags cut across chunks) to OpenAI-compatible, LM Studio and Azure AI Foundry through a stub handler. Not run against OpenCode Go: no key on the build machine. Tests run 2026-10-29: REQ-RAG-137 8 passed, REQ-RAG-138 9 passed; core suite 1084 passed, Agents suite 30 passed.

**Call chain (stream):** `ChatStreamEventsAsync` → `OpenAIStreamReader.ReadAsync` → per chunk: `reasoning_content` or `reasoning` → `FromThinking`; `content` → `ThinkBlockSplitter.Push` → `ToEvent` (thinking → `FromThinking`, answer → `FromText` and the output-text estimate) → at the end `ThinkBlockSplitter.Flush` → tool calls → `Completed` with `ReasoningTokens` from `completion_tokens_details`.

**Call chain (whole reply):** `ChatAsync` → `ThinkBlockSplitter.Split(content, reasoning_content ?? reasoning)` → `LlmResponse.Content` (answer) and `LlmResponse.Thinking`. A provider with no typed stream of its own gets the same through `LlmStreamEventFallback.FromChatAsync`, which yields `Thinking` first.

The splitter only looks at the start of the answer. It holds back text that could still become `<think>` or `</think>` until the next chunk settles it, so a tag cut as `<thi` + `nk>` is still found. The answer's leading white space after `</think>` is dropped.

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TechieRag/Llm/OpenAIStreamReader.cs:61` | `ReadAsync` | `reasoning` | each kimi `reasoning_content` fragment, yielded as `Thinking` |
| `src/TechieRag/Llm/OpenAIStreamReader.cs:67` | `ReadAsync` | `thinkBlock.Push(delta)` | empty for `<thi`; then `(true, "The user greets")` once `nk>` arrives |
| `src/TechieRag/Llm/ThinkBlockSplitter.cs:92` | `Drain` | `state` | `Start` → `InBlock` → `AfterBlock` → `Answer`; straight to `Answer` when the reply does not open with `<think>` |
| `src/TechieRag/Llm/ThinkBlockSplitter.cs:55` | `Split` | the return | `(null, content)` unchanged when no block opens the answer |
| `src/TechieRag/Llm/OpenAICompatibleLlmProvider.cs:229` | `ChatAsync` | `thinking`, `answer` | `Content` never starts with `<think>` |
| `src/TechieRag.Agents/Interop/LlmProviderChatClient.cs:105` | `ToUpdate` | `update.Contents` | one `TextReasoningContent`, no `FinishReason` |

**Calculations on this service:** the output-token estimate (used only when the service reports no usage) counts answer text only; `ReasoningTokens` is never estimated.

### Thinking on every provider: `AnthropicThinking`, `ChatMessage.ProviderState` (`TechieRag`, `TechieRag.Local`)

![Sevak's LLM settings screen, July 2026: where a host picks the provider whose thinking it would show; it predates this change](screenshots/TechieRag/llm-settings.png)

REQ-RAG-139 to REQ-RAG-144 (owner request), added 2026-10-29. Covered by `tests/TechieRag.Tests/Llm/ProviderThinkingTests.cs`, `tests/TechieRag.Local.Tests/LocalThinkingTests.cs` and `ProviderStateSurvivesTheAdapter` in `tests/TechieRag.Agents.Tests/Interop/LlmProviderChatClientTests.cs`.

**Runtime:** `static-only (unconfirmed)`: recorded replies through stub handlers, the fake ChatGPT server and the scripted local runtime. Not run against a live Anthropic, Gemini, Ollama or ChatGPT service. Tests run 2026-10-29: core 1111 passed, local 154 passed, Agents 31 passed.

**Call chains:** Anthropic `content_block_start` (`thinking`) → `thinking_delta` → `FromThinking`; `signature_delta` and `content_block_stop` keep the signed block → `Completed.ProviderState`. Gemini parts with `thought: true` → `FromThinking`; `thoughtsTokenCount` → `ReasoningTokens`, added to `OutputTokens`. Ollama `message.thinking` → `FromThinking`; `content` → `ThinkBlockSplitter`. Local generated pieces → `ThinkBlockSplitter` (with tools, `Split` on the held output before `ParseToolCalls`). Subscription `response.reasoning_summary_text.delta` → `FromThinking`.

**Next call:** `LlmResponse.ToChatMessage()` and `AgentLoopRunner` copy `ProviderState` onto the assistant message; `BuildAnthropicRequest` puts its blocks first in that message's content.

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TechieRag/Llm/AnthropicStreamState.cs:131` | `ApplyDelta` | `fragment` | each thinking fragment, never appended to `OutputText` |
| `src/TechieRag/Llm/AnthropicLlmProvider.cs:404` | `BuildAnthropicRequest` | `thinkingBlocks` | the earlier turn's blocks, `thinking` before `tool_use` |
| `src/TechieRag/Llm/AnthropicLlmProvider.cs:450` | `BuildAnthropicRequest` | `budget` | null unless `MaxReasoningTokens` or `ReasoningEffort` is set |
| `src/TechieRag/Llm/GoogleGeminiLlmProvider.cs:236` | `ChatStreamEventsAsync` | `thought` | thought text only; `text` never holds it |
| `src/TechieRag/Llm/OllamaLlmProvider.cs:228` | `ChatStreamEventsAsync` | `chunk.Message.Thinking` | set only when `think` is on |
| `src/TechieRag.Local/LocalLlmProvider.cs:608` | `StreamCoreAsync` | `rawOutput` | starts at `<tool_call>`, the block removed |
| `src/TechieRag/Llm/OpenAIResponsesStreamReader.cs:88` | `Apply` | the return | `(delta, true)` |
| `src/TechieRag/Services/AgentLoopRunner.cs:380` | `ToResponse` | `ProviderState` | the `Completed` event's state |

**Calculations on this service:** Anthropic reports no separate thinking count, so its `ReasoningTokens` is 0; the local count uses the model's tokenizer, capped at the tokens produced.

### Provider error text: `LlmHttpException` (`TechieRag`)

![Sevak's LLM settings screen, July 2026: where a host's Test connection shows why a call failed; it predates this change](screenshots/TechieRag/llm-settings.png)

REQ-RAG-134 (Lekhak TR-RAG-007, added 2026-10-15). Covered by `tests/TechieRag.Tests/Llm/ProviderErrorTextTests.cs`.

**Runtime:** `static-only (unconfirmed)`: no sample makes a failing call. The tests send real HTTP to a loopback server that answers with an error status. Tests run 2026-10-15: REQ-RAG-134 4 passed, core suite 1057 passed.

**Call chain:** any provider's `ChatAsync` or `ChatStreamEventsAsync`, `LlmModelLister.ListAsync`, or the speech clients → `SendAsync` → `LlmHttpGuard.EnsureSuccessAsync` → on failure `ReadBodyAsync` (at most 4000 characters) → `ExtractProviderMessage` (`error.message`, `error` as text, `message`, `detail`, first array item) → `DescribeDetail` → `LlmRateLimitException` for 429 or 503 with `Retry-After`, else `LlmHttpException`.

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TechieRag/Llm/LlmHttpGuard.cs:38` | `EnsureSuccessAsync` | `response.IsSuccessStatusCode` | true returns without reading the body |
| `src/TechieRag/Llm/LlmHttpGuard.cs:96` | `ExtractProviderMessage` | the return | `Specified model not found: wrong-model` for Lekhak's 404 body; null for non-JSON |
| `src/TechieRag/Llm/LlmHttpGuard.cs:120` | `DescribeDetail` | the return | ` Provider message: …`, ` Response body: …` for plain text, empty for HTML |
| `src/TechieRag/Llm/LlmHttpGuard.cs:63` | `EnsureSuccessAsync` | the thrown exception | `LlmHttpException` with `StatusCode`, `ResponseBody`, `ProviderMessage` |
| `src/TechieRag/Llm/OpenAICompatibleLlmProvider.cs:195` | `ChatAsync` | the awaited guard | throws before the body is parsed as a reply |

**Calculations on this service:** none.

### Model choice: `ModelChooser`, `IModelChooser` (`TechieRag`)

![Sevak's LLM settings screen, July 2026: where a host would name the small model and the candidates; it predates this change](screenshots/TechieRag/llm-settings.png)

REQ-RAG-128 (Chatur TR-RAG-006, added 2026-10-09). Covered by `tests/TechieRag.Tests/Llm/ModelChooserTests.cs`.

**Runtime:** `static-only (unconfirmed)`: no sample calls the chooser. The tests use a fake small model. A scratch console run on 2026-10-09 used `qwen2.5-0.5b-instruct` through `TechieRag.Local` and chose right for both requests: a greeting went to the fast model, a code review to the deep one. Tests run 2026-10-09: REQ-RAG-128 6 passed.

**Call chain:** `ChooseAsync` → `ValidateCandidates` → one candidate: return `OnlyCandidate` → else `BuildPrompt` → `ILlmProvider.ChatAsync` (temperature 0, JSON mode) → `ReadChoice` → `ParseReply` (the first `{` to the last `}`) → `MatchCandidate` (exact id ignoring case, else the one id ending `/<reply>`) → `SmallModel`, or the fallback candidate.

The small model's failure is not caught: an exception from `ChatAsync` reaches the host. Only a reply that names no candidate becomes `Fallback`. The live run found the suffix match was needed, because the 0.5B model answered `llama3.2` for `ollama/llama3.2`.

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TechieRag/Llm/ModelChooser.cs:85` | `ChooseAsync` | `candidates.Count` | 1 returns without a model call |
| `src/TechieRag/Llm/ModelChooser.cs:102` | `ChooseAsync` | `response.Content` | JSON `{"model": …, "reason": …}`, possibly wrapped in prose or a fence |
| `src/TechieRag/Llm/ModelChooser.cs:114` | `ReadChoice` | `chosen` | the named candidate; null when the reply named none or an unknown id |
| `src/TechieRag/Llm/ModelChooser.cs:122` | `ReadChoice` | `fallback` | `FallbackModelId`'s candidate, else the first |
| `src/TechieRag/Llm/ModelChooser.cs:137` | `MatchCandidate` | the return | null when two candidates end with the same model name |

**Calculations on this service:** the request is cut to `MaxRequestCharacters` (default 4000), with a note giving how many characters were cut.

### PostgreSQL end to end: `UsePostgres`, `PostgresSchemaLock` (`TechieRag`)

![Sevak's settings screen, July 2026: where a host would let a user name a PostgreSQL server of their own; it predates this change](screenshots/TechieRag/settings.png)

REQ-RAG-152 (Sevak TR-RAG-055, added 2026-11-07). Covered by `tests/TechieRag.Tests/VectorStores/Live/LivePostgresEndToEndTests.cs`, `LivePostgresConcurrentStartTests.cs`, `LivePgVectorStoreTests.cs`, `LiveTestDatabaseTests.cs` and `UsePostgresTests.cs`.

**Runtime:** `confirmed`: the live tests ran on 2026-11-08 against PostgreSQL 18 + pgvector started by `tests/TechieRag.Tests/livetests/start-postgres.sh` (port 5551), connection string read from the git-ignored `livetests.settings.json`. 14 passed, none skipped. Re-run 2026-11-13 on pgvector 0.8.6 with the HNSW index (next entries): every LivePostgres test passed, none skipped. Re-run 2026-12-30 on PostgreSQL 18.6 with pgvector 0.8.6: 16 passed, none skipped, ten workflow runs in a row. Since that day the database a test run makes (`TestDatabase.CreatePostgres`) holds pgvector in `public` before a test opens it, and a test that counts a whole table works in a schema of its own (`LiveTestSchema`).

**Call chain:** `UsePostgres` → `UsePgVector` + `WithPersistence(StoreProvider.Postgres, …)` → `Build()` → `CreatePgVectorStore`, `PostgresConversationStore`, `PostgresWorkspaceStore` (and, from 1.1.10, `PostgresTokenUsageLog`) on one connection string → `InitializeAsync` → each store takes `PostgresSchemaLock` (advisory lock `0x5465636869655261`) → `CREATE … IF NOT EXISTS` → unlock.

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TechieRag/TechieRagBuilder.cs:292` | `UsePostgres` | `config.VectorStore.ConnectionString`, `config.Persistence.ConnectionString` | the same string |
| `src/TechieRag/VectorStores/PgVectorStore.cs:146` | `InitializeAsync` | `schemaLock` | held before `CREATE EXTENSION`; a second store waits here |
| `src/TechieRag/Persistence/PostgresSchemaLock.cs:23` | `AcquireAsync` | the command | `SELECT pg_advisory_lock(…)` returns once no other session holds it |
| `src/TechieRag/Persistence/RelationalConversationStore.cs:61` | `InitializeAsync` | `schemaLock` | null on SQLite, held on PostgreSQL |

**Calculations on this service:** none.

### Host data skill: `HostDataSkill`, `IHostEntity`, `HostDataChange` (`TechieRag`)

![Sevak's tool demo screen, July 2026: a tool-calling loop the host-data tools join; it predates this change](screenshots/TechieRag/tool-demo.png)

REQ-RAG-153 and REQ-RAG-154 (Sevak TR-RAG-056, TR-RAG-057, added 2026-11-07); REQ-RAG-160 (Sevak TR-RAG-061, 2026-11-11). Covered by `tests/TechieRag.Tests/Agentic/HostDataSkillTests.cs`, `HostDataCatalogueTests.cs` and, through `LocalLlmProvider`, `tests/TechieRag.Local.Tests/LocalAgentPromptTests.cs`.

**Runtime:** `static-only (unconfirmed)`: no sample registers an entity. The tests drive the skill through `AgentLoopRunner` with a scripted model and an in-memory task store. Tests run 2026-11-11: `HostDataSkillTests` 10 passed, `HostDataCatalogueTests` 5 passed, `FifteenEntitiesFitAFourThousandTokenModel` passed (15 entities: 2,458 prompt tokens of 4,096; 7,214 before).

**Call chain:** `Register` → `Validate` (lower-case name, unique fields, update or delete needs read) → `OfferEntities` / `BeginTurn(turnId, names)` (optional: `offered`, null for all) → `ToolDefinitions` → `BuildDefinitions` (five tools, `entity` enum per tool over the offered entities; `Describe` writes every offered entity once, into the first tool's description, and the other tools point to it) → `ExecuteToolAsync` → `OperationOf` → `isOffered` (else `HostDataEntityNotOffered`) → `CheckFields` → the host's handler (update and delete `ReadAsync` first for "before") → `RecordAsync` → `PublishAsync` (awaits `OnChangeAsync`, then raises `ChangeRecorded`). `UndoAsync` → delete, update with `Before.Values`, or create → `PublishAsync` with `UndoOf`.

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TechieRag/Agentic/HostData/HostDataSkill.cs:174` | `OfferEntities` | `chosen` | the named entities; an unregistered name throws `ArgumentException` |
| `src/TechieRag/Agentic/HostData/HostDataSkill.cs:670` | `BuildDefinitions` | `catalogueTool` | the first tool built, usually `host_data_list`; it alone carries the entity list |
| `src/TechieRag/Agentic/HostData/HostDataSkill.cs:213` | `ExecuteToolAsync` | `operation`, `entity` | the tool's operation; null entity gives `HostDataUnknownEntity` |
| `src/TechieRag/Agentic/HostData/HostDataSkill.cs:252` | `ExecuteToolAsync` | `isOffered` | false for an entity outside `OfferEntities`, giving `HostDataEntityNotOffered` |
| `src/TechieRag/Agentic/HostData/HostDataSkill.cs:514` | `CheckFields` | the return | null when the fields fit; else the problems sent to the model |
| `src/TechieRag/Agentic/HostData/HostDataSkill.cs:463` | `RecordAsync` | `change` | entity, id, kind, before, after, `TurnId` from `BeginTurn` |
| `src/TechieRag/Agentic/HostData/HostDataSkill.cs:499` | `PublishAsync` | `options.OnChangeAsync` | awaited before the tool result goes back |
| `src/TechieRag/Agentic/HostData/HostDataSkill.cs:314` | `UndoAsync` | `reversal` | the reversing change, `UndoOf` = the original `ChangeId` |

**Calculations on this service:** a list returns at most `MaxListResults` (default 50) whatever the model asks. The tool definitions grow with the offered entities only once each: 15 entities with 2 to 9 fields are about 7,100 characters (23,527 when every tool repeated them).

### Claude sampling options and tool requests written as text: `AnthropicSamplingSupport`, `TextToolCallReader` (`TechieRag`)

![Sevak's tool demo screen, July 2026: a tool-calling loop like the one both fixes run in; it predates this change](screenshots/TechieRag/tool-demo.png)

REQ-RAG-158 (Sevak TR-RAG-063) and REQ-RAG-159 (Sevak TR-RAG-062), added 2026-11-11; rows in `docs/TechieRag-Checklist.md`. Covered by `tests/TechieRag.Tests/Llm/AnthropicSamplingTests.cs`, `tests/TechieRag.Tests/Services/AgentLoopWrittenToolCallTests.cs`, `LocalModelWrittenRequestIsRun` in `tests/TechieRag.Local.Tests/LocalAgentPromptTests.cs`, and the live `LiveSonnetFiveFiveAnswersWithTemperatureSet` (passed 2026-11-12).

**Runtime:** `static-only (unconfirmed)`: no sample calls Anthropic or runs the agent loop; the probe app booted on this Mac (Mac Catalyst head) on 2026-11-11 with the changed library. Anthropic is a stand-in replying with Sevak's recorded 400 in the unit tests; the live test called the real `claude-sonnet-5-5` on 2026-11-12 and passed. Tests run 2026-11-11 and 2026-11-12: REQ-RAG-158 26 passed (live included), REQ-RAG-159 9 passed.

**Call chains:** `ChatAsync` / `ChatStreamEventsAsync` → `BuildAnthropicRequest` → `AnthropicSamplingSupport.TakesSampling(model)` (false: no `temperature`, `top_p`) → `SendAsync` → `SendOnceAsync` → `LlmHttpGuard.EnsureSuccessAsync` → on a 400 naming a sampling field: `IsSamplingRefusal` → `Learn(model)` → `RemoveSampling` → one more `SendOnceAsync`. Agent loop: `RunAsync` → `ChatAsync` → `ReadWrittenToolCalls` → `TextToolCallReader.Read` (`<tool_call>` blocks, else code fences, else the whole text; only offered tool names) → `ToolCalls` set, `Content` cleared → the usual `ExecuteToolAsync` through the handler. `RunStreamAsync` holds deltas while `MayBeToolCall` is true and flushes them when the turn is not a request.

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TechieRag/Llm/AnthropicSamplingSupport.cs:33` | `TakesSampling` | the return | false for Fable, Mythos, Opus 4.7+ and generation 5; true for Opus 4.6, Sonnet 4.6, Haiku 4.5, older and non-Claude names |
| `src/TechieRag/Llm/AnthropicLlmProvider.cs:456` | `BuildAnthropicRequest` | `request["temperature"]` | absent for a refusing model, the option's value otherwise |
| `src/TechieRag/Llm/AnthropicLlmProvider.cs:307` | `SendAsync` | `exception.ProviderMessage` | "temperature is deprecated for this model." on a refusal; one retry follows |
| `src/TechieRag/Services/AgentLoopRunner.cs:87` | `RunAsync` | `response.ToolCalls` | the written request as calls with `text_` ids; `Content` null |
| `src/TechieRag/Services/TextToolCallReader.cs:139` | `ReadCall` | `tool` | the offered tool by name, any case; null leaves the text as the answer |
| `src/TechieRag/Services/AgentLoopRunner.cs:184` | `RunStreamAsync` | `holding` | true while the turn starts with `{`, `[`, a fence or `<tool_call>` |

**Calculations on this service:** the model rule reads `claude-{family}-{major}[-{minor}]` anywhere in the id, so Bedrock prefixes and Vertex `@date` suffixes pass.

### Vector index, usage by day, model folder: `PgVectorStore`, `TokenUsageTracker`, `EmbeddedModel` (`TechieRag`, `TechieRag.Embedded`)

![Sevak's token usage screen, July 2026: where a host shows spend; it predates the by-day and by-month figures](screenshots/TechieRag/token-usage.png)

REQ-RAG-161 (Sevak TR-RAG-060), REQ-RAG-162 (Sevak TR-RAG-059) and REQ-RAG-163 (AstroLyfe TR-RAG-001), added 2026-11-13; rows in `docs/TechieRag-Checklist.md`. Covered by `tests/TechieRag.Tests/VectorStores/Live/LivePgVectorIndexTests.cs`, `VectorStores/PgVectorSearchSettingsTests.cs`, `Services/TokenUsageByDayTests.cs`, `VectorStores/Live/LivePostgresTokenUsageLogTests.cs` and `Embedding/ModelDownloadedFlagTests.cs`.

**Runtime:** `confirmed` through the tests, `static-only (unconfirmed)` in a sample: no sample searches PostgreSQL, reads usage by day or shows the model folder. The live tests ran on 2026-11-13 against PostgreSQL 18 + pgvector 0.8.6 (`techierag-livetests-postgres`, port 5551), and the live bge-m3 test loaded the real weights from `~/.cache/techierag-models/bge-m3`. Before the fix: 2 of 50 chunks returned, 0 of 2 in Sevak's repro, the index read `ivfflat`; the model embedded while `GetModelDirectory()` named the empty root. Tests run 2026-11-13: REQ-RAG-161 18 passed, REQ-RAG-162 8 passed, REQ-RAG-163 3 passed; none skipped.

**Call chains:** Index: `InitializeAsync` → `EnsureVectorIndexAsync` → `ReadVectorIndexMethodAsync` (`pg_am.amname` of `IdxChunksEmbedding`) → `hnsw`: keep; `ivfflat`: warn, `DROP INDEX` → `VectorIndexSql` (HNSW) → `ReadIterativeScanSupportAsync` (`extversion` ≥ 0.8.0). Search: `SearchAsync` / `SearchDocumentsAsync` → `SearchCoreAsync` → `BeginTransactionAsync` → `SearchSettingsSql(topK, iterativeScan, filtered)` (`SET LOCAL hnsw.ef_search`, `hnsw.iterative_scan = strict_order`, or `enable_indexscan = off` on older pgvector) → the `ORDER BY Embedding <=> @QueryVector` query → `ReadResultsAsync` → commit. Usage: `Build()` → `CreateTokenUsageLog` (custom, else `SqliteTokenUsageLog` / `PostgresTokenUsageLog` when persistence is set and `PersistUsage`) → `RecordUsage` → `AppendToLog` → `RelationalTokenUsageLog.Append` (`EnsureSchema` creates `TrTokenUsage` once); `GetUsageByDay` / `GetUsageByMonth` → `StartOfDayUtc` → `ReadRange` → `Read` (`RecordedAt` text range) → group by `LocalDay` → `Summarize`. Model folder: `InitializeFromDirectory` → `ModelDirectory` → `EmbeddedModel.NoteLoaded`; `IsModelDownloaded` → `EmbeddedModel.IsDownloaded` → `LoadedFolderStillThere` or `ModelDownloadService.IsComplete(ResolveDirectory())`; `GetModelDirectory` → `GetLoadDirectory`.

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TechieRag/VectorStores/PgVectorStore.cs:565` | `EnsureVectorIndexAsync` | `existing` | `hnsw` after the first 1.1.10 start; `ivfflat` once on an older database, then dropped (`:578`) |
| `src/TechieRag/VectorStores/PgVectorStore.cs:588` | `EnsureVectorIndexAsync` | `hasVectorIndex` | true; false only when HNSW cannot be built, and every search is then exact |
| `src/TechieRag/VectorStores/PgVectorStore.cs:192` | `InitializeAsync` | `supportsIterativeScan` | true on pgvector 0.8.0 or later |
| `src/TechieRag/VectorStores/PgVectorStore.cs:459` | `SearchCoreAsync` | `settingsCmd.CommandText` | `SET LOCAL hnsw.ef_search = <topK, 40..1000>; SET LOCAL hnsw.iterative_scan = strict_order` |
| `src/TechieRag/Services/TokenUsageTracker.cs:106` | `RecordUsage` | `usageLog` | the persistence database's log when `WithPersistence` is set |
| `src/TechieRag/Services/TokenUsageTracker.cs:212` | `AppendToLog` | `ex` | a refused write; `OnUsageLogFailed` is raised and the call goes on |
| `src/TechieRag/Services/TokenUsageTracker.cs:181` | `ReadRange` | `fromUtc`, `toUtc` | the day's or month's start and end in UTC for the zone asked |
| `src/TechieRag/Persistence/RelationalTokenUsageLog.cs:74` | `Read` | `@FromUtc`, `@ToUtc` | fixed-width UTC text, e.g. `2026-11-12T18:30:00.0000000Z` for 13 Nov in India |
| `src/TechieRag.Embedded/EmbeddedEmbeddingProvider.cs:247` | `InitializeFromDirectory` | `modelDirectory` | the folder the model loaded from, recorded for the static flag |
| `src/TechieRag.Embedded/EmbeddedModel.cs:150` | `GetLoadDirectory` | the return | the loaded folder, else the model root or a complete older copy |
| `src/TechieRag.Embedded/EmbeddedModel.cs:160` | `LoadedFolders` | the dictionary | the process-wide record, or a test's own one inside `IsolateLoadedFolders` (`:173`) |

**Calculations on this service:** `hnsw.ef_search = clamp(topK, 40, 1000)`. A day in a zone runs from `StartOfDayUtc(day)` to `StartOfDayUtc(day + 1)`, half-open; a midnight skipped by a clock change moves the start forward in 30-minute steps. Cost is summed as `decimal` from invariant text, so no rounding is added.

### Claude prices and "price not known": `TokenUsageTracker`, `ModelPricing` (`TechieRag`)

![Sevak's token usage screen, July 2026: where a host shows spend; it predates the price table and the "not priced" count](screenshots/TechieRag/token-usage.png)

REQ-RAG-164 (Sevak TR-RAG-064), added 2026-11-13; row in `docs/TechieRag-Checklist.md`. Covered by `tests/TechieRag.Tests/Services/ClaudePricingTests.cs` and `TokenUsageTrackerTests.UnknownModelAddsNoCostAndIsMarkedUnpriced`. Prices read on 2026-11-13 from https://platform.claude.com/docs/en/about-claude/pricing.

**Runtime:** `static-only (unconfirmed)`: no sample shows spend. Tests run 2026-11-13: 36 passed. Before the fix 25 of the 27 price cases failed (Sevak's repro cost $0 instead of $3.00; Opus 4.6 and Haiku 4.5 had wrong prices).

**Call chain:** `TokenUsageTracker` constructor → `InitializeDefaultPricing` → `SetModelPricing` per key, Haiku 5.5 with its long-prompt price → config `Pricing` overrides. `RecordUsage` → cost 0? → `FindPricing` (exact key, else the longest contained key whose remainder `ContinuesVersion` does not reject) → `CalculateCost` (long-prompt price when input + cache tokens pass the threshold) or `IsPriceKnown = false` → `AppendToLog` (stores `PriceKnown`) → `OnUsageRecorded` → `OnPriceNotKnown` → `CheckBudget`. `Summarize` counts the unpriced operations apart.

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TechieRag/Services/TokenUsageTracker.cs:100` | `RecordUsage` | `pricing` | the model's `ModelPricing`; null for a model with no price |
| `src/TechieRag/Services/TokenUsageTracker.cs:101` | `RecordUsage` | `usage.IsPriceKnown` | false only when there is no price and some tokens were used |
| `src/TechieRag/Services/TokenUsageTracker.cs:432` | `FindPricing` | `kvp.Key` | `claude-opus-4-5` for `claude-opus-4-5-20251101`; `claude-opus-5` is skipped for `claude-opus-5-7` |
| `src/TechieRag/Services/TokenUsageTracker.cs:445` | `ContinuesVersion` | `digits` | 1 or 2 after a hyphen is another version; 3 (a revision) or 4+ (a date) is not |
| `src/TechieRag/Services/TokenUsageTracker.cs:398` | `CalculateCost` | `longPrompt` | true for Haiku 5.5 above 100,000 prompt tokens |
| `src/TechieRag/Services/TokenUsageTracker.cs:257` | `Summarize` | `UnpricedOperationCount` | the usages with `IsPriceKnown` false |

**Calculations on this service:** cost = input tokens / 1,000,000 × input price + output tokens / 1,000,000 × output price, in `decimal`; cache reads and writes are not priced. Haiku 5.5's prompt length is input + cache read + cache write tokens.

### Image generation: `IImageGenerationProvider`, `ImageGenerationProviderFactory` (`TechieRag`)

![Sevak's LLM settings screen, July 2026: where a host would pick an image route and key; it predates this change](screenshots/TechieRag/llm-settings.png)

REQ-RAG-155 to REQ-RAG-157 (Sevak TR-RAG-058, added 2026-11-07; the two extra routes added 2026-11-08). Covered by `tests/TechieRag.Tests/ImageGeneration/ImageGenerationTests.cs`, `ImageRouteTests.cs` and `Live/LiveImageGenerationTests.cs`.

**Runtime:** `confirmed` for Venice only: the live test returned a 1024x1024 PNG on 2026-11-08 and again on 2026-11-28. OpenAI, Gemini, openai-compatible and Azure are checked against a loopback stand-in in each service's shape.

**Call chain:** `CreateForModel` → split an `@https://` suffix into the endpoint → `Resolve` (connector/model, or a bare `gpt-image-*`, `dall-e-*`, `gemini-*`) → `Create` → the provider → `GenerateImageAsync` → `ImageHttp.CheckArguments` (sizes) → `PostJsonAsync` (key in a header only) → `OpenAIImageFormat.Result` or the provider's own reader → `ImageBytes.Result` (media type and pixel size from the bytes).

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TechieRag/ImageGeneration/ImageGenerationProviderFactory.cs:59` | `CreateForModel` | `endpoint`, `trimmed` | the suffix moved into `endpoint` |
| `src/TechieRag/ImageGeneration/ImageGenerationProviderFactory.cs:88` | `Create` | the connector switch | `openai-compatible` and `azure-openai` throw without an endpoint |
| `src/TechieRag/ImageGeneration/ImageHttp.cs:53` | `PostJsonAsync` | `url` | never contains the key |
| `src/TechieRag/ImageGeneration/GeminiImageGenerationProvider.cs:137` | `RatioOf` | the return | `1:1` for 1024x1024; null for a ratio Gemini lacks |
| `src/TechieRag/ImageGeneration/ImageBytes.cs:60` | `Result` | `MediaType`, `Size` | `image/png` and the header's width and height |

**Calculations on this service:** Gemini's tier is 1K up to a 1024 long side, 2K up to 2048, else 4K.

### Built-in model JSON without guidance: `GuidanceFallback` (`TechieRag.Local`)

![The sample's LLM playground, where a host would run a JSON call on the built-in model; it predates this change](screenshots/TechieRag/llm-playground.png)

REQ-RAG-174 (Sevak TR-RAG-067, 2026-11-28). Covered by `tests/TechieRag.Local.Tests/GuidanceFallbackTests.cs`.

**Runtime:** `not run` on a Mac. A stand-in throws GenAI's guidance error where each native build throws it.

**Call chain:** `LocalLlmProvider.StreamCoreAsync` → `OnnxGenAiModel.GenerateAsync` → `CreateGenerator` → `GuidanceFallback.Shared.Create` → `SetGuidance` and `new Generator` inside one try → on a guidance error, `Unavailable` set and both made again without guidance.

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TechieRag.Local/Runtime/OnnxGenAiModel.cs:296` | `CreateGenerator` | `search.JsonSchema` | the schema, or null for plain text |
| `src/TechieRag.Local/Runtime/GuidanceFallback.cs:65` | `Create` | `exception.Message` | contains `guidance`; from `SetGuidance` (Windows) or the constructor (Mac) |
| `src/TechieRag.Local/Runtime/GuidanceFallback.cs:77` | `Create` | `unavailable` | true after the first guidance error; later calls start here |

### Tool call cut off at the output limit: `IncompleteToolCall`, `OutputLimitReached`, `OutputLimit` (`TechieRag`)

![The sample's tool demo, where a streamed tool call is shown; it predates this change](screenshots/TechieRag/tool-demo.png)

REQ-RAG-176 (Chatur TR-RAG-010, 2026-11-28). Covered by `tests/TechieRag.Tests/Llm/CutOffToolCallTests.cs`.

**Runtime:** `not run` against a live service. Each test feeds the vendor's own stream shape through a stub handler.

**Call chain:** `AnthropicLlmProvider.ChatStreamEventsAsync` → `AnthropicStreamState.Apply` → `StopBlock` (arguments not whole JSON: held) → `TakeHeldToolCall` (emitted only when the stop reason is not the limit) → `IncompleteToolCall` → `LlmStreamEvent.FromCompleted`. OpenAI-style: `OpenAIStreamReader.ReadAsync` → `OutputLimit.IsReached(finishReason)` → calls without whole JSON go to `IncompleteToolCall`. Agent loop: `AgentLoopRunner.StreamedTurn.ToResponse` copies it to `LlmResponse.IncompleteToolCall`.

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TechieRag/Llm/AnthropicStreamState.cs:171` | `StopBlock` | `toolCall.ArgumentsJson` | not whole JSON: held, no event |
| `src/TechieRag/Llm/AnthropicStreamState.cs:181` | `IncompleteToolCall` | `StopReason` | `max_tokens` gives the held or open call |
| `src/TechieRag/Llm/AnthropicLlmProvider.cs:260` | `ChatStreamEventsAsync` | `state.IncompleteToolCall` | on the `Completed` event |
| `src/TechieRag/Llm/OpenAIStreamReader.cs:82` | `ReadAsync` | `cutOff` | true for `length` |
| `src/TechieRag/Services/AgentLoopRunner.cs:384` | `ToResponse` | `IncompleteToolCall` | the completed event's call |

### Mail HTML and the UID after a move: `ParsedMailMessage.Html`, `MailActionResult.NewUid` (`TechieRag`)

![The sample's ingestion screen, where mail is brought in; it predates this change](screenshots/TechieRag/ingestion.png)

REQ-RAG-178 (Sevak TR-RAG-066, 2026-11-28). Covered by `tests/TechieRag.Tests/Connectors/Email/ParsedMailHtmlTests.cs` and the `REQ-RAG-178` tests in `ImapMailActionsTests.cs`.

**Runtime:** `not run` against a live IMAP server. A scripted server sends `COPYUID` both ways RFC 4315 and RFC 6851 allow.

**Call chain:** `MimeParser.Parse` → `ReadPart` (a `text/html` part decoded into `htmls`) → `Html`. `ImapMailActions.ApplyAsync` → `ExecuteAsync` → the first command's OK → `ReadCopyUid` (untagged lines, then the completion) → `MailActionResult.NewUid`, `NewUidValidity`.

| File and line | Function | Watch | Expected value |
|---|---|---|---|
| `src/TechieRag/Connectors/Email/MimeParser.cs:91` | `Parse` | `htmls` | the decoded HTML parts |
| `src/TechieRag/Connectors/Email/ImapMailActions.cs:533` | `ExecuteAsync` | `index`, `entry.Strategy` | 0 and a move strategy |
| `src/TechieRag/Connectors/Email/ImapMailActions.cs:567` | `ReadCopyUid` | `match.Groups[3]` | one UID, the target folder's |

## Cross-cutting flows

Phase 1's flows are in `docs/TechieRag-DevGuide.md` and phase 2's changes in `docs/TechieRag-P2-DevGuide.md`. Phase 3 changed two; the local model's load order changed in its own entry above.

### Configuration
**Call chain:** `ServiceCollectionExtensions.AddTechieRag(IConfiguration)` → `TechieRagConfigMapper.Apply` → `UseVectorStoreAtDefaultLocation` when the vector store section names no connection string (`TechieRagConfigMapper.cs:55`), `WithPersistence(StoreProvider.Sqlite, connectionString: null, defaultUserId)` when SQLite persistence names none (`:173`) → `TechieRagBuilder.Build()`. `AddTechieRag` also registers `IWorkspaceManager` with `TryAdd` (`ServiceCollectionExtensions.cs:87`). `VectorStoreConfig.ConnectionString` reads `DataRoot.DefaultConnectionString` when never set (`TechieRagConfig.cs:221`); `IsConnectionStringSet` (`:229`, public since 2026-10-07) says whether it was set. No new environment variable: `TECHIERAG_MODEL_ROOT` moves data and models together.

### Logging and errors
`DataRoot.ResolveDatabasePath` logs one warning when it keeps a run-folder `techierag.db` (`DataRoot.cs:156`), under the logger category `TechieRag.Models.DataRoot`. `ConnectorRunner` logs the cancel at Information (`ConnectorRunner.cs:292`). Errors: `ConnectorRunCanceledException` and `ConnectorException` now carry `PartialResult` and `PartialIngestion`; mail parse losses are codes (`MailParseCodes`) on `ParsedMailMessage.Notes`, not exceptions. The rest is unchanged from phase 1.

## Known issues

Found while reading the code for this guide on 2026-10-06 and 2026-10-07; none contradicts a requirement's acceptance.

- Fixed 2026-10-06 (fix-issues): REQ-RAG-119, `EmailConnector` now copies `ParsedMailMessage.Notes` onto the item's metadata under `ParseNotesMetadataKey` (`src/TechieRag/Connectors/Email/EmailConnector.cs:43`, written at `:263`), so a connector sync sees them too. REQ-RAG-116, the `IWorkspaceManager` registration (`ServiceCollectionExtensions.cs:88`) throws `InvalidOperationException` naming `WithPersistence` when no persistence is configured, instead of returning null.
- REQ-RAG-120: connector ingestion keys documents by `connector:<type>:<name>:<item id>` rather than the bare item id the BRD names; deliberate and documented at `ConnectorIngestionExtensions.cs:121-124`.
- REQ-RAG-118: the byte-budget stop is still logged with `{Bytes:N0}` (`ConnectorRunner.cs:272`), culture-formatted; it is a log line, not an item reason, so the requirement holds.
- REQ-RAG-125: for a Hugging Face model, `EstimateRequiredMemoryBytes` before the download leaves out the context cache (`KvBytesPerToken` is 0 until `ApplyGenAiConfig`, `LocalModel.cs:447`), so the early check can pass a model the check after the download refuses. This is documented on the method and in the AI reference.
- REQ-RAG-122: removing 1.1.2's `WithPersistence(StoreProvider, string defaultUserId)` breaks binary compatibility with an assembly compiled against 1.1.2 that called it (`MissingMethodException`). The next release notes must say so.
