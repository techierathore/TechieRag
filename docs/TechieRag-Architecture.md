# TechieRag — Architecture

| | |
|---|---|
| App | TechieRag |
| Kind | library |
| Size | Large |
| Stack answer set | dotnet |
| Date | 2026-09-24 |

Status: Current (read from the code 2026-09-24). The .NET library packages as built; every planned change is a Decisions-log row naming its BRD item. **Sevak**, the consumer, has its own repository. Earlier versions: `docs/OldDocs/TechieRag-Architecture.md`, `DECISIONS.md`, `docs/TechieRag.Agents-Proposal.md`, `NUGET-PUBLISHING.md`.

## 1. Stack decisions

One row per stack question; "Source" is the answer set, the owner or the code.

| Q | Topic | Decision | Source |
|---|---|---|---|
| Q1 | Configuration | A `TechieRag` section of the host's `IConfiguration`, a fluent `TechieRagBuilder`, or a `TechieRagConfig`. Own environment variables: `TECHIERAG_MODEL_BASE_URL`, `TECHIERAG_RERANKER_BASE_URL` (mirrors). The host owns `appsettings.json`; keys never come through it (2026-10-01, BRD-20/BRD-159). | code (`DependencyInjection/ServiceCollectionExtensions.cs`, `TechieRag.Embedded/EmbeddedEmbeddingProvider.cs:36`); answer set for the host's layering |
| Q2 | Secrets in development | API keys come from the host in code: never appsettings, never persisted, never environment variables. Live tests skip without their key; PostgreSQL and image keys sit in the git-ignored `livetests.settings.json`. | code (`tests/TechieRag.Tests/*/Live/*FactAttribute.cs`); the answer set's user secrets apply to consumers |
| Q3 | Database | No database of its own; pluggable stores: SQLite (`techierag.db`), PostgreSQL with pgvector, Qdrant. Conversation and workspace stores for SQLite and PostgreSQL; `UsePostgres` puts all three in one database. | code (`VectorStores/`, `Persistence/`); overrides the answer set's "PostgreSQL in Docker": a library must not pick its consumer's engine |
| Q4 | Authentication | None; identity and roles belong to the app. The planned subscription sign-in (BRD-112…114) signs the user in to an LLM vendor, not to the app; the host keeps that session. | owner, 2026-09-24 (`docs/TechieRag-Update-Brief.md` decision 8); answer set Q4: "none, library" |
| Q5 | Logging | `Microsoft.Extensions.Logging.Abstractions` only (`ILogger<T>`, `NullLogger` fallback), through `WithLogging(ILoggerFactory)` or DI; no logging framework is referenced, so the host picks its own. Download progress goes through `ModelDownloadService` (BRD-92, resolved 2026-09-24). | code (39 files use `ILogger`); overrides the answer set's Serilog: a package must not pin a sink |
| Q6 | Tests | xUnit 2.9.3 with coverlet, `tests/TechieRag.Tests`; live tests skip through `FactAttribute`s; no mocking library, doubles in `TestDoubles/`. `tests/TechieRag.Agents.Tests` (BRD-84) keeps Agent Framework out of the core suite. | code; answer set (xUnit) |
| Q7 | Layout and naming | `src/` holds one folder per package; `tests/` the test projects; `samples/` the probe app (BRD-94). Package id equals folder name equals root namespace. No executable head; the primary project is the core package `TechieRag`. | code (`TechieRag.slnx`); answer set Q7 for `src/` and `tests/` |
| Q8 | User interface | None. Its consumers, Sevak (TrBlazeUI, MAUI Blazor Hybrid) and MyDiary (MAUI), own their screens. | code; owner (`docs/TechieRag-Update-Brief.md` decision 3) |
| Q11 | Standing rules | (1) Logs under the build output, not the root. (2) Everything under `src/`, `tests/`, `samples/` or `docs/`. (3) Agents never run git. (4) Core uses raw `HttpClient` + `System.Text.Json`; heavy dependencies (ONNX Runtime, OpenTelemetry, Agent Framework, local or native runtimes) go in sibling packages. (5) XML docs on every public member. (6) `ILlmProvider` changes are additive; `LlmSource.None` keeps v1 behaviour. | answer set defaults (1, 2); `AGENTS.md` (3); ADR-003/005/008/014 (4, 6); Coding Standards (5) |

Q9 (hosting) and Q10 (production secrets) do not apply: NuGet packages, not deployed (`NUGET-PUBLISHING.md`).

## 2. Solution structure

| Project | Kind | Purpose |
|---|---|---|
| `TechieRag` | class library, NuGet package (`net10.0;net8.0`) | The core: ingestion (13 processors, 4 chunkers), 8 embedding providers, the SQLite store (PostgreSQL and Qdrant in their own packages, new in the next release), search with reranking, 6 LLM providers, auto-RAG, structured output, the agent loop and flows, MCP, connectors, web ingestion, conversation and workspace stores, and the AI-skill targets (modules in §7). 17 packages, no vendor AI SDKs. |
| `TechieRag.Embedded` | class library, NuGet package (`net10.0`) | Offline embeddings and reranking on ONNX Runtime: `UseEmbedded()` (bge-m3, 1024 dimensions, downloaded once), `UseMiniLM` / `UseBgeSmall` (384 dimensions), `UseEmbeddedReranker()` (bge-reranker-v2-m3), `ModelDownloadService`, the macOS native-library resolver. |
| `TechieRag.PgVector` *(BRD-226)* | NuGet package (`net10.0;net8.0`) | The PostgreSQL stores; a module initializer registers them in the core's `StorePackages`, which loads the assembly by name. |
| `TechieRag.Qdrant` *(BRD-226)* | NuGet package (`net10.0;net8.0`) | `QdrantStore`, found likewise. |
| `TechieRag.Telemetry` | class library, NuGet package (`net10.0;net8.0`) | Opt-in OpenTelemetry exporters (OTLP, console) over the core's `ActivitySource` and `Meter`, so the core links no exporter. |
| `TechieRag.Tests` | xUnit test project (`net10.0`) | Unit tests and live-gated tests; references every package. |
| `TechieRag.Agents` *(BRD-84/85, ADR-008/011; built 2026-09-24)* | class library, NuGet package (`net10.0;net8.0`) | Agents over TechieRag on Microsoft Agent Framework 1.22.0 and Microsoft.Extensions.AI 10.10.0: `TechieRagAgentBuilder` (LM Studio first), `ITechieRagAgent`, `RetrievalContextProvider` over the core `TechieRag.Agentic` contract, and the four seam adapters in `Interop/`. |
| `TechieRag.Agents.Tests` | xUnit test project (`net10.0`) | Offline tests of the builder and adapters; live LM Studio tests gated by `LiveLmStudioFactAttribute`. |
| `TechieRag.Local` *(BRD-96…109, ADR-014)* | class library, NuGet package (`net10.0`) | In-process local language model behind `UseLocalLlm()`, on ONNX Runtime GenAI 0.16.0, and llama.cpp for GGUF (§3.2). |
| `TechieRag.Local.Tests` *(built 2026-09-24)* | xUnit test project (`net10.0`) | The runtime-neutral conformance suite against a scripted runtime, plus provider, download, memory and template tests; live tests gated by `LiveLocalLlmFactAttribute`. |
| `TechieRag.Media` *(BRD-235…248)* | class library, NuGet package (`net10.0`, `osx-arm64` natives), published since 2026-12-24 (BRD-241) | Pictures and talking video in the app's process (§3.3). |
| `samples/TechieRag.MediaProof` *(BRD-239)* | console app | Proves `TechieRag.Media` through its public calls. |
| `TechieRag.Terminals` *(BRD-292…302)* | NuGet package (`net10.0`), core only | Terminals driven from chat (§3.4); proven by `samples/TechieRag.TerminalProof.Catalyst`. |
| `samples/TechieRag.Probe` *(planned, BRD-94)* | .NET MAUI app, four heads | The four-platform proof, with timings. Not packed. |

