# TechieRag — Architecture

| | |
|---|---|
| App | TechieRag |
| Kind | library |
| Size | Large |
| Stack answer set | dotnet |
| Date | 2026-09-24 |

Status: Current (read from the code 2026-09-24). The .NET library packages as built; every planned change is a Decisions-log row naming its BRD item. **Sevak**, the consuming application, has its own repository. Earlier versions: `docs/OldDocs/TechieRag-Architecture.md`, `DECISIONS.md`, `docs/TechieRag.Agents-Proposal.md`, `NUGET-PUBLISHING.md`.

## 1. Stack decisions

One row per stack question. "Source" says where the answer came from: the answer set, the owner, or the existing code.

| Q | Topic | Decision | Source |
|---|---|---|---|
| Q1 | Configuration | A `TechieRag` section of the host's `IConfiguration`, a fluent `TechieRagBuilder`, or a `TechieRagConfig`. Own environment variables: `TECHIERAG_MODEL_BASE_URL`, `TECHIERAG_RERANKER_BASE_URL` (mirrors). The host owns `appsettings.json`; keys never come through it (2026-10-01, BRD-20/BRD-159). | code (`DependencyInjection/ServiceCollectionExtensions.cs`, `TechieRag.Embedded/EmbeddedEmbeddingProvider.cs:36`); answer set for the host's layering |
| Q2 | Secrets in development | API keys come from the host in code, never appsettings; never persisted, never read from environment variables. Live tests skip without their key; PostgreSQL and image keys sit in the git-ignored `livetests.settings.json`. | code (`tests/TechieRag.Tests/*/Live/*FactAttribute.cs`); answer set (user secrets) applies to consumers, not to the library |
| Q3 | Database | No database of its own; pluggable stores: SQLite (`techierag.db`), PostgreSQL with pgvector, Qdrant. Conversation and workspace stores for SQLite and PostgreSQL; `UsePostgres` puts all three in one database. | code (`VectorStores/`, `Persistence/`); overrides the answer set's "PostgreSQL in Docker" because a library must not pick its consumer's engine |
| Q4 | Authentication | None; identity and roles belong to the consuming app. The planned subscription sign-in (BRD-112…114) authenticates the *user to an LLM vendor*, not the user to the app, and the host persists that session. | owner decision 2026-09-24 (`docs/TechieRag-Update-Brief.md` decision 8); answer set Q4 ("AppManager, or something else?") answered "none, library" |
| Q5 | Logging | `Microsoft.Extensions.Logging.Abstractions` only (`ILogger<T>`, `NullLogger` fallback), injected through `WithLogging(ILoggerFactory)` or DI. No logging framework is referenced; the host chooses Serilog or anything else. Download progress goes through `ModelDownloadService` (BRD-92, resolved 2026-09-24). | code (39 files use `ILogger`); overrides the answer set's Serilog because a package must not pin a sink |
| Q6 | Tests | xUnit 2.9.3 with coverlet, `tests/TechieRag.Tests` (1,162 tests on 2026-11-05). Live tests are gated by `FactAttribute`s that set `Skip`. No mocking library; doubles in `TestDoubles/`. A second test project, `tests/TechieRag.Agents.Tests`, covers the Agents package (BRD-84; 2026-09-24) so the core suite never loads Agent Framework; its live LM Studio tests are gated by `LiveLmStudioFactAttribute` (`TechieRagLiveLmStudioModel`). | code; answer set (xUnit) |
| Q7 | Layout and naming | `src/` holds one folder per package (`TechieRag`, `.Embedded`, `.Telemetry`, `.Agents`, `.Local`); `tests/` the test projects; `samples/` the probe app (BRD-94). Package id equals folder name equals root namespace. There is no executable head: the "primary project" is the core package `TechieRag`. | code (`TechieRag.slnx`); answer set Q7 for `src/` and `tests/` |
| Q8 | User interface | None. The library ships no UI. Sevak (TrBlazeUI, MAUI Blazor Hybrid) and MyDiary (MAUI) are its consumers and own their screens. | code; owner (`docs/TechieRag-Update-Brief.md` decision 3) |
| Q11 | Standing rules | (1) Logs under the build output, not the root. (2) Everything under `src/`, `tests/`, `samples/` or `docs/`. (3) Agents never run git. (4) Core uses raw `HttpClient` + `System.Text.Json`; heavy dependencies (ONNX Runtime, OpenTelemetry, Agent Framework, local or native runtimes) go in sibling packages. (5) XML docs on every public member. (6) `ILlmProvider` changes are additive; `LlmSource.None` keeps v1 behaviour. | answer set defaults (1, 2); `AGENTS.md` (3); ADR-003/005/008/014 (4, 6); Coding Standards (5) |

Q9 (hosting) and Q10 (production secrets) do not apply: NuGet packages, not deployed (`NUGET-PUBLISHING.md`).

## 2. Solution structure