Removed 2026-09-24 (BRD-87): the TechieDesk application, now the Sevak repository.

## 3. Component map

```mermaid
flowchart TB
  subgraph Packages["src — the packages"]
    Core["TechieRag (core)"]
    Embed["TechieRag.Embedded (ONNX: bge-m3, MiniLM, reranker)"]
    Tel["TechieRag.Telemetry (OTLP / console exporters)"]
    Agents["TechieRag.Agents (Microsoft Agent Framework 1.22.0; BRD-84/85)"]
    Local["TechieRag.Local (BRD-96…109; ONNX Runtime GenAI)"]
  end
  subgraph Tests["tests"]
    UT["TechieRag.Tests"]
    AT["TechieRag.Agents.Tests"]
    LT["TechieRag.Local.Tests"]
  end
  Probe["samples/TechieRag.Probe — planned (BRD-94)"]
  Sevak["Sevak — separate repository; PackageReference 1.0.7"]
  Diary["MyDiary — MAUI consumer; first mobile consumer of TechieRag.Local"]
  Embed -->|"ProjectReference"| Core
  Tel -->|"ProjectReference"| Core
  Agents -->|"ProjectReference"| Core
  AT --> Agents
  Local -->|"ProjectReference"| Core
  Local -->|"ProjectReference (ModelDownloadService)"| Embed
  LT --> Local
  UT --> Core
  UT --> Embed
  UT --> Tel
  Probe -.-> Embed
  Probe -.-> Local
  Sevak -.-> Core
  Sevak -.-> Embed
  Diary -.-> Local
```

In the core every backend sits behind an interface in `Abstractions/`, and `TechieRagClient` depends only on those:

```mermaid
flowchart TB
  subgraph Surface["Public surface (namespace root)"]
    ITR["ITechieRag"]
    Client["TechieRagClient"]
    Builder["TechieRagBuilder (Use* / With* / Build)"]
    Cfg["TechieRagConfig (+ sub-configs, enums)"]
  end
  subgraph Abs["Abstractions"]
    IEmb["IEmbeddingProvider"]
    IVec["IVectorStore"]
    IDoc["IDocumentProcessor / IChunker"]
    ILlm["ILlmProvider / IMultimodalLlmProvider"]
    IRr["IReranker"]
    IMem["IConversationMemory / IConversationStore / IWorkspaceStore"]
    ITool["IToolHandler"]
    ISp["ISpeechToText / ITextToSpeech"]
  end
  subgraph Impl["Implementations"]
    Emb["Embedding — Ollama, LmStudio, OpenAICompatible, AzureOpenAI, Cohere, Gemini, Http, Onnx"]
    Vec["VectorStores — SqliteVec, PgVector, Qdrant"]
    Proc["Processors — Pdf, Docx, Xlsx, Pptx, Csv, Html, Markdown, Json, Toml, Code, Text, Generic, AudioTranscription + 4 chunkers"]
    Llm["Llm — Ollama, LmStudio, OpenAICompatible, AzureAIFoundry, Gemini, Anthropic + LlmProviderFactory, ModelRouter, ModelChooser, LlmConnectorCatalog"]
    Svc["Services — AgentLoopRunner, ToolRegistry, CompositeToolHandler, RetryHandler, FallbackLlmHandler, TokenUsageTracker, PromptTemplateEngine, InMemory/DbConversationMemory, WorkspaceManager"]
    Orch["Orchestration — FlowRunner, FlowRuntime, FlowValidator, guardrails, AgentToolHandler"]
    Mcp["Mcp — McpClient, Stdio/Http transports, McpToolHandler, trust policy"]
    Conn["Connectors — ConnectorRunner, Confluence, Email (IMAP, mbox), Repository, HTTP transport"]
    Web["Web — HttpWebContentFetcher, SiteCrawler, WebPageReader"]
    Pers["Persistence — Sqlite/Postgres conversation and workspace stores"]
    Rr["Reranking — Cohere, Jina (+ ONNX cross-encoder in Embedded)"]
    Sp["Speech — OpenAI-compatible STT / TTS"]
  end
  Diag["Diagnostics — TechieRagTelemetry (ActivitySource + Meter)"]
  DI["DependencyInjection — AddTechieRag ×3"] --> Builder
  Builder --> Client
  Cfg --> Builder
  Client --> Abs
  Abs --> Impl
  Impl --> Diag
  Build["build — TechieRag.targets + AI skill files"]
```

**How a request travels** (one `AskAsync`): embed the question → `IVectorStore.SearchAsync` → optional rerank (`CandidateCount` 20 → `TopN`) → prompt within `MaxContextTokens` → `ChatAsync` through `RetryHandler` and `FallbackLlmHandler` → usage to `TokenUsageTracker` and `TechieRagTelemetry` → `RagResponse`.

### 3.1 Typed streaming and the agent layer (BRD-110, BRD-111, BRD-83…85; 2026-09-24)

**Typed streaming contract (core, `TechieRag.Models` / `TechieRag.Abstractions`).** Later providers (local model, subscription) implement it:

```csharp
// ILlmProvider — additive, with a default interface implementation (ADR-005/013)
IAsyncEnumerable<LlmStreamEvent> ChatStreamEventsAsync(
    IReadOnlyList<ChatMessage> messages, LlmCompletionOptions? options = null, CancellationToken cancellationToken = default);

public enum LlmStreamEventKind { TextDelta, ToolCall, Completed, Thinking }   // Thinking added last (BRD-195)
public sealed class LlmStreamEvent
{
    LlmStreamEventKind Kind; string? Text; ToolCall? ToolCall; TokenUsage? Usage; string? FinishReason; string? ModelName;
    static LlmStreamEvent FromText(string); FromThinking(string); FromToolCall(ToolCall); FromCompleted(TokenUsage, string finishReason, string modelName);
}
// TechieRag.Llm.LlmStreamEventExtensions
static IAsyncEnumerable<string> ToTextStreamAsync(this IAsyncEnumerable<LlmStreamEvent>, CancellationToken = default);
```

- **Order:** zero or more `TextDelta`, then zero or more `ToolCall` (each complete: id, name, full arguments JSON), then exactly one `Completed` (usage, finish reason, model), always last.
- **Thinking (BRD-195…202, done 2026-10-29):** `Thinking` events, normally first; whole replies carry `LlmResponse.Thinking`. Never in answer text. `Llm/ThinkBlockSplitter` splits a leading `<think>` block. Read from each vendor's reasoning field. `ProviderState` carries Anthropic's signed blocks.
- **Built-in providers:** all six override it. Each `ChatStreamAsync` is `ChatStreamEventsAsync(...).ToTextStreamAsync()`, so text and typed paths cannot drift; `CompleteStreamAsync` still delegates to `ChatStreamAsync`. Tool-call fragments are joined per vendor (`Llm/OpenAIStreamReader` by `index`, `Llm/AnthropicStreamState`); Ollama and Gemini send calls whole. Each raises `OnCompletionCompleted` once, with `InvolvedToolCalls` and cache-read tokens.
- **Decorators:** `RetryHandler` (circuit breaker, no mid-stream retry) and `FallbackLlmHandler` (fails over before the first event) forward it.
- **Default for custom providers** (`Llm/LlmStreamEventFallback`): with tools, or when `SupportsStreaming` is false, it replays `ChatAsync` as text, tool calls, completed; otherwise it turns `ChatStreamAsync` into text deltas with estimated usage. A custom provider whose `ChatStreamAsync` calls the typed method must override the typed method too, or the defaults recurse.

**Streaming agent loop (core).** `AgentLoopRunner.RunStreamAsync(List<ChatMessage>, LlmCompletionOptions?, IProgress<AgentStep>?, CancellationToken) → IAsyncEnumerable<AgentStreamEvent>` (`AgentStreamEventKind`: `TextDelta`, `ToolCallRequested`, `ToolExecuted`, `Completed`). Model calls go through `ChatStreamEventsAsync`; tool calls run through the constructor's `IToolHandler` (registry, composite or guarded) as in `RunAsync`, with the same messages and `AgentStep` trace. `Completed.Response.Usage` is summed over the run; `MaxIterationsReached` flags a forced final answer.

**Agentic retrieval contract (core, `TechieRag.Agentic`, zero packages; ADR-009).** `IRetrievalSource` (`TechieRagRetrievalSource` over `ITechieRag` with an explicit rerank switch, `DelegateRetrievalSource` over delegates), `RetrievalToolOptions` (TopK 5, MaxTopK 20, MaxSearchesPerTurn 4, WeakScoreThreshold 0.55, NoneScoreThreshold 0.35, MaxChunkChars 1500), `RetrievalTurnState` (budget, refs S1… stable per chunk across turns, typed `Collected` results, `Searches` traces; `BeginTurn()` per user turn), `RetrievalTrace`, `KnowledgeBaseTools` (descriptions, schemas, `ExecuteSearchAsync` → JSON: `status` strong / weak / none / limit_reached, budget counters, `results[]` with refs, scores and text), `AgenticInstructions.Default` / `WithDomainGuidance`, and `ToolRegistry.RegisterKnowledgeBase(source, options, state)`. Model-facing strings are invariant English.

**`TechieRag.Agents` (ADR-008/011).** `TechieRagAgentBuilder(ITechieRag)` → `ITechieRagAgent` (`Agent : AIAgent`, `Rag`, `CreateSessionAsync`, `AskAsync` → `AgentRagResponse` (answer, sources, searches, pending approvals), `AskStreamAsync` → `RagStreamEvent`s). `Build()` wraps the chosen `IChatClient` in `FunctionInvokingChatClient` (cap `WithMaxToolIterations`, default 8), creates a `ChatClientAgent` whose `AIContextProviders` include `RetrievalContextProvider` (one `RetrievalTurnState` per `AgentSession`, tools served through adapter 2a over a `ToolRegistry`), and applies `AgentStepReporter` when `WithTrace` is set. Adapters in `Interop/`: `LlmProviderChatClient` (`ILlmProvider` → `IChatClient`), `ToolHandlerFunctions` / `ToolHandlerAIFunction` (`IToolHandler` → `AITool`; confirmation → `ApprovalRequiredAIFunction`), `AIToolHandler` (`AITool` / `AIAgent` → `IToolHandler`), `AgentStepReporter.WithAgentSteps` (middleware → `IProgress<AgentStep>`), `ConversationMemoryChatHistoryProvider`. DI: `AddTechieRagAgent(Action<TechieRagAgentBuilder>)` registers `ITechieRagAgent` and a keyed `AIAgent` (`"techierag"`). Not used: `HarnessAgent`, hosted tools, MAF exporters.

### 3.2 `TechieRag.Local` (BRD-96…109, ADR-014; 2026-09-24)

**One provider, two engines underneath (BRD-97, amended 2026-12-29).** An app sees only `LocalLlmProvider : ILlmProvider`. Everything observable sits above the internal seam, so runtimes behave alike: chat template (`ChatTemplateFormatter`: ChatML, Phi-3, Llama 3, Gemma), stop sequences (`StopSequenceFilter`, never partly streamed), `LocalPromptTooLongException` before inference, `MaxTokens` clamped, usage from the tokenizer, stream order, `OnCompletionCompleted` once. `ChatStreamAsync` is `ChatStreamEventsAsync(...).ToTextStreamAsync()`; `ChatStreamEventsAsync` is overridden. `CompleteAsync<T>` sends `T`'s JSON schema (`JsonSchemaExporter`) with JSON mode so a runtime can constrain to it, then parses strictly. `SupportsToolCalling` is true for the catalogue models (`Qwen25Instruct05B`, `Phi3Mini4kInstruct`); tool calls are prompted and parsed in managed code, so `AgentLoopRunner` runs tools on the in-process model.

```csharp
internal interface ILocalLlmRuntime   // OnnxGenAiRuntime (ONNX folder) or LlamaCppRuntime (one GGUF file)
{
    string Name { get; }                       // logs only
    LocalModelFormat Format { get; }           // OnnxGenAi, Gguf (Test for the scripted stand-in)
    ILocalTokenizer LoadTokenizer(string modelDirectory);
    ILocalLlmModel Load(string modelDirectory, int contextSize, int? threads);
}
internal interface ILocalLlmModel : ILocalTokenizer   // CountTokens(text): special tokens parsed, no BOS
{
    IAsyncEnumerable<string> GenerateAsync(string templatedPrompt, LocalGenerationSettings settings, CancellationToken ct);
}
```

**Load path (lazy; `LoadAsync` pre-loads).** Engine from the model: a GGUF file (`FromHuggingFace(repository, "x.gguf", revision)`, optional `WithAdapter` LoRA) → `LlamaCppRuntime` (`libtechierag_llama`: llama.cpp v1.2.0 from its SHA-256-pinned archive, for osx-arm64, maccatalyst-arm64; Metal); otherwise `OnnxGenAiRuntime` (`LocalRuntimeSelector.ForCurrentPlatform()`: Windows and Linux x64/Arm64, Apple-silicon macOS, Android, iOS and Mac Catalyst; null on an Intel Mac (no native library), so a load throws `PlatformNotSupportedException`) → pick the model's file set for that format (one per model; without a default address, missing files need `TECHIERAG_MODEL_BASE_URL`) → if files are missing, `MemoryGate` first (BRD-185) → `LocalModelStore.EnsureAsync`: terms (`LocalLlmOptions.TermsAccepted` or `ConfirmTermsAsync`; otherwise `LocalModelTermsNotAcceptedException` carrying the terms URL, no request sent) → `ModelDownloadService.DownloadAsync` (size first, `.part` resume, progress; mirror `TECHIERAG_MODEL_BASE_URL`) → SHA-256 against the catalog (mismatch deletes; `.techierag-verified` avoids re-hashing) → `MemoryGate` (weights + cache × context + 256 MB against free memory; `LocalModelMemoryException`) → `runtime.Load`. Pre-download reads (BRD-185): `IsRuntimeAvailable`, `EstimateRequiredMemoryBytes`, `AvailableMemory.Read()`.

**Pictures (BRD-203…209).** `LocalLlmProvider` implements the core's `IMultimodalLlmProvider`. `LocalModel.ReadsImages` comes from `genai_config.json` (`vision`); `OnnxGenAiModel` runs image turns through `MultiModalProcessor`, and a text-only model throws.

**Core side (additive).** `LlmSource.Local`; `LlmConnectorCatalog` row `local` (no endpoint, no key, no prefixes, so only `local/<model>` routes there); `LlmProviderFactory` and `TechieRagBuilder.CreateLlmProviderFromConfig` arms call `LocalLlmProviderRegistry.Create`, which `LocalLlm.Register()` fills (every `UseLocalLlm()` overload calls it).

### 3.3 `TechieRag.Media` (BRD-235…241; 2026-12-24)

`MediaGenerator`: `GeneratePictureAsync` writes a PNG, `GenerateVideoAsync` an MP4 with sound, `EnsureModelAsync` only downloads; progress through `IProgress<MediaProgress>`. All in the app's process; H3 starts only FFmpeg.