| Project | Kind | Purpose |
|---|---|---|
| `TechieRag` | class library, NuGet package (`net10.0;net8.0`) | The core: ingestion and 13 document processors, 4 chunkers, 8 embedding providers, the SQLite vector store (PostgreSQL and Qdrant in their own packages since 1.3.0), semantic search with optional reranking, 6 LLM providers behind `ILlmProvider`, auto-RAG (`Ask*`, `ChatWithRag*`), structured output, the tool-calling agent loop and flow orchestration, MCP client, data connectors (Confluence, email, repository), web ingestion, conversation and workspace stores, token tracking, resilience, prompt templates, and the MSBuild targets that install the AI skill files into a consumer's repository. 17 packages, no vendor AI SDKs. |
| `TechieRag.Embedded` | class library, NuGet package (`net10.0`) | Offline embeddings and reranking on ONNX Runtime: `UseEmbedded()` (bge-m3, 1024 dimensions, downloaded once), `UseMiniLM` / `UseBgeSmall` (384 dimensions), `UseEmbeddedReranker()` (bge-reranker-v2-m3), `ModelDownloadService`, the macOS native-library resolver. |
| `TechieRag.PgVector` *(BRD-226)* | NuGet package (`net10.0;net8.0`) | The PostgreSQL stores; a module initializer registers them in the core's `StorePackages`, which loads the assembly by name. |
| `TechieRag.Qdrant` *(BRD-226)* | NuGet package (`net10.0;net8.0`) | `QdrantStore`, found likewise. |
| `TechieRag.Telemetry` | class library, NuGet package (`net10.0;net8.0`) | Opt-in OpenTelemetry exporters (OTLP, console) over the core's `ActivitySource` and `Meter`, so the core links no exporter. |
| `TechieRag.Tests` | xUnit test project (`net10.0`) | Unit tests and live-gated tests; references every package. |
| `TechieRag.Agents` *(BRD-84/85, ADR-008/011; built 2026-09-24)* | class library, NuGet package (`net10.0;net8.0`) | Agents on Microsoft Agent Framework 1.22.0 over TechieRag: `TechieRagAgentBuilder` (LM Studio first), `ITechieRagAgent`, `RetrievalContextProvider` over the core `TechieRag.Agentic` contract, and the four public seam adapters in `Interop/`. On Microsoft Agent Framework 1.22.0 and Microsoft.Extensions.AI 10.10.0. |
| `TechieRag.Agents.Tests` | xUnit test project (`net10.0`) | Offline tests of the builder and adapters; live LM Studio tests gated by `LiveLmStudioFactAttribute`. |
| `TechieRag.Local` *(BRD-96…109, ADR-014)* | class library, NuGet package (`net10.0`) | In-process local language model behind `UseLocalLlm()`: one public `LocalLlmProvider` over the internal `ILocalLlmRuntime` seam, on ONNX Runtime GenAI 0.16.0 (DECISIONS.md 2026-09-25); `LocalModel` catalog with pinned, hashed file sets; terms-gated download through `TechieRag.Embedded`; `MemoryGate`; chat templates, stop sequences and the context-length refusal in managed code. |
| `TechieRag.Local.Tests` *(built 2026-09-24)* | xUnit test project (`net10.0`) | The runtime-neutral conformance suite against a scripted runtime, plus provider, download, memory and template tests; live tests gated by `LiveLocalLlmFactAttribute`. |
| `TechieRag.Media` *(BRD-235…240)* | class library (`net10.0`, `osx-arm64` natives), not packed | Pictures and talking video in the app's process (§3.3). |
| `samples/TechieRag.MediaProof` *(BRD-239)* | console app | Proves `TechieRag.Media` through its public calls. |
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

Inside the core, every backend sits behind an interface in `Abstractions/`, and `TechieRagClient` depends only on those interfaces:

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

**How a request travels** (one `AskAsync` call; per-service detail is in the DevGuide):
1. The host calls `AddTechieRag(...)` or builds a `TechieRagBuilder`; `Build()` (`TechieRagBuilder.cs:604`) creates the embedding provider, the vector store (`TechieRagBuilder.cs:854`), the optional LLM provider wrapped in `RetryHandler` and `FallbackLlmHandler`, the token tracker, the prompt engine and the optional reranker, and returns a `TechieRagClient`.
2. `InitializeAsync` calls `IVectorStore.InitializeAsync`, which runs the store's idempotent `CREATE TABLE IF NOT EXISTS` (or creates the Qdrant collections).
3. `AskAsync(question, topK, ...)` embeds the question through `IEmbeddingProvider.EmbedAsync`, then calls `IVectorStore.SearchAsync(vector, topK, documentFilter)`. On SQLite that is a managed cosine scan over every chunk (`SqliteVecStore.cs:340`); on pgvector an `ivfflat` cosine query; on Qdrant a `SearchAsync` against `techierag_chunks`.
4. When a reranker is configured, `IReranker.RerankAsync` reorders the candidate set (`CandidateCount`, default 20) down to `TopN`.
5. `PromptTemplateEngine` builds the system and user messages from the top chunks within `MaxContextTokens`; `ILlmProvider.ChatAsync` (or `ChatStreamAsync`) sends them; `RetryHandler` retries transient failures with backoff and honours `Retry-After`; `FallbackLlmHandler` switches provider when the primary fails.
6. The provider raises `OnCompletionCompleted`; `TokenUsageTracker` records tokens and cost and fires budget alerts; `TechieRagTelemetry.RecordSearch` and `RecordLlmCompletion` update the `Meter` and the `TechieRag.Search` activity.
7. `RagResponse` (answer, sources with scores, usage) returns to the host. Streaming variants yield text pieces, or `RagStreamEvent`s when sources are wanted mid-stream.

### 3.1 Typed streaming and the agent layer (BRD-110, BRD-111, BRD-83…85; 2026-09-24)

**Typed streaming contract (core, `TechieRag.Models` / `TechieRag.Abstractions`).** This is the contract later providers (the local-model and subscription providers) implement:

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
- **Thinking (BRD-195…202, done 2026-10-29):** `Thinking` events, normally first; whole replies carry `LlmResponse.Thinking`. Never in answer text. `Llm/ThinkBlockSplitter` splits a leading `<think>` block. Sources: `reasoning_content`/`reasoning`, Anthropic `thinking` blocks, Gemini `thought` parts, Ollama `message.thinking`, subscription reasoning summary. `ProviderState` carries Anthropic's signed blocks.
- **Built-in providers:** all six override it. `ChatStreamAsync` is now `ChatStreamEventsAsync(...).ToTextStreamAsync()` in each, so the text path cannot drift from the typed path, and `CompleteStreamAsync` still delegates to `ChatStreamAsync` (unchanged behaviour). OpenAI-style services (`OpenAICompatible`, `LmStudio`, `AzureAIFoundry`) share `Llm/OpenAIStreamReader`, which assembles `tool_calls` fragments by `index`; Anthropic assembles `input_json_delta` fragments in `Llm/AnthropicStreamState` and emits the call at `content_block_stop`; Ollama and Gemini send calls whole, emitted after the text. Each still raises `OnCompletionCompleted` once, now with `InvolvedToolCalls` and cache-read tokens.
- **Decorators:** `RetryHandler` (circuit breaker, no mid-stream retry) and `FallbackLlmHandler` (fails over before the first event) forward it.
- **Default for custom providers** (`Llm/LlmStreamEventFallback`): with tools, or when `SupportsStreaming` is false, it calls `ChatAsync` and replays text, tool calls, completed; otherwise it projects `ChatStreamAsync` into text deltas with estimated usage. A custom provider that implements `ChatStreamAsync` over the typed method must override the typed method too, or the two defaults recurse.

**Streaming agent loop (core).** `AgentLoopRunner.RunStreamAsync(List<ChatMessage>, LlmCompletionOptions?, IProgress<AgentStep>?, CancellationToken) → IAsyncEnumerable<AgentStreamEvent>` (`AgentStreamEventKind`: `TextDelta`, `ToolCallRequested`, `ToolExecuted`, `Completed`). Every model call goes through `ChatStreamEventsAsync`; every tool call runs through the constructor's `IToolHandler` (a `ToolRegistry`, composite or guarded handler) exactly as `RunAsync` does, appending the same assistant and tool messages and reporting the same `AgentStep` trace. `Completed.Response.Usage` is summed over the run; `MaxIterationsReached` flags a forced final answer.

**Agentic retrieval contract (core, `TechieRag.Agentic`, zero packages; ADR-009).** `IRetrievalSource` (`TechieRagRetrievalSource` over `ITechieRag` with an explicit rerank switch, `DelegateRetrievalSource` over delegates), `RetrievalToolOptions` (TopK 5, MaxTopK 20, MaxSearchesPerTurn 4, WeakScoreThreshold 0.55, NoneScoreThreshold 0.35, MaxChunkChars 1500), `RetrievalTurnState` (budget, refs S1… stable per chunk across turns, typed `Collected` results, `Searches` traces; `BeginTurn()` per user turn), `RetrievalTrace`, `KnowledgeBaseTools` (descriptions, schemas, `ExecuteSearchAsync` → JSON with `status` strong / weak / none / limit_reached, `best_score`, `searches_used`, `searches_remaining`, `results[]` with `ref`, `document`, `document_id`, `page`, `chunk_index`, `score`, `text`, and `hint`), `AgenticInstructions.Default` / `WithDomainGuidance`, and `ToolRegistry.RegisterKnowledgeBase(source, options, state)`. Model-facing strings are invariant English.

**`TechieRag.Agents` (ADR-008/011).** `TechieRagAgentBuilder(ITechieRag)` → `ITechieRagAgent` (`Agent : AIAgent`, `Rag`, `CreateSessionAsync`, `AskAsync(string | IEnumerable<ChatMessage>, AgentSession?)` → `AgentRagResponse { Answer, Sources, Searches, PendingApprovals, Raw }`, `AskStreamAsync` → `RagStreamEvent`s). `Build()` wraps the chosen `IChatClient` in `FunctionInvokingChatClient` (cap `WithMaxToolIterations`, default 8), creates a `ChatClientAgent` whose `AIContextProviders` include `RetrievalContextProvider` (one `RetrievalTurnState` per `AgentSession`, tools served through adapter 2a over a `ToolRegistry`), and applies `AgentStepReporter` when `WithTrace` is set. Adapters in `Interop/`: `LlmProviderChatClient` (`ILlmProvider` → `IChatClient`, streaming over `ChatStreamEventsAsync`), `ToolHandlerFunctions` / `ToolHandlerAIFunction` (`IToolHandler` → `AITool`; confirmation → `ApprovalRequiredAIFunction`), `AIToolHandler` (`AITool` / `AIAgent` → `IToolHandler`), `AgentStepReporter.WithAgentSteps` (middleware → `IProgress<AgentStep>`), `ConversationMemoryChatHistoryProvider`. DI: `AddTechieRagAgent(Action<TechieRagAgentBuilder>)` registers `ITechieRagAgent` and a keyed `AIAgent` (`"techierag"`). Not used: `HarnessAgent`, hosted tools, MAF exporters.

### 3.2 `TechieRag.Local` (BRD-96…109, ADR-014; 2026-09-24)

**One provider, a runtime per platform underneath.** `LocalLlmProvider : ILlmProvider` is the only thing an app sees. Everything observable happens above the internal seam, so every runtime behaves alike: chat template (`ChatTemplateFormatter`: ChatML, Phi-3, Llama 3, Gemma), stop sequences (`StopSequenceFilter`, never partly streamed), `LocalPromptTooLongException` before inference, `MaxTokens` clamped, usage from the tokenizer, stream order, `OnCompletionCompleted` once. `ChatStreamAsync` is `ChatStreamEventsAsync(...).ToTextStreamAsync()`; `ChatStreamEventsAsync` is overridden. `CompleteAsync<T>` sends `T`'s JSON schema (`JsonSchemaExporter`) with JSON mode so a runtime can constrain to it, then parses strictly. `SupportsToolCalling` is true for the shipped catalogue models (`Qwen25Instruct05B`, `Phi3Mini4kInstruct`); the provider prompts and parses tool calls in managed code, so `AgentLoopRunner` runs tools on the in-process model.