**Carried engines.** Sources in the repository, one library each, built by `BuildTechieRagMediaNative`.

| Engine | Source | Where it came from | Licence | Built by |
|---|---|---|---|---|
| MiniMax H3 video | `native/h3/` (h3.c's library files; its CLI, `linenoise` and tests left out) | `https://github.com/antirez/h3.c` `main`, fetched 2026-12-24 (files of 2026-08-11, `0.1.0-dev`), by Salvatore Sanfilippo | MIT; ccv kernels BSD-3-Clause | `make` + `clang` → `libtechierag_h3.dylib` + `h3_shaders.metal` |
| stable-diffusion.cpp pictures | `native/stable-diffusion.cpp/` with `ggml/` | `https://github.com/leejet/stable-diffusion.cpp` tag `master-1292-3375dd8`; ggml `leejet/ggml` `a40bdf15`, the pinned submodule | MIT | `cmake` (`PATH` or `TECHIERAG_CMAKE`) → `libtechierag_sd.dylib` |

**How h3 runs.** `h3_generate` loads and frees each phase in turn; references select Ref2VA. Patches: shader path from `H3_SHADER_PATH`; FL2VA transformer optional.

**Models.** `HuggingFaceDownloader` fills `<ModelRoot>/media/<model>/`: resumable, SHA-256 checked, token only to huggingface.co, identical files hard-linked. Talking model: Ref2VA plus shared encoders, 144 GB (h3 reads only BF16). Pictures: SD-Turbo, 5.2 GB.

**Memory.** `VideoRequest.LowMemory` (default) streams the transformer from disk; one generation at a time.

**Package (BRD-241).** A macOS job in each publishing workflow packs it at the tag's version; natives under `runtimes/osx-arm64/native/`, copied beside the program by `buildTransitive/TechieRag.Media.targets`; the pack check requires them.

**Layout (BRD-242…248, planned 2026-12-25).** `IMediaGenerator`, one per model, describes itself (route, inputs, outputs, limits, platform, files with source and revision, engine) and has one call, `GenerateAsync(input, progress, cancellation)`. One input type per kind of work (picture from text, clip from text, clip from a picture, talking clip) on one base type; a new kind adds a type, never a member. `MediaGeneratorFactory.CreateForModel(route, options)`, as `ImageGenerationProviderFactory`: an app registers its own; an unknown route is refused with the known ones. Two implementations moved from today's code: pictures (stable-diffusion.cpp) and H3 (frame grid, low memory). Each checks its own input before any download (H3: max 9 pictures, 3 voices, 12 files; voices 2–15 s, 15 s total). `MediaGenerator` keeps its published surface and calls the factory. A clip is proven by its words through a local `ISpeechToText` adapter.

**Roadmap (after the owner's answer on the decision page).** `IMediaEditor` through the system FFmpeg, with one FFmpeg finder moved out of `NativeEnvironment.PrepareH3`: cut, join, lay sound over, take sound off, size or shape, speed, frames out, burn subtitles (after a subtitle-filter check). A Wan text-to-video implementation through stable-diffusion.cpp's `sd_generate_video` (480p, silent); before its download the owner sees the files, total size, free space, memory stop and time limit, and it starts on his yes. Not built: other platforms, other picture models, first-frame video.

### 3.4 `TechieRag.Terminals` (BRD-292…302; 2026-12-29)

`TerminalHost` keeps sessions (id `term-…`, never a PID or title) per host-given `TerminalScope(account, workspace)`; `TerminalToolHandler : IToolHandler` offers seven `terminal_*` tools, none unless `TerminalOptions.Enabled` (default off).
- **Pseudoterminal:** libSystem P/Invoke on macOS and Catalyst (`openpty`, `posix_spawn` + `SETSID`, terminal as fd 0); ConPTY in a kill-on-close job on Windows. No native binary.
- **Output:** raw bytes to the host's window; a bounded numbered transcript; `TerminalScreen` rebuilds the screen; the model gets only `SecretFilter`ed plain text.
- **Approval:** each operation through the host's `ITerminalAuthorizer`; password and permission prompts, hidden entry and shell commands outside `AllowedPrograms` refused; owner typing drops pending agent input. Close ends only the session's processes and keeps the last screen.

## 4. Data model

The library owns no schema beyond the tables its stores create on first use, with `IF NOT EXISTS` DDL and no schema version (Open question 6).

```mermaid
erDiagram
  DOCUMENTS ||--o{ CHUNKS : "has"
  TRTHREAD ||--o{ TRMESSAGE : "holds"
  TRWORKSPACE ||--o{ TRWORKSPACEDOCUMENT : "pins"
  DOCUMENTS {
    string Id PK
    string Name
    string SourcePath
    int ChunkCount
    string IngestedAt
    string Metadata
  }
  CHUNKS {
    string Id PK
    string DocumentId FK
    string Text
    blob Vector
    int PageNumber
    int ChunkIndex
    string Metadata
    string CreatedAt
  }
  TRTHREAD {
    string ThreadId PK
    string UserId
    string WorkspaceId
    string Title
    string CreatedAt
    string UpdatedAt
  }
  TRMESSAGE {
    string MessageId PK
    string ThreadId FK
    string Role
    string Content
    string ContentJson
    string SourcesJson
    string CreatedAt
  }
  TRWORKSPACE {
    string WorkspaceId PK
    string Name
    string SystemPrompt
    string LlmModel
    float SimilarityThreshold
    int TopK
    int RerankEnabled
    string ChatMode
  }
  TRWORKSPACEDOCUMENT {
    string WorkspaceId PK
    string DocumentId PK
    string ContentHash
    int IsPinned
    string AddedAt
  }
```

| Entity | Key fields | Notes |
|---|---|---|
| `Documents` (SQLite, pgvector) | `Id` text PK; `Name`, `SourcePath`, `ChunkCount`, `IngestedAt`, `Metadata` (JSON / JSONB) | Created at `SqliteVecStore.cs:80`, `PgVectorStore.cs:90`. No table prefix, so a shared host database sees `Documents` and `Chunks` unqualified. |
| `Chunks` (SQLite, pgvector) | `Id` text PK; `DocumentId` FK cascade; `Text`; `Vector` BLOB (SQLite, raw float32) or `Embedding vector(N)` (pgvector); `PageNumber`, `ChunkIndex`, `Metadata`, `CreatedAt`; index `IdxChunksDocument`; pgvector adds `IdxChunksEmbedding` (ivfflat, cosine) | On SQLite the sqlite-vec extension is never loaded (`SqliteVecStore.cs:118`): every search is a managed cosine scan. On pgvector the ivfflat index is built on an empty table. |
| Qdrant `techierag_chunks`, `techierag_documents` | Point id = GUID, or MD5 of the string id; payload `DocumentId`, `Text`, `CreatedAt`, optional `PageNumber`, `ChunkIndex`, `Metadata`; documents collection has a 1-dimension dummy vector | Names configurable via the constructor. No payload index on `DocumentId`. |
| `TrThread`, `TrMessage` | `ThreadId`, `MessageId` PKs; indexes `IxTrThreadUserId`, `IxTrMessageThreadId` | `RelationalConversationStore.cs:49`; the only migration in the library is `ALTER TABLE TrMessage ADD COLUMN ContentJson` (attempt and swallow, line 104). Dates are text on both engines. No foreign keys. |
| `TrWorkspace`, `TrWorkspaceDocument` | `WorkspaceId` PK; composite PK (`WorkspaceId`, `DocumentId`); index on `ContentHash` | `RelationalWorkspaceStore.cs:42`. |
| Vector dimension | the embedder's `Dimensions`, passed into every store at `Build()` | Since 2026-09-25 (BRD-158, REQ-RAG-106): pgvector and Qdrant take the embedder's size (1024 bge-m3, 384 all-MiniLM-L6-v2, 1536 Cohere and OpenAI, 3072 Gemini); 1024 is the fallback when a provider reports none. |
| Model caches (files) | `<LocalApplicationData>/TechieRag/models/<model>/` (`ModelRoot`, core `Models/ModelRoot.cs`): `bge-m3` (2.3 GB, desktop default), `all-minilm-l6-v2` (91 MB, Android and iOS default), `bge-reranker-v2-m3` | Since 2026-09-24 (BRD-89, REQ-RAG-053); host override `UseModelRoot` / `ModelRoot.Set` / `TECHIERAG_MODEL_ROOT`; a complete copy under the old `<TechieRag.Embedded.dll folder>/models/` is still read. The live tests expect `~/.cache/techierag-models/` instead (Open question 7). |
| Consumer repository files | `.techierag/TechieRag-AI-Reference.md`, `.claude/commands/techierag.md`, `.opencode/command/techierag.md` | Written by `build/TechieRag.targets` after every build (ADR-006). |

## 5. Cross-cutting

- **Identity:** as Q4; the vendor session goes to the host through `ISubscriptionSessionStore`.
- **Configuration:** three equivalent entry points (builder, `IConfiguration` section, config object). The `IConfiguration` path drops some settings (Open question 5). Two environment variables redirect model downloads. `EmbeddingSource.Embedded` through `UseEmbedding` throws by design; callers use `UseEmbedded()` from the Embedded package.
- **Logging:** as Q5.
- **Telemetry:** `Diagnostics/TechieRagTelemetry` holds one `ActivitySource` and one `Meter`, both named `TechieRag`, gated by `TechieRagTelemetry.Enabled`; instruments `techierag.llm.*`, `techierag.ingestion.*`, `techierag.search.*`; the only activity is `TechieRag.Search`. `TechieRag.Telemetry` turns exporters on. Events: `OnCompletionCompleted`, `OnEmbeddingCompleted`, `OnBudgetAlert`, `OnUsageRecorded`, `ContextTruncated`, `ModelDownloadService.ProgressChanged`.
- **Errors:** providers throw; `RetryHandler` absorbs transient failures (exponential backoff, HTTP 429 with `Retry-After`, circuit breaker after 5 failures, 120 s timeout) and `FallbackLlmHandler` fails over. A vector store read from an unreachable server throws, never returns an empty list (REQ-RAG-044). Flow refusals reach the user as `FlowMessage` codes with arguments, never English sentences, so the host can localise (REQ-RAG-050).
- **Resilience and budgets:** `ResilienceConfig` defaults (3 retries, 1 s initial, 30 s cap, ×2), `UsageTrackingConfig` budgets from 0 to `long.MaxValue` with an alert threshold and optional blocking.
- **Concurrency:** SQLite is single-process by design; each operation opens its own connection and re-applies `PRAGMA foreign_keys`.
- **Naming and style:** as `docs/TechieRag-Coding-Standards.md` records (Open question 9).
- **Packaging:** SourceLink, `snupkg` symbols and the MIT licence on `TechieRag` and `TechieRag.Embedded`. Versions are stamped from the release tag at pack time; `1.0.0` in the csproj is a standing dev number.

## 6. Decisions log

One row per decision. Every package added to the project has a row saying why.

| Date | Decision | Why | Status |
|---|---|---|---|
| 2026-06-25 | ADR-001: document the shipped stack as-is; `net10.0` class libraries | Brownfield baseline | done |
| 2026-06-25 | ADR-002: every backend (embedding, vector store, processor, LLM, memory, tool handler, prompt template, token tracker) behind an interface in `Abstractions/` | Swap by configuration, not code | done |
| 2026-06-25 | ADR-003: LLM and embedding providers use raw `HttpClient` + `System.Text.Json`, no vendor SDKs | A light core, uniform across vendors | done |
| 2026-06-25 | ADR-004: the embedded model is downloaded on first use, never packed | 2.3 GB is too big for a NuGet package; offline after the first run | done |
| 2026-06-25 | ADR-005: v2 (LLM, RAG, agents) is additive; `LlmSource.None` keeps v1 behaviour | Backward compatibility for every v1 consumer | done |
| 2026-06-25 | ADR-006: `buildTransitive` MSBuild targets install the AI skill files into the consumer's repository | `/techierag` guidance with no manual step | done |
| 2026-06-25 | Packages `Dapper`, `Npgsql` + `Pgvector`, `Qdrant.Client`, `Microsoft.Data.Sqlite` + `SQLitePCLRaw.lib.e_sqlite3` | One data helper and one client per store; the SQLite raw pin closes GHSA-2m69-gcr7-jv3q | done |
| 2026-06-25 | Packages `PdfPig`, `DocumentFormat.OpenXml`, `HtmlAgilityPack`, `Markdig`, `Tomlyn` | One parser per document format processor | done |
| 2026-06-25 | Packages `Microsoft.Extensions.{Configuration,DependencyInjection,Logging}.Abstractions`, `Options`, `Configuration.Binder` | Abstractions only; no framework lock-in | done |
| 2026-06-25 | Package `Azure.AI.OpenAI` 2.1.0 | The Azure OpenAI embedding provider (the LLM providers stay raw HTTP) | done |
| 2026-06-25 | Packages `Microsoft.ML.OnnxRuntime` (+ `.Managed`), `Microsoft.ML.Tokenizers` in `TechieRag.Embedded` only | Offline inference stays out of core | done |
| 2026-07-17 | ADR-007: the sample app becomes TechieDesk, a product in the monorepo; repo split deferred | Owner repositioning; superseded by ADR-010 | superseded |
| 2026-07-29 | Add `net8.0` to `TechieRag` and `TechieRag.Telemetry` (GAP-LIB-21) | Wider reach; `TechieRag.Embedded` stays `net10.0` for ONNX Runtime | done |
| 2026-07-31 | `IVectorStore` set fixed at SQLite, pgvector, Qdrant (BRD-125 re-scope, `REQ-RAG-044`) | Three stores cover local, server and managed; more wait for demand | done |
| 2026-08-01 | Flow orchestration built in core with zero new packages: conditions are data, not delegates; termination triple-bounded (`AllowCycles`, `MaxSteps`, validation) | A flow is stored user data; a delegate cannot be stored, shown or validated (`REQ-RAG-042`) | done |
| 2026-08-02 | User-visible flow refusals carry `FlowMessage` codes with arguments (`REQ-RAG-050`) | The host, not the library, renders the sentence in the user's language | done |
| 2026-08-09 / 2026-09-03 | Packages `OpenTelemetry`, `.Exporter.Console`, `.Exporter.OpenTelemetryProtocol` in `TechieRag.Telemetry` only (`REQ-RAG-036`, BRD-117) | The core links no exporter (REQ-NFR-008) | done |
| 2026-08-09 / 2026-09-03 | Two feeds: GitHub Packages on push and tag; nuget.org by manual dispatch on the release tag through Trusted Publishing; the tag is the version | Owner's standard for every library (`DECISIONS.md`) | done |
| 2026-09-03 | ADR-008: `TechieRag.Agents` on Microsoft Agent Framework as a sibling package; nothing MAF-shaped enters core | MAF's ecosystem is worth adopting; its monthly cadence is not worth forcing on every consumer (BRD-84) | done 2026-09-24 (`src/TechieRag.Agents`) |
| 2026-09-03 | ADR-009: the agentic retrieval contract lives in core (`TechieRag.Agentic`) and both loops bind it (BRD-83) | One tested contract, not two drifting prompts | done 2026-09-24 (`src/TechieRag/Agentic`) |
| 2026-09-03 | ADR-010: TechieDesk moves to its own repository and consumes the packages (BRD-87) | It consumes the library exactly as a customer does | done 2026-09-24 |
| 2026-09-03 | ADR-011: seam adapters are public API of `TechieRag.Agents` (BRD-85) | One provider configuration and one tool catalogue per consumer | done 2026-09-24 (`src/TechieRag.Agents/Interop`) |
| 2026-09-24 | ADR-012: the app is renamed Sevak at the split; one product, one name; freemium, limited not gated; private until v0.1 | Owner decisions 1 to 6 (`docs/TechieRag-Update-Brief.md`); renaming is free only at creation | done (rename, split, deletion here 2026-09-24) |
| 2026-09-24 | ADR-013: typed streaming events on `ILlmProvider`, additive, before `TechieRag.Local` exists (BRD-110, BRD-111) | Chatur TR-RAG-002; six providers once, not seven twice; keeps 1.0.x | done 2026-09-24 (`ChatStreamEventsAsync`, `AgentLoopRunner.RunStreamAsync`; §3.1) |
| 2026-09-24 | `Microsoft.Agents.AI` 1.22.0, `Microsoft.Extensions.AI` and `.OpenAI` 10.10.0 in `TechieRag.Agents` only (nuget.org, 2026-09-24; 1.22.0 replaces the proposal's 1.20.0 and needs MEAI 10.10.0) | MAF agent, sessions, middleware, approval; MEAI function invocation; OpenAI SDK route. Brings `OpenAI` 2.13.0, unified with core's `Azure.AI.OpenAI` 2.1.0 | done |
| 2026-09-24 | ADR-014: `TechieRag.Local` as a sibling package; one public provider over an internal per-platform runtime; weights downloaded, never packed (BRD-96…109) | MyDiary TR-RAG-001; neither LLamaSharp nor ONNX Runtime GenAI was proven on all four platforms, so no bet on one | built 2026-09-25: ONNX Runtime GenAI on all four platforms |
| 2026-09-24 | `TechieRag.Local` references `TechieRag.Embedded` and no inference package yet | Reuses `ModelDownloadService` and the mirror (BRD-100); the runtime followed the owner's decision | done 2026-09-25: GenAI 0.16.0 referenced, `TechieRag.Embedded` on ONNX Runtime 1.30.0 |
| 2026-09-24 | ADR-015: subscription sign-in is in scope; the host drives the browser; vendor terms are dated facts in the catalog, never rules in code (BRD-112…114) | Chatur TR-RAG-001; owner: who signs in decides personal or team use | done 2026-09-25 (REQ-RAG-069, REQ-RAG-070, REQ-FN-062) |
| 2026-09-24 | ADR-016: platform groundwork lives in the packages: per-user app-data model root, `buildTransitive` native wiring in `TechieRag.Embedded` and `TechieRag.Local`, small default model on phones, the probe app (BRD-88…95) | Otherwise every MAUI app solves these by hand | done 2026-09-25 (REQ-RAG-053…056, REQ-FN-054…057) |
| 2026-09-24 | Pass the embedder's `Dimensions` into every vector store at `Build()` | Stores were fixed at 1024; Cohere, OpenAI and Gemini embedders make other sizes (Open question 2) | done 2026-09-25 (REQ-RAG-106) |
| 2026-09-24 | Pack and publish `TechieRag.Telemetry` in both workflows with the others' SourceLink and symbol settings | It existed, was tested and referenced, and was never published (Open question 4) | done 2026-09-25 (REQ-FN-065) |
| 2026-09-24 | Remove the automatic nuget.org job from `publish-github-packages.yml` | Against the 2026-09-03 decision: the public feed publishes only by manual dispatch (Open question 3) | done 2026-09-25 (REQ-FN-067) |
| 2026-09-25 | ONNX Runtime GenAI is the local engine on Windows, Android, iOS and Mac Catalyst; LLamaSharp and GGUF leave the catalogue; `TechieRag.Embedded` moves to ONNX Runtime 1.30.0 | Measured on Windows and an M4 Max; the only one of the two that runs on iOS (`DECISIONS.md` 2026-09-25) | done (REQ-RAG-057/058, REQ-FN-058) |
| 2026-12-29 | llama.cpp v1.2.0, carried as `libtechierag_llama`, is `TechieRag.Local`'s second engine, for GGUF only; ONNX models, defaults and API unchanged; reverses only "GGUF leaves the catalogue" | Owner 2026-12-01; no separate program (`DECISIONS.md`) | built, packed by the macOS jobs; macOS, Mac Catalyst proven (BRD-97, BRD-282…285) |
| 2026-09-25 | `LocalModel.FromHuggingFace(repository, folder, version)`: any ONNX Runtime GenAI model; files and licence from Hugging Face's API, each fingerprint-checked, version pinned | Any model, as in LM Studio, keeping the tamper check (owner decision 1, 2026-09-25) | done 2026-09-25 (BRD-166, REQ-RAG-108) |
| 2026-09-25 | The phone default is the library's own Qwen2.5 0.5B conversion on the owner's Hugging Face account, pinned by version | 317 MB, 0.5 GB memory, twice as fast as Gemma 3 1B, Apache-2.0 (owner decision 2, 2026-09-25) | done 2026-09-25 (pinned to one commit) |
| 2026-09-25 | The AI reference and the two installed persona files (ADR-006) are refreshed in the phase of the features they describe; a test in `tests/TechieRag.Tests/Documentation` fails the build when a shipped builder method is missing | The installed agent still described v2 after phase 2 (BRD-167) | done 2026-09-25 (REQ-FN-070) |
| 2026-10-01 | Keys come only through code: `AddTechieRag(IConfiguration)` binds every non-key field and refuses `ApiKey` or `Llm.Headers` in the section; keys come from the builder, a coded `TechieRagConfig`, or `AddTechieRag(IConfiguration, Action<TechieRagBuilder>)`. Connection strings stay bindable | Owner, 2026-10-01; a key in appsettings is easily committed and an ignored key is hard to debug, so it is refused naming the code method (BRD-20, BRD-159) | done 2026-10-01 (REQ-FN-066, REQ-FN-001) |
| 2026-10-03 | Mail actions (move, Gmail label, Trash, dry run) are a separate type in `Connectors/Email/` (`ImapMailActions`) sharing the connection and login code; `ImapMailTransport` stays read-only | Sevak TR-RAG-046; ingesting a mailbox can never change it (BRD-169, BRD-170) | done 2026-10-03 (REQ-RAG-110/111, `ImapMailActions`, `ImapSession`) |
| 2026-10-03 | Trash = move to the server's Trash (`\Trash` special-use, or `[Gmail]/Trash`); never a permanent delete | A mistake must be recoverable in the user's mail client | done 2026-10-03 (REQ-RAG-110/111, `ImapMailActions`, `ImapSession`) |
| 2026-10-03 | Move uses `MOVE` (RFC 6851) when advertised, else `UID COPY` + `\Deleted` + `UID EXPUNGE` (UIDPLUS) of that message only; a server with neither gets a coded refusal | A plain `EXPUNGE` would purge every message the user had flagged deleted | done 2026-10-03 (REQ-RAG-110/111, `ImapMailActions`, `ImapSession`) |
| 2026-10-03 | Labels use Gmail's `X-GM-LABELS`; elsewhere a label request returns a coded "labels not supported", never an IMAP keyword | Outlook categories are not on IMAP; an unseen keyword would look like success | done 2026-10-03 (REQ-RAG-110/111, `ImapMailActions`, `ImapSession`) |
| 2026-10-06 | A pack-time check: packed assemblies carry the package version; tests never rebuild | 1.0.9 to 1.1.1 shipped net10.0 at 1.0.0.0 | done (BRD-173) |
| 2026-10-06 | Sevak's unfixed feedback is phase 3 | Phase 2 awaits UAT and would pass 100 items | done (`TechieRag-P3-BRD.md`) |
| 2026-10-06 | A database with no folder goes to `<TechieRag data root>/data/<app name>/`, following the models' override; an existing `techierag.db` in the running folder is kept with a warning | Moving files would make an upgraded app look empty; apps never share a database | planned (BRD-182) |
| 2026-10-06 | Add `IWorkspaceManager`; `GetWorkspaceManager()` keeps its return type | Testable, no caller breaks | planned (BRD-176) |
| 2026-10-06 | Text ingestion takes an optional key that replaces the earlier document | Re-syncs stored copies | planned (BRD-179) |
| 2026-10-06 | Parsed mail gains an optional notes list | Skipped content vanished; an addition breaks no caller | planned (BRD-180) |
| 2026-10-29 | Thinking is its own event (`Thinking`, last enum member) and field (`LlmResponse.Thinking`) | Keeps answers clean and old enum values | done (BRD-195/196) |
| 2026-10-29 | Thinking is asked for only by `MaxReasoningTokens` / `ReasoningEffort`, off by `DisableReasoning`; no new option | It costs tokens; the switches exist | done 2026-10-29 (BRD-197…199) |
| 2026-10-29 | Anthropic sends thinking blocks, with signatures, back on tool-use turns | The service refuses the turn otherwise | done 2026-10-29 (BRD-197) |
| 2026-10-29 | `ThinkBlockSplitter` reaches `TechieRag.Local` by `InternalsVisibleTo` | No new public surface | done 2026-10-29 (BRD-200) |
| 2026-10-29 | Encrypted reasoning and `redacted_thinking` are never shown; the subscription sends its summary | The services send no readable text | done 2026-10-29 (BRD-201) |
| 2026-11-05 | Local pictures use the core's `IMultimodalLlmProvider`, `ChatImage`, `ChatContentPart`; bytes only | Same app code local and hosted; nothing fetched | done 2026-11-05 (BRD-205) |
| 2026-11-05 | Reads-pictures comes from `genai_config.json`; text-only models throw, never drop | Works for any repository; no silent wrong answer | done 2026-11-05 (BRD-206, BRD-209) |
| 2026-11-05 | Phi-3.5-vision (CPU, the pictures default) and Phi-4-multimodal (GPU); GPU engine DirectML, opt-in package; no phones | Owner, Decision Request 2026-11-05 | CPU done; GPU blocked (BRD-204) |
| 2026-11-07 | Host-data skill behind interfaces (ADR-002); `IImageGenerationProvider` on raw HttpClient (ADR-003); PostgreSQL proven on a harness-started PostgreSQL 18; no new package | Sevak phases 4 and 5 consume them (owner, 2026-11-07) | done (BRD-210 to BRD-213) |
| 2026-11-08 | `openai-compatible` and `azure-openai` image routes reuse the OpenAI image format | Owner, 2026-11-08 | done (BRD-214, BRD-215) |
| 2026-11-19 | PostgreSQL, Qdrant in sibling packages found by assembly name; Azure embeddings on HttpClient | TrStudio TR-RAG-006 | done (BRD-226) |
| 2026-11-19 | `EmbeddedModel.BgeM3Int8`, opt-in; no batching | Sevak TR-RAG-065: about 3 times faster | done (BRD-223) |
| 2026-11-19 | GPU picture model deferred; no Intel Mac engine | Owner, decisions 1C, 2B | done |
| 2026-12-24 | New package `TechieRag.Media`: pictures and talking video in the app's process; no ComfyUI, no model program | Owner through Jarvis, 2026-12-24 | done (BRD-235…240) |
| 2026-12-24 | Carry antirez/h3.c and stable-diffusion.cpp (with ggml) as source, built by the package; two h3 patches | No separate model program allowed (§3.3) | done (BRD-238) |
| 2026-12-24 | H3 Ref2VA + shared encoders (144 GB); SD-Turbo for pictures | h3 reads only BF16; references select Ref2VA; SD-Turbo is small and open | done (BRD-235, BRD-237) |
| 2026-12-24 | Own `HuggingFaceDownloader`, not `ModelDownloadService` | Needs a token and shared-file links | done (BRD-237) |
| 2026-12-29 | `MediaGenerator.GetModelStatusAsync`: per file size, presence, bytes needed; total; metadata only; presence is by size, never called verified | Decision 9: options A and B share it; the small-file check stays open | built (BRD-291) |
| 2026-12-24 | Publish `TechieRag.Media` from macOS jobs | Ubuntu cannot build Mac libraries | done (BRD-241) |
| 2026-12-25 | `IMediaGenerator` per model, one implementation per engine, chosen by `MediaGeneratorFactory`; `MediaGenerator` kept | Owner, 2026-12-25 | planned (BRD-242…246) |
| 2026-12-25 | Each implementation refuses before any download | A wrong model must not start a 144 GB download | planned (BRD-247) |
| 2026-12-25 | A clip is proven by its words through `ISpeechToText` | A sound stream alone proved nothing | planned (BRD-248) |
| 2026-12-25 | Editing as `IMediaEditor` on the system FFmpeg | FFmpeg is already required | roadmap |
| 2026-12-25 | Wan video through stable-diffusion.cpp | The carried engine has the call | roadmap |
| 2026-12-29 | New package `TechieRag.Terminals`; desktop code stays out of the core and Agents | Owner | built (BRD-292…302) |
| 2026-12-29 | Own pseudoterminal, not Porta.Pty 2.2.7 | Porta.Pty fails inside Catalyst; ours passed there | built (BRD-293) |
| 2026-12-29 | Terminals off by default; host approves every operation; agent never answers password or permission prompts | Owner | built (BRD-300) |
| 2026-12-31 | Media engines count a Mac Catalyst app on Apple silicon as supported (`NativeRun.IsAppleSilicon`) | `IsMacOS()` is false in a Catalyst app on the same Mac (TrStudio TR-RAG-012) | built (BRD-303) |
| 2026-12-31 | `HuggingFaceDownloader` checks a kept file list before asking the hub: `KnownModelFiles` decides for the built-in models at their pinned revisions; for any other model `.techierag-files.json`, written after a complete download with a SHA-256 of the sorted list, counts only when that checksum matches | A model in place needs no network (TrStudio TR-RAG-013); the hub stays the authority for any fetch | built (BRD-304) |
| 2026-12-31 | Public `LocalModel.IsDownloaded()`, `GetPendingBytes()`, `DownloadAsync()` over the existing `LocalModelStore`; `IsDownloaded()` reads the final files, and all three count the LoRA adapters as loading does | An app fetches without loading (Kal TR-RAG-003) | built (BRD-305) |
| 2026-12-31 | `.techierag-verified` is written only when a file was checked | A load of a verified model writes nothing (Kal TR-RAG-005) | built (BRD-306) |
| 2026-12-31 | `pack-local.sh` at the repository root packs the nine projects in one solution build at `<next patch>-local.N` into `nupkg/local` (build cache `nupkg/local/.build`), runs the release workflows' assembly and native-file check, and keeps the last two versions it made (ledger `made-versions.txt`); `TechieRag.targets` skips the help pages when its package-store version folder contains `-local.` | Apps use today's TechieRag on the Mac without waiting for a release; the release workflows are unchanged | built (BRD-307 to 309) |

## 7. Module responsibilities

| Module | Responsibility | Depends on |
|---|---|---|
| root (`ITechieRag`, `TechieRagClient`, `TechieRagBuilder`, `TechieRagConfig`) | Public SDK surface: fluent configuration, orchestration of embed → store → search → rerank → prompt → LLM | Abstractions, Models |
| `Abstractions` | The 15 provider contracts that make every backend pluggable | (none) |
| `Models` | Immutable DTOs: `Document`, `TextChunk`, `SearchResult`, `SearchOptions`, `RagResponse`, `RagStreamEvent`, `ChatMessage`, `LlmResponse`, `LlmCompletionOptions`, `TokenUsage`, `Workspace`, `ConversationThread`, `EmbeddingStaleness`, tool types | (none) |
| `Embedding` | Eight embedding providers (Ollama, LM Studio, OpenAI-compatible, Azure OpenAI, Cohere, Gemini, HTTP, ONNX) | Abstractions, `HttpClient` |
| `VectorStores` | `SqliteVecStore`, `PgVectorStore`, `QdrantStore`: upsert, search, delete, list, stats, clear | Dapper, Npgsql, Pgvector, Qdrant.Client, Microsoft.Data.Sqlite |
| `Processors` (+ `Chunking`) | 13 format processors and 4 chunkers (recursive, token, markdown, sentence) | PdfPig, OpenXml, HtmlAgilityPack, Markdig, Tomlyn |
| `Llm` | Six LLM providers, `LlmProviderFactory`, `ModelRouter` (longest-prefix model-name routing), `ModelChooser`, `LlmConnectorCatalog`, `LlmHttpGuard` | Abstractions, Models, `HttpClient` |
| `Services` | `AgentLoopRunner`, `ToolRegistry`, `CompositeToolHandler`, `RetryHandler`, `FallbackLlmHandler`, `TokenUsageTracker`, `PromptTemplateEngine`, `InMemoryConversationMemory`, `DbConversationMemory`, `WorkspaceManager` | Abstractions, Models |
| `Orchestration` | Flow graphs (Agent, Tool, Condition, Handoff, Terminal nodes), `FlowRunner`, `FlowRuntime`, `FlowValidator`, `FlowSerializer`, guardrail chain, `GuardedToolHandler`, `AgentToolHandler`, `FlowMessage` codes | Services, Abstractions |
| `Mcp` | `McpClient`, stdio and HTTP transports, `McpToolHandler`, `McpTrustPolicy`, server registry | Abstractions, `HttpClient`, `System.Diagnostics.Process` |
| `Connectors` (`Confluence/`, `Email/`, `Http/`, `Repository/`) | `IDataConnector`, `ConnectorRunner`, sync state, rate-limited HTTP transport, IMAP and mbox mail (read-only), MIME parsing; mail actions (move, Gmail label, Trash, dry run) in `ImapMailActions` over a shared `ImapSession` that is read-only for the reading transport (BRD-169/170) | `HttpClient`, root ingestion |
| `Web` | URL fetch, site crawl with depth and link caps, page reading, `WebIngestionExtensions` | HtmlAgilityPack, `HttpClient` |
| `Persistence` | SQLite and PostgreSQL conversation and workspace stores over one relational base | Microsoft.Data.Sqlite, Npgsql |
| `Reranking` | `CohereReranker`, `JinaReranker` (API rerankers) | `HttpClient` |
| `Speech` | OpenAI-compatible speech-to-text and text-to-speech | `HttpClient` |
| `Diagnostics` | `TechieRagTelemetry`: `ActivitySource`, `Meter`, instruments | `System.Diagnostics` |
| `DependencyInjection` | `AddTechieRag(...)` ×3 | root |
| `build` | `TechieRag.targets` and the three AI skill files | MSBuild |
| `TechieRag.Embedded` | `EmbeddedEmbeddingProvider` (bge-m3), MiniLM / bge-small, `OnnxCrossEncoderReranker`, `ModelDownloadService`, `OnnxNativeLibraryResolver`, `OnnxRuntimeProbe` | core, ONNX Runtime, Tokenizers |
| `TechieRag.Telemetry` | `TechieRagTelemetryOptions`, `TechieRagTelemetryPipeline`, `AddTechieRagTelemetry` | core, OpenTelemetry |
| `TechieRag.Local` | `LocalLlmProvider`, `LocalModel`, `LocalLlmOptions`, `UseLocalLlm()`, `LocalLlm.Register()`, `LocalModelStore`, `MemoryGate`, the internal `ILocalLlmRuntime` seam | core, `TechieRag.Embedded` (download service); a runtime per platform once chosen |
| `Agentic` (core) | The agentic retrieval contract: `KnowledgeBaseTools`, `IRetrievalSource`, `RetrievalToolOptions`, `RetrievalTurnState`, `AgenticInstructions`, `ToolRegistry.RegisterKnowledgeBase` | Services, Models, `System.Text.Json` |
| `TechieRag.Agents` | `TechieRagAgentBuilder`, `ITechieRagAgent`, `RetrievalContextProvider`, the four `Interop/` seam adapters, `AddTechieRagAgent` | core, Microsoft.Agents.AI, Microsoft.Extensions.AI (+ .OpenAI) |
| `TechieRag.Terminals` | `TerminalHost`, `TerminalToolHandler`, `TerminalScreen`, `SecretFilter`, backends | core |
| `TechieRag.Media` | `MediaGenerator`, requests, `MediaModel`, `HuggingFaceDownloader`, `Interop/`; `native/` sources; planned: `IMediaGenerator`, the input types, `MediaGeneratorFactory`, the picture and H3 implementations (BRD-242…248); roadmap: `IMediaEditor` | core, two native libraries, FFmpeg |

## 8. Open questions

1. **sqlite-vec never loaded** (BRD-93), 2. **stores fixed at 1024 dimensions** (BRD-158), 3. **two nuget.org paths** (BRD-160), 4. **Telemetry unpublished** (BRD-156), 10. **progress via `Console`** (BRD-92): resolved 2026-09-24/25.
5. **The `IConfiguration` registration path is lossy.** It drops `VectorStore.ApiKey`, the embedding `Dimensions`, `ApiFormat`, `ApiPath`, `RequestDelayMs` and the `Prompt` section; `AddTechieRag(TechieRagConfig)` maps less. No `IOptions<T>` pattern exists.
6. **No store records a schema version.** The only migration is a swallowed `ALTER TABLE TrMessage ADD COLUMN ContentJson`.
7. **Model cache location.** The library writes beside `TechieRag.Embedded.dll` (read-only on phones); BRD-89 moves it to the per-user data root, and the live tests under `~/.cache/techierag-models/` should follow.
8. **`net8.0` is built but never tested**: `TechieRag.Tests` targets `net10.0` only.
9. **`ConfigureAwait(false)` is inconsistent**: about 374 uses against 305 awaits without it, mostly in older code; the Coding Standards require it.
11. **Local runtime.** Answered 2026-09-25 (ONNX Runtime GenAI) and 2026-12-29 (llama.cpp for GGUF), `DECISIONS.md`.
12. **Vendor subscription policy**: OpenAI permits personal external-tool use, Anthropic prohibits it since April 2026, others unknown (BRD-114 before BRD-112).
13. **Mobile memory limits**: phones kill an over-budget app silently; covered by `MemoryGate` (BRD-99), small defaults (BRD-91, BRD-96), the device matrix (BRD-108).
14. **Owner-run git after the split**: `tests/TechieDesk.Tests/TestResults/res.trx` is still tracked; the owner removes it with `git rm --cached`.
15. **GPU runtime for local pictures (BRD-204):** owner chose DirectML. Its GenAI package ends at 0.14.1 (ONNX Runtime 1.23); this library is on 0.16.0 and 1.30.0.