```csharp
internal interface ILocalLlmRuntime   // OnnxGenAiRuntime on every platform (DECISIONS.md 2026-09-25)
{
    string Name { get; }                       // logs only
    LocalModelFormat Format { get; }           // OnnxGenAi (Test for the scripted stand-in)
    ILocalTokenizer LoadTokenizer(string modelDirectory);
    ILocalLlmModel Load(string modelDirectory, int contextSize, int? threads);
}
internal interface ILocalLlmModel : ILocalTokenizer   // CountTokens(text): special tokens parsed, no BOS
{
    IAsyncEnumerable<string> GenerateAsync(string templatedPrompt, LocalGenerationSettings settings, CancellationToken ct);
}
```

**Load path (lazy; `LoadAsync` pre-loads).** Pick the runtime (`LocalRuntimeSelector.ForCurrentPlatform()`: `OnnxGenAiRuntime` on Windows and Linux x64/Arm64, Apple-silicon macOS, Android, iOS and Mac Catalyst; null on an Intel Mac (no native library), so a load throws `PlatformNotSupportedException`) → pick the model's file set for that format (one per model; without a default address, missing files need `TECHIERAG_MODEL_BASE_URL`) → if files are missing, `MemoryGate` first (BRD-185) → `LocalModelStore.EnsureAsync`: terms (`LocalLlmOptions.TermsAccepted` or `ConfirmTermsAsync`; otherwise `LocalModelTermsNotAcceptedException` carrying the terms URL, no request sent) → `ModelDownloadService.DownloadAsync` (size first, `.part` resume, progress; mirror `TECHIERAG_MODEL_BASE_URL`) → SHA-256 against the catalog (mismatch deletes; `.techierag-verified` avoids re-hashing) → `MemoryGate` (weights + cache × context + 256 MB against free memory; `LocalModelMemoryException`) → `runtime.Load`. Pre-download reads (BRD-185): `IsRuntimeAvailable`, `EstimateRequiredMemoryBytes`, `AvailableMemory.Read()`.

**Pictures (BRD-203…209).** `LocalLlmProvider` implements the core's `IMultimodalLlmProvider`. `LocalModel.ReadsImages` comes from `genai_config.json` (`vision`); `OnnxGenAiModel` runs image turns through `MultiModalProcessor`, and a text-only model throws.

**Core side (additive).** `LlmSource.Local`; `LlmConnectorCatalog` row `local` (no endpoint, no key, no prefixes, so only `local/<model>` routes there); `LlmProviderFactory` and `TechieRagBuilder.CreateLlmProviderFromConfig` arms call `LocalLlmProviderRegistry.Create`, which `LocalLlm.Register()` fills (every `UseLocalLlm()` overload calls it).

### 3.3 `TechieRag.Media` (BRD-235…241; 2026-12-24)

`MediaGenerator`: `GeneratePictureAsync` writes a PNG, `GenerateVideoAsync` an MP4 with sound, `EnsureModelAsync` only downloads; progress through `IProgress<MediaProgress>`. All in the app's process; H3 starts only FFmpeg.

**Carried engines.** TechieRag carries no llama.cpp (`TechieRag.Local` uses ONNX Runtime GenAI), so "carried like llama.cpp" means: sources in the repository, a thin C entry point, one native library each, called by `DllImport`, built by the target `BuildTechieRagMediaNative`.

| Engine | Source | Where it came from | Licence | Built by |
|---|---|---|---|---|
| MiniMax H3 video | `native/h3/` (h3.c's library files; its CLI, `linenoise` and tests left out) | `https://github.com/antirez/h3.c` `main`, fetched 2026-12-24 (files of 2026-08-11, `0.1.0-dev`), by Salvatore Sanfilippo; the 5 December "h3.c" was this or one of its forks | MIT; ccv kernels BSD-3-Clause | `make` + `clang` → `libtechierag_h3.dylib` + `h3_shaders.metal` |
| stable-diffusion.cpp pictures | `native/stable-diffusion.cpp/` with `ggml/` | `https://github.com/leejet/stable-diffusion.cpp` tag `master-1292-3375dd8`; ggml `leejet/ggml` `a40bdf15`, the pinned submodule | MIT | `cmake` (`PATH` or `TECHIERAG_CMAKE`) → `libtechierag_sd.dylib` |

**How h3 runs.** `h3_load_dir` reads only safetensors headers; `h3_generate` loads and frees each phase in turn (encoders, Qwen3-VL text encoder, DiT denoising, decoders, FFmpeg). Reference pictures and voices select Ref2VA. Patches (`TechieRag patch`): shader path from `H3_SHADER_PATH`; FL2VA transformer optional.

**Models.** `HuggingFaceDownloader` fills `<ModelRoot>/media/<model>/`: resumable, SHA-256 checked, token only to huggingface.co, identical files hard-linked. Talking model: Ref2VA plus shared encoders, 144 GB (h3 reads only BF16). Pictures: SD-Turbo, 5.2 GB.

**Memory.** `VideoRequest.LowMemory` (default) streams the transformer from disk; one generation at a time.

**Package (BRD-241).** `TechieRag.Media` is a NuGet package at the tag's version, like the others. Ubuntu cannot build the Mac libraries, so each publishing workflow has a macOS (Apple Silicon) job that builds, tests and packs this one package and hands it to the same push as the Ubuntu-built ones. The native files sit in the package under `runtimes/osx-arm64/native/`; `buildTransitive/TechieRag.Media.targets` copies them beside the referencing program, because H3 finds `h3_shaders.metal` in `AppContext.BaseDirectory` (skipped for an `osx-*` runtime identifier, where NuGet already puts them there). `check-package-assembly-versions.cs` refuses a media package without its three native files.

**Not built yet.** Other platforms (the package holds osx-arm64 only); other picture models; first-frame video; cancelling a picture.

## 4. Data model

The library owns no schema of its own beyond the tables its stores create on first use. Every store uses `IF NOT EXISTS` DDL; none records a schema version (Open question 6).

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
| Vector dimension | the embedder's `Dimensions`, passed into every store at `Build()` | Since 2026-09-25 (BRD-158, REQ-RAG-106): pgvector and Qdrant are created with the embedder's size (1024 for bge-m3, 384 for all-MiniLM-L6-v2, 1536 for Cohere and OpenAI, 3072 for Gemini); 1024 remains only the fallback when a provider reports none. |
| Model caches (files) | `<LocalApplicationData>/TechieRag/models/<model>/` (`ModelRoot`, core `Models/ModelRoot.cs`): `bge-m3` (2.3 GB, desktop default), `all-minilm-l6-v2` (91 MB, Android and iOS default), `bge-reranker-v2-m3` | Since 2026-09-24 (BRD-89, REQ-RAG-053); host override `UseModelRoot` / `ModelRoot.Set` / `TECHIERAG_MODEL_ROOT`; a complete copy under the old `<TechieRag.Embedded.dll folder>/models/` is still read. The live tests expect `~/.cache/techierag-models/` instead (Open question 7). |
| Consumer repository files | `.techierag/TechieRag-AI-Reference.md`, `.claude/commands/techierag.md`, `.opencode/command/techierag.md` | Written into the consumer's repository by `build/TechieRag.targets` after every build (ADR-006). |

## 5. Cross-cutting

- **Identity:** none in the library (Q4). The consuming app owns users and roles. Subscription sign-in (planned, BRD-112) returns a vendor session to the host through `ISubscriptionSessionStore`; the library never stores a secret.
- **Configuration:** three equivalent entry points, fluent builder, `IConfiguration` section, config object (`ServiceCollectionExtensions.cs:57/133/272`). The `IConfiguration` path today drops `VectorStore.ApiKey`, the embedding `Dimensions`, `ApiFormat`, `ApiPath`, `RequestDelayMs` and the `Prompt` section (Open question 5). Two environment variables redirect model downloads. `EmbeddingSource.Embedded` through `UseEmbedding` throws by design (`TechieRagBuilder.cs:877`); callers use `UseEmbedded()` from the Embedded package.
- **Logging:** `ILogger<T>` from `Microsoft.Extensions.Logging.Abstractions`, `NullLogger` fallback, `WithLogging(ILoggerFactory)` or DI. No sink is referenced.
- **Telemetry:** `Diagnostics/TechieRagTelemetry` holds one `ActivitySource` and one `Meter`, both named `TechieRag`, gated by `TechieRagTelemetry.Enabled`; instruments `techierag.llm.*`, `techierag.ingestion.*`, `techierag.search.*`; the only activity is `TechieRag.Search`. `TechieRag.Telemetry` turns exporters on. Events: `OnCompletionCompleted`, `OnEmbeddingCompleted`, `OnBudgetAlert`, `OnUsageRecorded`, `ContextTruncated`, `ModelDownloadService.ProgressChanged`.
- **Errors:** providers throw; `RetryHandler` absorbs transient failures (exponential backoff, HTTP 429 with `Retry-After`, circuit breaker after 5 failures, 120 s timeout) and `FallbackLlmHandler` fails over. A vector store read against an unreachable server throws rather than returning an empty list (REQ-RAG-044). Flow orchestration reports user-visible refusals as `FlowMessage` codes with arguments, never as English sentences, so the host can localise (REQ-RAG-050).
- **Resilience and budgets:** `ResilienceConfig` defaults (3 retries, 1 s initial, 30 s cap, ×2), `UsageTrackingConfig` budgets from 0 to `long.MaxValue` with an alert threshold and optional blocking.
- **Concurrency:** SQLite is single-process by design (documented limitation). Every SQLite operation opens its own connection and re-applies `PRAGMA foreign_keys`.
- **Naming and style:** 256 of 256 private instance fields are bare camelCase (no prefix, no underscore); file-scoped namespaces in 208 of 208 files; nullable and implicit usings on; `var` in about 88 percent of locals; `ConfigureAwait(false)` in about 55 percent of awaits (Open question 9). Recorded in `docs/TechieRag-Coding-Standards.md`.
- **Packaging:** SourceLink, `snupkg` symbols and the MIT licence on `TechieRag` and `TechieRag.Embedded`; `TechieRag.Telemetry` lacks those switches (Open question 4). Versions are stamped from the release tag at pack time; `1.0.0` in the csproj is a standing dev number.

## 6. Decisions log

One row per decision. Every package added to the project has a row saying why.

| Date | Decision | Why | Status |
|---|---|---|---|
| 2026-06-25 | ADR-001: document the shipped stack as-is; `net10.0` class libraries | Brownfield baseline | done |
| 2026-06-25 | ADR-002: every backend (embedding, vector store, processor, LLM, memory, tool handler, prompt template, token tracker) behind an interface in `Abstractions/` | Swap by configuration, not code; the library's core value | done |
| 2026-06-25 | ADR-003: LLM and embedding providers use raw `HttpClient` + `System.Text.Json`, no vendor SDKs | Keep the core package light and uniform across vendors | done |
| 2026-06-25 | ADR-004: the embedded model is downloaded on first use, never packed | 2.3 GB does not belong in a NuGet package; offline after the first run | done |
| 2026-06-25 | ADR-005: v2 (LLM, RAG, agents) is additive; `LlmSource.None` keeps v1 behaviour | Backward compatibility for every v1 consumer | done |
| 2026-06-25 | ADR-006: `buildTransitive` MSBuild targets install the AI skill files into the consumer's repository | A consumer gets `/techierag` guidance with no manual step | done |
| 2026-06-25 | Packages `Dapper`, `Npgsql` + `Pgvector`, `Qdrant.Client`, `Microsoft.Data.Sqlite` + `SQLitePCLRaw.lib.e_sqlite3` | One data-access helper and one client per supported store; the SQLite raw pin closes GHSA-2m69-gcr7-jv3q | done |
| 2026-06-25 | Packages `PdfPig`, `DocumentFormat.OpenXml`, `HtmlAgilityPack`, `Markdig`, `Tomlyn` | One parser per document format processor | done |
| 2026-06-25 | Packages `Microsoft.Extensions.{Configuration,DependencyInjection,Logging}.Abstractions`, `Options`, `Configuration.Binder` | Abstractions only, no framework lock-in for the host | done |
| 2026-06-25 | Package `Azure.AI.OpenAI` 2.1.0 | The Azure OpenAI embedding provider (the LLM providers stay raw HTTP) | done |
| 2026-06-25 | Packages `Microsoft.ML.OnnxRuntime` (+ `.Managed`), `Microsoft.ML.Tokenizers` in `TechieRag.Embedded` only | Offline inference belongs in the sibling package, not core | done |
| 2026-07-17 | ADR-007: the sample app becomes TechieDesk, a product in the monorepo; repo split deferred | Owner repositioning; superseded by ADR-010 | superseded |
| 2026-07-29 | Add `net8.0` to `TechieRag` and `TechieRag.Telemetry` (GAP-LIB-21) | Wider consumer reach; `TechieRag.Embedded` stays `net10.0` for ONNX Runtime | done |
| 2026-07-31 | `IVectorStore` set fixed at SQLite, pgvector, Qdrant (BRD-125 re-scope, `REQ-RAG-044`) | Three stores cover local, server and managed; more stores wait for demand | done |
| 2026-08-01 | Flow orchestration built in core with zero new packages: conditions are data, not delegates; termination triple-bounded (`AllowCycles`, `MaxSteps`, validation) | A flow is persisted user data; a delegate cannot be stored, shown or validated (`REQ-RAG-042`) | done |
| 2026-08-02 | User-visible flow refusals carry `FlowMessage` codes with arguments (`REQ-RAG-050`) | The library has no localisation; the host renders the sentence in the user's language | done |
| 2026-08-09 / 2026-09-03 | Packages `OpenTelemetry`, `.Exporter.Console`, `.Exporter.OpenTelemetryProtocol` in `TechieRag.Telemetry` only (`REQ-RAG-036`, BRD-117) | The core links no exporter (REQ-NFR-008) | done |
| 2026-08-09 / 2026-09-03 | Dual-feed publishing: GitHub Packages on push and tag; nuget.org by manual dispatch against the release tag through Trusted Publishing; the tag is the version | Owner's standard ceremony across libraries (`DECISIONS.md`) | done |
| 2026-09-03 | ADR-008: `TechieRag.Agents` on Microsoft Agent Framework as a sibling package; nothing MAF-shaped enters core | MAF's ecosystem is worth adopting, its monthly cadence is not worth importing into every consumer (BRD-84) | done 2026-09-24 (`src/TechieRag.Agents`) |
| 2026-09-03 | ADR-009: the agentic retrieval contract lives in core (`TechieRag.Agentic`) and both loops bind it (BRD-83) | One tested contract instead of two prompts drifting apart | done 2026-09-24 (`src/TechieRag/Agentic`) |
| 2026-09-03 | ADR-010: TechieDesk moves to its own repository and consumes the packages (BRD-87) | It should consume the library exactly as a customer does | done 2026-09-24 |
| 2026-09-03 | ADR-011: seam adapters are public API of `TechieRag.Agents` (BRD-85) | A consumer keeps one provider configuration and one tool catalogue | done 2026-09-24 (`src/TechieRag.Agents/Interop`) |
| 2026-09-24 | ADR-012: the application is renamed Sevak at the split; one product, one name; freemium, limited not gated; repository private until v0.1 | Owner decisions 1 to 6 (`docs/TechieRag-Update-Brief.md`); the rename is free only at creation | done (rename, split); the deletion here completed 2026-09-24 |
| 2026-09-24 | ADR-013: typed streaming events on `ILlmProvider`, additive, before `TechieRag.Local` exists (BRD-110, BRD-111) | Chatur TR-RAG-002; six providers once instead of seven twice; keeps the 1.0.x line | done 2026-09-24 (`ChatStreamEventsAsync`, `AgentLoopRunner.RunStreamAsync`; §3.1) |
| 2026-09-24 | Packages `Microsoft.Agents.AI` 1.22.0, `Microsoft.Extensions.AI` 10.10.0, `Microsoft.Extensions.AI.OpenAI` 10.10.0 in `TechieRag.Agents` only (confirmed on nuget.org 2026-09-24; 1.22.0 supersedes the proposal's 1.20.0 and needs MEAI 10.10.0) | MAF agent, sessions, middleware, approval; MEAI function invocation; OpenAI SDK route. Brings `OpenAI` 2.13.0, unified with core's `Azure.AI.OpenAI` 2.1.0 | done |
| 2026-09-24 | ADR-014: `TechieRag.Local` as a sibling package; one public provider over an internal per-platform runtime; weights downloaded, never packed (BRD-96…109) | MyDiary TR-RAG-001; neither LLamaSharp nor ONNX Runtime GenAI is proven on all four platforms, so the design must not bet on one | built 2026-09-25: ONNX Runtime GenAI on all four platforms (DECISIONS.md 2026-09-25) |
| 2026-09-24 | `TechieRag.Local` references `TechieRag.Embedded` and no inference package yet | Reuses `ModelDownloadService` and the mirror convention (BRD-100); the runtime package followed the owner's decision | done 2026-09-25: GenAI 0.16.0 referenced, `TechieRag.Embedded` on ONNX Runtime 1.30.0 |
| 2026-09-24 | ADR-015: subscription sign-in is in scope; the host drives the browser; vendor terms are dated facts in the catalog, never rules in code (BRD-112…114) | Chatur TR-RAG-001; owner decision that who signs in decides personal or team use | done 2026-09-25 (REQ-RAG-069, REQ-RAG-070, REQ-FN-062) |
| 2026-09-24 | ADR-016: platform groundwork lives in the packages: per-user app-data model root, `buildTransitive` native wiring in `TechieRag.Embedded` and `TechieRag.Local`, small default model on phones, the probe app (BRD-88…95) | Otherwise every MAUI app solves these by hand | done 2026-09-25 (REQ-RAG-053 to REQ-RAG-056, REQ-FN-054 to REQ-FN-057; probe run on Windows, Mac Catalyst, Android and the iOS simulator) |
| 2026-09-24 | Pass the embedder's `Dimensions` into every vector store at `Build()` | Every store is fixed at 1024 today; Cohere, OpenAI and Gemini embedders produce other sizes (Open question 2) | done 2026-09-25 (REQ-RAG-106) |
| 2026-09-24 | Pack and publish `TechieRag.Telemetry` in both workflows with the same SourceLink and symbol settings as the other packages | The package exists, is tested and referenced by the Architecture, and is never published (Open question 4) | done 2026-09-25 (REQ-FN-065) |
| 2026-09-24 | Remove the automatic nuget.org job from `publish-github-packages.yml` | It contradicts the 2026-09-03 decision that the public feed publishes only by manual dispatch (Open question 3) | done 2026-09-25 (REQ-FN-067) |
| 2026-09-25 | ONNX Runtime GenAI is the local engine on Windows, Android, iOS and Mac Catalyst; LLamaSharp and GGUF leave the catalogue; `TechieRag.Embedded` moves to ONNX Runtime 1.30.0 | Measured on Windows and an M4 Max; the only one of the two on iOS (`DECISIONS.md` 2026-09-25) | done (REQ-RAG-057/058, REQ-FN-058) |
| 2026-09-25 | `LocalModel.FromHuggingFace(repository, folder, version)`: any ONNX Runtime GenAI model by name; files and licence from Hugging Face's API, each file fingerprint-checked, version pinned | Any model, as LM Studio allows, without losing the tamper check (owner decision 1, 2026-09-25) | done 2026-09-25 (BRD-166, REQ-RAG-108) |
| 2026-09-25 | The built-in phone default is the library's own Qwen2.5 0.5B conversion, published on the owner's Hugging Face account and pinned by version | 317 MB, 0.5 GB memory, twice as fast as Gemma 3 1B, Apache-2.0 (owner decision 2, 2026-09-25) | done 2026-09-25 (`techierathore/Qwen2.5-0.5B-Instruct-onnx-genai`, pinned to one commit; downloaded on Android, Windows and the iOS simulator) |
| 2026-09-25 | The AI reference and the two persona command files the package installs (ADR-006) are refreshed in the same phase as the features they describe, and a structural test in `tests/TechieRag.Tests/Documentation` fails the build when a shipped builder method is missing from them | The installed agent still described v2 after phase 2 (BRD-167) | done 2026-09-25 (REQ-FN-070) |
| 2026-10-01 | Keys and dependencies are injected only through code: `AddTechieRag(IConfiguration)` binds every non-key field and refuses any `ApiKey` or `Llm.Headers` value in the section; keys come from the builder, a `TechieRagConfig` built in code, or the new `AddTechieRag(IConfiguration, Action<TechieRagBuilder>)` overload. Connection strings stay bindable | Owner decision 2026-10-01; a key in an appsettings file is easy to commit, and a silently ignored key is hard to debug, so it is refused with a message naming the code method (BRD-20, BRD-159) | done 2026-10-01 (REQ-FN-066, REQ-FN-001; `ConfigurationKeyGuard`, `WithApiKeys`, `WithLlmHeaders`) |
| 2026-10-03 | Mail actions (move, Gmail label, Trash, dry run) are a separate type in `Connectors/Email/` (working name `ImapMailActions`) that shares the connection and login code; `ImapMailTransport` stays read-only by construction | Sevak TR-RAG-046; ingesting a mailbox can never change it (BRD-169, BRD-170) | done 2026-10-03 (REQ-RAG-110/111, `ImapMailActions`, `ImapSession`) |
| 2026-10-03 | Trash = move to the server's Trash folder (`\Trash` special-use, or `[Gmail]/Trash`); the library never deletes a message permanently | A mistaken action must be recoverable from the user's own mail client | done 2026-10-03 (REQ-RAG-110/111, `ImapMailActions`, `ImapSession`) |
| 2026-10-03 | Move uses `MOVE` (RFC 6851) when advertised; otherwise `UID COPY` + `\Deleted` + `UID EXPUNGE` (UIDPLUS) of that message only; a server with neither is refused with a coded result | A plain `EXPUNGE` would also purge every other message the user had flagged deleted | done 2026-10-03 (REQ-RAG-110/111, `ImapMailActions`, `ImapSession`) |
| 2026-10-03 | Labels use Gmail's `X-GM-LABELS` extension; on any other server a label request returns a coded "labels not supported" result, never an IMAP keyword | Outlook categories are not on IMAP; an unseen keyword would look like success | done 2026-10-03 (REQ-RAG-110/111, `ImapMailActions`, `ImapSession`) |
| 2026-10-06 | A pack-time check: packed assemblies carry the package version; tests never rebuild | 1.0.9 to 1.1.1 shipped net10.0 at 1.0.0.0 | done (BRD-173) |
| 2026-10-06 | Sevak's unfixed feedback is phase 3 | Phase 2 awaits UAT and would pass 100 items | done (`TechieRag-P3-BRD.md`) |
| 2026-10-06 | A database with no folder given goes to `<TechieRag data root>/data/<app name>/`, moved with the models' override; an existing `techierag.db` in the running folder is kept, with a warning | Moving files would make an upgraded app look empty; apps never share a database | planned (BRD-182) |
| 2026-10-06 | Add `IWorkspaceManager`; `GetWorkspaceManager()` keeps its return type | Testable, no caller breaks | planned (BRD-176) |
| 2026-10-06 | Text ingestion takes an optional key that replaces the earlier document | Re-syncs stored copies | planned (BRD-179) |
| 2026-10-06 | Parsed mail gains an optional notes list | Skipped content vanished; an addition breaks no caller | planned (BRD-180) |
| 2026-10-29 | Thinking is its own event (`Thinking`, last enum member) and field (`LlmResponse.Thinking`) | Keeps answers clean and old enum values | done (BRD-195/196) |
| 2026-10-29 | Thinking is asked for only through `MaxReasoningTokens` / `ReasoningEffort`, and turned off by `DisableReasoning`; no new option | It costs tokens; the switches exist | done 2026-10-29 (BRD-197…199) |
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
| 2026-12-24 | New package `TechieRag.Media`: pictures and talking video in the app's process; no ComfyUI, no model program | Owner through Jarvis, 2026-12-24 | planned (BRD-235…240) |
| 2026-12-24 | Carry antirez/h3.c and stable-diffusion.cpp (with ggml) as source, built by the package; two h3 patches | No separate model program allowed (§3.3) | planned (BRD-238) |
| 2026-12-24 | H3 Ref2VA + shared encoders (144 GB); SD-Turbo for pictures | h3 reads only BF16; references select Ref2VA; SD-Turbo is small and open | planned (BRD-235, BRD-237) |
| 2026-12-24 | Own `HuggingFaceDownloader`, not `ModelDownloadService` | Needs a token and shared-file links | planned (BRD-237) |
| 2026-12-24 | Publish `TechieRag.Media` from a macOS job in both workflows; natives under `runtimes/osx-arm64/native`, copied beside the program by a `buildTransitive` targets file | TrStudio takes it by package reference; Ubuntu cannot build Mac libraries; H3 reads its shader from the program folder | planned (BRD-241) |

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
| `TechieRag.Media` | `MediaGenerator`, requests, `MediaModel`, `HuggingFaceDownloader`, `Interop/`; `native/` sources | core, two native libraries, FFmpeg |

## 8. Open questions

1. **sqlite-vec never loaded** (BRD-93), 2. **stores fixed at 1024 dimensions** (BRD-158), 3. **two nuget.org paths** (BRD-160), 4. **Telemetry unpublished** (BRD-156): resolved 2026-09-24/25.
5. **The `IConfiguration` registration path is lossy.** It drops `VectorStore.ApiKey`, the embedding `Dimensions`, `ApiFormat`, `ApiPath`, `RequestDelayMs` and the `Prompt` section; `AddTechieRag(TechieRagConfig)` maps less. No `IOptions<T>` pattern exists.
6. **No store records a schema version.** The only migration is a swallowed `ALTER TABLE TrMessage ADD COLUMN ContentJson`.
7. **Model cache location.** The library writes beside `TechieRag.Embedded.dll` (read-only on phones); BRD-89 moves it to the per-user data root, and the live tests under `~/.cache/techierag-models/` should follow.
8. **`net8.0` is built but never tested**: `TechieRag.Tests` targets `net10.0` only.
9. **`ConfigureAwait(false)` is inconsistent**: about 374 uses against 305 awaits without it, mostly in older code; the Coding Standards require it.
10. **Download progress via `Console.WriteLine`.** Resolved 2026-09-24 (BRD-92): `ModelDownloadService.DownloadAsync`.
11. **Local runtime.** Answered 2026-09-25: ONNX Runtime GenAI everywhere (`DECISIONS.md`; comparison in `docs/OldDocs/TechieRag-Decision-Request-2026-09-25.md`).
12. **Vendor subscription policy**: OpenAI permits personal external-tool use, Anthropic prohibits it since April 2026, others unknown (BRD-114 before BRD-112).
13. **Mobile memory limits**: phones kill an over-budget app silently; covered by `MemoryGate` (BRD-99), small defaults (BRD-91, BRD-96), the device matrix (BRD-108).
14. **Owner-run git after the split**: `tests/TechieDesk.Tests/TestResults/res.trx` is still tracked; the owner removes it with `git rm --cached`.
15. **GPU runtime for local pictures (BRD-204):** owner chose DirectML. Its GenAI package ends at 0.14.1 (ONNX Runtime 1.23); this library is on 0.16.0 and 1.30.0.
