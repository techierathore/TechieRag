# TechieRag v3 - AI Agent Reference Guide

Updated 2026-09-25 for the phase-2 packages (`TechieRag.Telemetry`, `TechieRag.Local`, `TechieRag.Agents`) and the phase-2 features of the core; 2026-10-01 for OpenAI-compatible request headers and the OpenCode Go connector, the `CodeSignInRequired` sign-in code, and keys only through code (an appsettings section holding a key is refused). Every signature below is copied from the source; the section "Phase-2 Features (v3)" gives one call example per feature.

## Overview

TechieRag is a complete RAG (Retrieval-Augmented Generation) + LLM management platform for .NET. It provides:
- **Embeddings** - Generate vector embeddings from text (8 API providers, plus the embedded ONNX models)
- **Vector Storage** - Store and search vectors (3 backends)
- **Document Processing** - Ingest PDFs, Office files, Markdown, text, HTML, code, etc. (13 processors)
- **LLM Completions** - Chat, streaming, structured output (6 API providers, a local in-process model, a ChatGPT subscription)
- **Typed Streaming** - `LlmStreamEvent` (text delta, thinking, tool call, completed) from every provider, and the streaming agent loop
- **Tool/Function Calling** - Full agent loop with tool execution, MCP tool servers, flows
- **Agents** - Microsoft Agent Framework over TechieRag (`TechieRag.Agents`), and agentic retrieval on the classic loop
- **Local Model** - Qwen2.5 0.5B on phones, Phi-3 mini on desktops, any ONNX Runtime GenAI model by name (`TechieRag.Local`)
- **Provider Routing** - `UseLlmForModel("claude-sonnet-4-5")` picks the service from the model name
- **Connectors and Web** - GitHub/GitLab repositories, IMAP/mbox mail (plus mail actions: move, Gmail label, Trash, dry run), Confluence; URL and site ingestion behind an SSRF guard
- **Reranking** - Cohere, Jina, or the embedded ONNX cross-encoder
- **Workspaces and Persistence** - SQLite/PostgreSQL conversation and workspace stores
- **Token Management** - Usage tracking, cost estimation, budgets
- **Conversation Memory** - Multi-turn conversation history management
- **Resilience** - Retry, fallback, circuit breaker
- **Telemetry** - Opt-in OpenTelemetry exporters (`TechieRag.Telemetry`)

## Package Information

### NuGet Source

Packages are published on **nuget.org** — the default feed every .NET SDK already has. No account, no token, no `nuget.config` edit is needed to install them.

### Available Packages

| Package | Purpose |
|---------|---------|
| `TechieRag` | Core library - embeddings, the SQLite vector store, document processing, LLM providers, tools and agent loop, MCP, flows, connectors, web ingestion, persistence, all services (`net10.0`, `net8.0`) |
| `TechieRag.Embedded` | ONNX-based embedded embedding provider and reranker (no external API; the models download once, then work offline). Carries the native ONNX Runtime wiring for MAUI heads (`net10.0`) |
| `TechieRag.Telemetry` | Opt-in OpenTelemetry exporters (OTLP, console) for the core's traces and metrics; the core links no exporter (`net10.0`, `net8.0`) |
| `TechieRag.Local` | In-process local language model behind `UseLocalLlm()` on ONNX Runtime GenAI: Windows, Apple-silicon macOS, Linux, Android, iOS, Mac Catalyst. Depends on `TechieRag.Embedded` for downloads and native wiring (`net10.0`) |
| `TechieRag.Agents` | Agents on Microsoft Agent Framework over TechieRag: `TechieRagAgentBuilder`, `ITechieRagAgent`, the seam adapters, `AddTechieRagAgent` (`net10.0`, `net8.0`) |
| `TechieRag.PgVector` | PostgreSQL since 1.3.0: `PgVectorStore` (`UsePgVector`) and the PostgreSQL conversation, workspace and token-usage stores (`UsePostgres`, `WithPersistence(StoreProvider.Postgres)`); brings Npgsql and Pgvector (`net10.0`, `net8.0`) |
| `TechieRag.Qdrant` | Qdrant since 1.3.0: `QdrantStore` (`UseQdrant`); brings Qdrant.Client and gRPC (`net10.0`, `net8.0`) |

### Install Commands

```bash
dotnet add package TechieRag
# Optional: embedded embeddings and reranker (no Ollama/API needed; the model downloads once, then works offline)
dotnet add package TechieRag.Embedded
# Optional: OpenTelemetry exporters (opt-in; nothing is exported until tracing or metrics is enabled)
dotnet add package TechieRag.Telemetry
# Optional: in-process local language model (the model downloads once after the user accepts its terms)
dotnet add package TechieRag.Local
# Optional: agents on Microsoft Agent Framework over TechieRag
dotnet add package TechieRag.Agents
# Needed for PostgreSQL / pgvector (UsePgVector, UsePostgres) since 1.3.0
dotnet add package TechieRag.PgVector
# Needed for Qdrant (UseQdrant) since 1.3.0
dotnet add package TechieRag.Qdrant
```

### NuGet Configuration

No `nuget.config` change is required. If the project already has a `nuget.config` with `<clear />`, make sure nuget.org is listed — that is the only source TechieRag needs:

```xml
<?xml version="1.0" encoding="utf-8"?>
<configuration>
  <packageSources>
    <clear />
    <add key="nuget.org" value="https://api.nuget.org/v3/index.json" />
    <!-- Optional, maintainers only: internal pre-release feed (see below). Public consumers do not add this. -->
    <!-- <add key="github-techierathore" value="https://nuget.pkg.github.com/techierathore/index.json" /> -->
  </packageSources>
</configuration>
```

### GitHub Packages (optional, internal pre-release feed)

Public consumers never need this. It is an internal development feed for maintainers working on TechieRag itself who want pre-release builds. Only configure it when the human explicitly asks for internal pre-release builds:
- Source URL: `https://nuget.pkg.github.com/techierathore/index.json`
- Authentication: GitHub PAT with `read:packages` scope (username = GitHub username)
- Install: `dotnet add package TechieRag --source github-techierathore --prerelease`

---

## Architecture

```
YOUR APPLICATION
    |
    v
ITechieRag (Public API - all RAG + LLM methods)        TechieRag.Agents: ITechieRagAgent (Microsoft Agent Framework over ITechieRag)
    |
    +-- IEmbeddingProvider (embeddings)               <-- TechieRag.Embedded: UseEmbedded() (bge-m3 desktops, all-MiniLM-L6-v2 phones)
    +-- IVectorStore (vector storage)
    +-- IDocumentProcessor[] (document ingestion)     <-- Connectors (repository, email, Confluence), Web (URL, site crawl, SSRF guard)
    +-- IReranker (optional rerank stage)             <-- Cohere, Jina, or TechieRag.Embedded's ONNX cross-encoder
    +-- ILlmProvider (completions, chat, typed streaming, tools)
    |       6 API providers | TechieRag.Local: LocalLlmProvider | ChatGptSubscriptionLlmProvider | ModelRouter (UseLlmForModel)
    +-- IToolHandler (ToolRegistry, McpToolHandler, RegisterKnowledgeBase) --> AgentLoopRunner (RunAsync / RunStreamAsync), FlowRunner
    +-- ITokenTracker (usage tracking)
    +-- IConversationMemory / IConversationStore / IWorkspaceStore (memory, persistence, workspaces)
    +-- IPromptTemplate (RAG prompt construction)
    +-- TechieRagTelemetry (ActivitySource + Meter)   <-- TechieRag.Telemetry: AddTechieRagTelemetry() exports them
```

---

## Quick Start Examples

### 1. Minimal Setup (Embedding + Vector Store Only)

```csharp
using TechieRag;

var rag = new TechieRagBuilder()
    .UseOllama()                // Embedding via Ollama
    .UseSqliteVec()             // SQLite vector store
    .Build();

await rag.InitializeAsync();
await rag.IngestAsync("./documents/myfile.pdf");
var results = await rag.SearchAsync("search query", topK: 5);
```

### 2. Full RAG + LLM (Ask Questions About Documents)

```csharp
var rag = new TechieRagBuilder()
    .UseOllama()                                    // Embedding
    .UseSqliteVec()                                 // Vector Store
    .UseOpenAICompatibleLlm(                        // LLM
        "https://api.openai.com/v1", "sk-...", "gpt-4o")
    .WithUsageTracking()                            // Token tracking
    .Build();

await rag.InitializeAsync();
await rag.IngestDirectoryAsync("./documents");

// Auto-RAG: search + generate
var response = await rag.AskAsync("What is this project about?");
Console.WriteLine(response.Answer);
Console.WriteLine($"Sources: {string.Join(", ", response.Sources.Select(s => s.Chunk.Metadata["SourceFile"]))}");
Console.WriteLine($"Tokens: {response.Usage.TotalTokens}");
```

### 3. Streaming RAG Chat

```csharp
var rag = new TechieRagBuilder()
    .UseOllama()
    .UseSqliteVec()
    .UseAnthropicLlm("sk-ant-...", "claude-sonnet-4-5-20250929")
    .WithConversationMemory()
    .Build();

await rag.InitializeAsync();

await foreach (var token in rag.AskStreamAsync("Explain vector databases"))
{
    Console.Write(token);
}
```

### 4. Direct LLM Access (No RAG)

```csharp
var rag = new TechieRagBuilder()
    .UseOllama()
    .UseSqliteVec()
    .UseGeminiLlm("AIza...", "gemini-2.0-flash")
    .Build();

var llm = rag.GetLlmProvider()!;

// Simple completion
var response = await llm.CompleteAsync("Write a haiku about coding");
Console.WriteLine(response.Content);

// Streaming completion
await foreach (var token in llm.CompleteStreamAsync("Tell me a story"))
{
    Console.Write(token);
}

// Typed/structured output
var analysis = await llm.CompleteAsync<SentimentAnalysis>(
    "Analyze: 'I love this library!'");

public class SentimentAnalysis
{
    public string Sentiment { get; set; } = "";
    public float Score { get; set; }
    public string Explanation { get; set; } = "";
}
```

### 5. Tool Calling with Agent Loop

```csharp
var rag = new TechieRagBuilder()
    .UseOllama()
    .UseSqliteVec()
    .UseOpenAICompatibleLlm("https://api.openai.com/v1", "sk-...", "gpt-4o")
    .WithTools(tools =>
    {
        tools.Register(
            "get_weather",
            "Gets current weather for a city",
            """{"type":"object","properties":{"city":{"type":"string"}},"required":["city"]}""",
            async (argsJson, ct) =>
            {
                var args = JsonSerializer.Deserialize<WeatherArgs>(argsJson)!;
                return $"Weather in {args.City}: 25C, Sunny";
            });

        tools.Register(
            "calculate",
            "Evaluates a math expression",
            """{"type":"object","properties":{"expression":{"type":"string"}},"required":["expression"]}""",
            async (argsJson, ct) =>
            {
                var args = JsonSerializer.Deserialize<CalcArgs>(argsJson)!;
                var result = new DataTable().Compute(args.Expression, null);
                return result?.ToString() ?? "Error";
            });
    })
    .Build();

// Agent loop runs automatically - LLM decides which tools to call
var response = await rag.AskAsync(
    "What's the weather in Delhi and what is 42 * 17?");
Console.WriteLine(response.Answer);
```

### 6. Token Budget Management

```csharp
var rag = new TechieRagBuilder()
    .UseOllama()
    .UseSqliteVec()
    .UseOpenAICompatibleLlm("https://api.openai.com/v1", "sk-...", "gpt-4o")
    .WithUsageTracking(tracking =>
    {
        tracking.MaxCostUsd = 10.00m;
        tracking.AlertThreshold = 0.8f;
        tracking.BlockOnExceeded = true;
    })
    .Build();

var tracker = rag.GetTokenTracker();
tracker.OnBudgetAlert += (_, alert) =>
{
    Console.WriteLine(alert.IsExceeded
        ? "BUDGET EXCEEDED!"
        : $"Warning: {alert.Status.CostUtilization:P0} of budget used.");
};

var usage = tracker.GetSessionUsage();
Console.WriteLine($"Tokens: {usage.TotalTokens:N0}, Cost: ${usage.TotalEstimatedCostUsd:F2}");
```

### 7. Primary + Fallback LLM

```csharp
var rag = new TechieRagBuilder()
    .UseOllama()
    .UseSqliteVec()
    .UseOpenAICompatibleLlm("https://api.openai.com/v1", "sk-...", "gpt-4o")
    .WithFallbackLlm(fallback =>
    {
        fallback.Source = LlmSource.Ollama;
        fallback.Endpoint = "http://localhost:11434";
        fallback.Model = "llama3.2";
    })
    .WithResilience(r =>
    {
        r.MaxRetries = 3;
        r.CircuitBreakerThreshold = 5;
    })
    .Build();

// If OpenAI fails, automatically falls back to local Ollama
var response = await rag.AskAsync("What is quantum computing?");
```

---

## TechieRagBuilder Methods (Fluent API)

### Embedding Providers

| Method | Description |
|--------|-------------|
| `UseOllama(endpoint, model)` | Ollama embedding (default: localhost:11434, bge-m3) |
| `UseLmStudio(endpoint, model)` | LM Studio embedding |
| `UseOnnx(modelPath)` | ONNX Runtime local embedding |
| `UseAzureOpenAI(endpoint, apiKey, model)` | Azure OpenAI embedding |
| `UseHttpEmbedding(endpoint, apiKey, model)` | Generic HTTP embedding API |
| `UseEmbedded()` | ONNX embedded (requires TechieRag.Embedded package) |

### Vector Stores

| Method | Description |
|--------|-------------|
| `UseSqliteVec(databasePath)` | SQLite store in one database file. The argument is a file path, used exactly as given, or a connection string that names the file, such as `"Data Source=app.db"` (REQ-RAG-167; before 1.3.0 that form failed with SQLite Error 14). No native SQLite extension is loaded: vectors are kept in a column and ranked by an exact cosine scan in managed code, the same on every platform. The store creates two tables, `Documents` and `Chunks`. `UseSqliteVec()` with no path uses the per-app default database (`DataRoot.DefaultDatabasePath`) |
| `UsePgVector(connectionString)` | PostgreSQL with pgvector extension |
| `UsePostgres(connectionString, defaultUserId)` | Vectors, conversations and workspaces in one PostgreSQL database (REQ-RAG-152) |
| `UseQdrant(endpoint, apiKey)` | Qdrant vector database |

### LLM Providers

| Method | Description |
|--------|-------------|
| `UseOllamaLlm(endpoint, model)` | Ollama (default: localhost:11434, llama3.2) |
| `UseLmStudioLlm(endpoint, model)` | LM Studio (default: localhost:1234) |
| `UseOpenAICompatibleLlm(endpoint, apiKey, model)` | OpenAI-compatible REST API |
| `UseOpenAICompatibleLlm(endpoint, apiKey, model, headers, sessionHeader?)` | v3: same, with extra request headers and a per-conversation session header (Phase-2 Features, 6) |
| `UseAzureAIFoundryLlm(endpoint, apiKey, model, apiVersion)` | Azure AI Foundry |
| `UseGeminiLlm(apiKey, model)` | Google Gemini (default: gemini-2.0-flash) |
| `UseAnthropicLlm(apiKey, model)` | Anthropic Claude (default: claude-sonnet-4-5-20250929) |
| `UseCustomLlmProvider(factory)` | Custom ILlmProvider implementation |
| `UseLlm(source, endpoint, apiKey, model, temperature, maxTokens)` | Generic LLM configuration |
| `UseLlmForModel(modelName, apiKey?)` | v3: route by model name through `ModelRouter` (see Phase-2 Features, 7) |
| `UseChatGptSubscriptionLlm(signInCallback, options?)` | v3: the user's ChatGPT subscription, device-code sign-in (Phase-2 Features, 6) |
| `UseLocalLlm(...)` | v3: in-process local model, `TechieRag.Local` package (Phase-2 Features, 2) |

### Supporting Features

| Method | Description |
|--------|-------------|
| `WithFallbackLlm(configure)` | Configure fallback LLM provider |
| `WithApiKeys(llm?, embedding?, vectorStore?, rerank?, llmFallback?)` | v3: set the keys of configured sections in code; the way keys reach an `AddTechieRag(section, rag => ...)` setup, since a section may hold none |
| `WithLlmHeaders(headers)` | v3: extra request headers for the OpenAI-compatible LLM, in code |
| `WithUsageTracking(configure?)` | Enable token usage tracking and budgets |
| `WithConversationMemory()` | Enable conversation history management |
| `WithPromptTemplate(systemPrompt?, contextTemplate?)` | Customize RAG prompt templates |
| `WithCustomPromptTemplate(factory)` | Custom IPromptTemplate implementation |
| `WithResilience(configure?)` | Configure retry, timeout, circuit breaker |
| `WithToolHandler(handler)` | Register IToolHandler for tool calling (a `ToolRegistry`, an `McpToolHandler`, a composite) |
| `WithTools(configure)` | Register tools with delegate-based handlers |
| `WithLogging(loggerFactory)` | `ILoggerFactory` for every component |
| `WithReranker(source, apiKey, model?, endpoint?, topN, candidateCount)` | v3: Cohere or Jina rerank stage (Phase-2 Features, 9) |
| `WithReranker(factory, topN, candidateCount)` | v3: custom `IReranker` |
| `UseEmbeddedReranker(modelDirectory?, topN, candidateCount)` | v3: ONNX cross-encoder rerank, `RerankSource.LocalOnnx` (`TechieRag.Embedded`) |
| `WithPersistence(provider, connectionString = null, defaultUserId)` | v3: SQLite/PostgreSQL conversation and workspace stores (Phase-2 Features, 10); a null connection string is the per-app SQLite default (1.1.3, TR-RAG-049) |
| `UseModelRoot(path)` | v3: the folder every local model downloads to (`TechieRag.Embedded`; Phase-2 Features, 3) |

---

## Phase-2 Features (v3)

One subsection per feature: the package and namespaces it needs, the public signatures (copied from the source), and one call example. `rag` is an `ITechieRag` built as in the Quick Start.

### 1. Typed streaming: `ChatStreamEventsAsync` and `RunStreamAsync`

Package `TechieRag`; namespaces `TechieRag.Abstractions`, `TechieRag.Models`, `TechieRag.Services`, `TechieRag.Llm`.

```csharp
// ILlmProvider - additive with a default implementation; the six built-in providers, the local model
// and the subscription provider override it. Order: TextDelta* (Thinking events among them, normally
// all before the answer), ToolCall*, then exactly one Completed.
IAsyncEnumerable<LlmStreamEvent> ChatStreamEventsAsync(IReadOnlyList<ChatMessage> messages,
    LlmCompletionOptions? options = null, CancellationToken cancellationToken = default);

public enum LlmStreamEventKind { TextDelta, ToolCall, Completed, Thinking }
public sealed class LlmStreamEvent
{
    public required LlmStreamEventKind Kind { get; init; }
    public string? Text { get; init; }          // TextDelta and Thinking
    public ToolCall? ToolCall { get; init; }    // ToolCall: id, name, complete arguments JSON
    public TokenUsage? Usage { get; init; }     // Completed
    public string? FinishReason { get; init; }  // Completed
    public string? ModelName { get; init; }     // Completed
    public string? ProviderState { get; init; } // Completed: opaque, for the next call (Anthropic thinking blocks)
    public ToolCall? IncompleteToolCall { get; init; } // Completed: the call the output limit cut off; never run it
    public bool OutputLimitReached { get; }     // Completed with FinishReason "length" or "max_tokens"
    public static LlmStreamEvent FromText(string text);
    public static LlmStreamEvent FromThinking(string text);
    public static LlmStreamEvent FromToolCall(ToolCall toolCall);
    public static LlmStreamEvent FromCompleted(TokenUsage usage, string finishReason, string modelName);
    public static LlmStreamEvent FromCompleted(TokenUsage usage, string finishReason, string modelName, string? providerState);
    public static LlmStreamEvent FromCompleted(TokenUsage usage, string finishReason, string modelName, string? providerState, ToolCall? incompleteToolCall);
}

// TechieRag.Llm.LlmStreamEventExtensions - the text-only projection (what ChatStreamAsync returns)
public static IAsyncEnumerable<string> ToTextStreamAsync(this IAsyncEnumerable<LlmStreamEvent> events,
    CancellationToken cancellationToken = default);

// TechieRag.Services.AgentLoopRunner - the classic and the streaming agent loop
public AgentLoopRunner(ILlmProvider llmProvider, IToolHandler toolHandler,
    ILogger<AgentLoopRunner>? logger = null, int maxIterations = 10);
public Task<LlmResponse> RunAsync(List<ChatMessage> messages, LlmCompletionOptions? options = null,
    IProgress<AgentStep>? progress = null, CancellationToken cancellationToken = default);
public IAsyncEnumerable<AgentStreamEvent> RunStreamAsync(List<ChatMessage> messages, LlmCompletionOptions? options = null,
    IProgress<AgentStep>? progress = null, CancellationToken cancellationToken = default);

public enum AgentStreamEventKind { TextDelta, ToolCallRequested, ToolExecuted, Completed }
public sealed class AgentStreamEvent
{
    public required AgentStreamEventKind Kind { get; init; }
    public required int Iteration { get; init; }
    public string? Text { get; init; }             // TextDelta
    public ToolCall? ToolCall { get; init; }       // ToolCallRequested, ToolExecuted
    public ToolResult? ToolResult { get; init; }   // ToolExecuted
    public LlmResponse? Response { get; init; }    // Completed: the final answer; Usage is summed over the run
    public bool MaxIterationsReached { get; init; }
}
```

```csharp
var llm = rag.GetLlmProvider()!;
var messages = new List<ChatMessage> { ChatMessage.User("Summarise the release notes") };

await foreach (var e in llm.ChatStreamEventsAsync(messages))
{
    switch (e.Kind)
    {
        case LlmStreamEventKind.TextDelta: Console.Write(e.Text); break;
        case LlmStreamEventKind.ToolCall: Console.WriteLine($"tool requested: {e.ToolCall!.Name}"); break;
        case LlmStreamEventKind.Completed: Console.WriteLine($"{e.Usage!.TotalTokens} tokens, {e.FinishReason}"); break;
    }
}

// The streaming agent loop: text arrives as it is written, tools run as the model asks for them
var runner = new AgentLoopRunner(llm, toolRegistry);
await foreach (var step in runner.RunStreamAsync(messages))
{
    if (step.Kind == AgentStreamEventKind.TextDelta) Console.Write(step.Text);
    else if (step.Kind == AgentStreamEventKind.ToolExecuted) Console.WriteLine($"[{step.ToolCall!.Name}: {step.ToolResult!.Content}]");
    else if (step.Kind == AgentStreamEventKind.Completed) Console.WriteLine($"done: {step.Response!.Usage.TotalTokens} tokens");
}
```

A custom `ILlmProvider` that implements `ChatStreamAsync` on top of the typed method must override `ChatStreamEventsAsync` too, or the two defaults call each other.

### 2. Local model: `TechieRag.Local`

Package `TechieRag.Local` (depends on `TechieRag.Embedded`); namespace `TechieRag.Local`. One provider, `LocalLlmProvider : ILlmProvider, IDisposable, IAsyncDisposable`, over ONNX Runtime GenAI on Windows, Linux (x64, Arm64), Apple-silicon macOS, Android, iOS and Mac Catalyst (an Intel Mac throws `PlatformNotSupportedException` on load). The weights are downloaded once into the model root after the user accepts the licence terms, never packed. `SupportsToolCalling` is true for the shipped catalogue models (`Qwen25Instruct05B`, `Phi3Mini4kInstruct`); a request with tools is refused for unsupported models. A MAUI app writes no native wiring: the package's `buildTransitive` targets add the ONNX Runtime GenAI native library on Android, iOS and Mac Catalyst.

| Model | Id | Where it is the default | Download | Licence |
|-------|----|-------------------------|----------|---------|
| Qwen2.5 0.5B Instruct | `qwen2.5-0.5b-instruct` (`LocalModel.Qwen25Instruct05B`) | Android and iOS (phones) | 333 MB | Apache-2.0 |
| Phi-3 mini 4k Instruct | `phi-3-mini-4k-instruct` (`LocalModel.Phi3Mini4kInstruct`) | Windows, macOS, Linux, Mac Catalyst | 2.7 GB | MIT |

```csharp
// TechieRag.Local.LocalLlmBuilderExtensions - four overloads
public static TechieRagBuilder UseLocalLlm(this TechieRagBuilder builder, Action<LocalLlmOptions>? configure = null);   // LocalModel.PlatformDefault
public static TechieRagBuilder UseLocalLlm(this TechieRagBuilder builder, string modelId, Action<LocalLlmOptions>? configure = null);
public static TechieRagBuilder UseLocalLlm(this TechieRagBuilder builder, DirectoryInfo modelFolder, LocalChatTemplate chatTemplate,
    int contextLength = 4_096, Action<LocalLlmOptions>? configure = null);   // a folder the host placed: nothing downloaded, no terms asked
public static TechieRagBuilder UseLocalLlm(this TechieRagBuilder builder, LocalModel model, Action<LocalLlmOptions>? configure = null);

// TechieRag.Local.LocalLlm
public static void Register(Action<LocalLlmOptions>? configure = null);   // makes LlmSource.Local and the "local/<model>" route work from configuration
public static LocalLlmProvider Create(string? modelId = null, ILoggerFactory? loggerFactory = null, Action<LocalLlmOptions>? configure = null);

// TechieRag.Local.LocalModel
public static LocalModel Qwen25Instruct05B { get; }
public static LocalModel Phi3Mini4kInstruct { get; }
public static LocalModel PlatformDefault { get; }
public static IReadOnlyList<LocalModel> All { get; }
public static bool IsPhonePlatform { get; }
public static LocalModel? FromId(string? id);
public static LocalModel FromHuggingFace(string repository, string? folder = null, string? version = null);   // any ONNX Runtime GenAI model by name
public string Id { get; }  public string DisplayName { get; }  public string LicenceName { get; }  public Uri? TermsUrl { get; }
public LocalChatTemplate ChatTemplate { get; }  public int ContextLength { get; }  public bool RunsOnPhones { get; }
public LocalModelTerms GetTerms();
public Task<LocalModelTerms> GetTermsAsync(CancellationToken cancellationToken = default);
public bool IsDownloaded();                // every final file in place at its pinned size, LoRA adapters included (a .part file does not count); a folder model: genai_config.json and every file it names; reads sizes only, no network, no load (REQ-RAG-204)
public long GetPendingBytes();             // bytes a download would still fetch, adapters included (.part counts its remainder); -1 for a Hugging Face model or adapter never resolved here (GetTermsAsync resolves both); a folder model 0 or -1
public Task DownloadAsync(LocalLlmOptions? options = null, CancellationToken cancellationToken = default);   // terms, download, SHA-256 check, then each LoRA adapter's; does not load

public enum LocalChatTemplate { ChatMl, Phi3, Llama3, Gemma, ModelDefined }

// TechieRag.Local.LocalLlmOptions
public sealed class LocalLlmOptions
{
    public ILoggerFactory? LoggerFactory { get; set; }
    public LocalModel? Model { get; set; }
    public int? ContextSize { get; set; }
    public int? Threads { get; set; }
    public int MaxTokens { get; set; } = 512;
    public float Temperature { get; set; } = 0.7f;
    public float TopP { get; set; } = 0.95f;
    public bool TermsAccepted { get; set; }                                                        // the host already showed the terms
    public Func<LocalModelTerms, CancellationToken, Task<bool>>? ConfirmTermsAsync { get; set; }   // ask the user before the first download
}
public sealed record LocalModelTerms(string ModelId, string DisplayName, string LicenceName, Uri? TermsUrl) { public long DownloadBytes { get; init; } }

// Exceptions (namespace TechieRag.Local)
public sealed class LocalModelTermsNotAcceptedException : InvalidOperationException { public LocalModelTerms Terms { get; } }   // no request was sent
public sealed class LocalModelMemoryException : InvalidOperationException { public string ModelId { get; } public long RequiredBytes { get; } public long AvailableBytes { get; } }
public sealed class LocalPromptTooLongException : ArgumentException { public string ModelId { get; } public int PromptTokens { get; } public int ContextTokens { get; } }   // thrown before inference
public sealed class LocalModelIntegrityException : IOException   // a downloaded file's hash did not match; the file was deleted
```

```csharp
using TechieRag.Local;

var rag = new TechieRagBuilder()
    .UseEmbedded()
    .UseSqliteVec()
    .UseLocalLlm(o => o.ConfirmTermsAsync = (terms, ct) =>
        ShowTermsDialogAsync(terms.DisplayName, terms.LicenceName, terms.TermsUrl, terms.DownloadBytes, ct))
    .Build();

try
{
    var answer = await rag.AskAsync("What does the contract say about notice periods?");
}
catch (LocalModelTermsNotAcceptedException ex) { /* the user declined ex.Terms; nothing was downloaded */ }
catch (LocalModelMemoryException ex) { /* ex.RequiredBytes > ex.AvailableBytes: pick a smaller model */ }
catch (LocalPromptTooLongException ex) { /* ex.PromptTokens > ex.ContextTokens: trim the prompt or topK */ }

// A named model instead of the default: by id, or any ONNX Runtime GenAI model on Hugging Face
// (licence shown through ConfirmTermsAsync first, every file checked against Hugging Face's fingerprint)
builder.UseLocalLlm("qwen2.5-0.5b-instruct");
builder.UseLocalLlm(LocalModel.FromHuggingFace("microsoft/Phi-3-mini-4k-instruct-onnx",
    folder: "cpu_and_mobile/cpu-int4-rtn-block-32-acc-level-4", version: null), o => o.TermsAccepted = true);

// From configuration: call once at startup, then "Llm": { "Source": "Local", "Model": "qwen2.5-0.5b-instruct" }
LocalLlm.Register();
```

### 3. Embedded embeddings on phones and desktops: `TechieRag.Embedded`

Package `TechieRag.Embedded`; namespace `TechieRag.Embedded` (`ModelRoot` is in the core's `TechieRag.Models`). `UseEmbedded()` picks the platform default: **bge-m3** (1024 dimensions, multilingual, a 2.3 GB first download) on Windows, macOS, Mac Catalyst and Linux; **all-MiniLM-L6-v2** (384 dimensions, English, 91 MB) on Android and iOS, where bge-m3 is refused with `NotSupportedException`. The files go to `<ModelRoot>/<model>`; the size is raised before the first byte; a cancelled download resumes from its `.part` file. A MAUI app writes **no native wiring**: the package's `buildTransitive` targets add the ONNX Runtime native library on Android, iOS and Mac Catalyst (knobs `TechieRagDisableOnnxNativeWiring`, `TechieRagDisableOnnxCustomOpsStub`, `TechieRagOnnxRuntimeVersion`). `TECHIERAG_MODEL_BASE_URL` redirects every download to a mirror.

```csharp
// TechieRag.Embedded.TechieRagBuilderExtensions
public static TechieRagBuilder UseEmbedded(this TechieRagBuilder builder);                        // EmbeddedModel.PlatformDefault
public static TechieRagBuilder UseEmbedded(this TechieRagBuilder builder, EmbeddedModel model);   // EmbeddedModel.BgeM3 or EmbeddedModel.MiniLM
public static TechieRagBuilder UseModelRoot(this TechieRagBuilder builder, string modelRoot);     // same as ModelRoot.Set(path); call before the first model loads
public static TechieRagBuilder UseEmbeddedModel(this TechieRagBuilder builder, string modelDirectory, int dimensions = 384, int maxSequenceLength = 512);
public static TechieRagBuilder UseEmbeddedReranker(this TechieRagBuilder builder, string? modelDirectory = null, int topN = 0, int candidateCount = 20);

// TechieRag.Embedded.EmbeddedModel
public static EmbeddedModel BgeM3 { get; }       // "bge-m3", 1024 dimensions, desktops only
public static EmbeddedModel MiniLM { get; }      // "all-minilm-l6-v2", 384 dimensions, allowed on phones
public static EmbeddedModel PlatformDefault { get; }
public static IReadOnlyList<EmbeddedModel> All { get; }
public static bool IsPhonePlatform { get; }
public static EmbeddedModel? FromName(string? name);
public string Name { get; }  public int Dimensions { get; }  public int MaxSequenceLength { get; }  public bool RunsOnPhones { get; }
public long DownloadBytes { get; }  public string DownloadSize { get; }
public string GetModelDirectory();  public bool IsDownloaded();  public IReadOnlyList<ModelDownloadFile> GetDownloadFiles();

// TechieRag.Models.ModelRoot (core) - one folder for every local model: embedder, reranker, local LLM
public const string EnvironmentVariable = "TECHIERAG_MODEL_ROOT";   // host override without code
public static string DefaultPath { get; }     // <LocalApplicationData>/TechieRag/models
public static string Current { get; }
public static void Set(string? path);
public static string GetModelDirectory(string modelName);

// TechieRag.Embedded.ModelDownloadService - the one downloader (embedder, reranker, local model)
public static ModelDownloadService Instance { get; }
public event EventHandler<ModelDownloadSizeEventArgs>? DownloadSizeKnown;   // before the first byte; set e.Decline = true to refuse
public event EventHandler<ModelDownloadProgress>? ProgressChanged;
public ModelDownloadProgress Progress { get; }
public bool IsDownloading { get; }  public bool IsModelReady { get; }
public Task DownloadAsync(string modelName, string destinationDirectory, IReadOnlyList<ModelDownloadFile> files, CancellationToken cancellationToken = default);

public sealed class ModelDownloadSizeEventArgs : EventArgs
{ public string ModelName { get; } public long TotalBytes { get; } public string DisplaySize { get; } public int FileCount { get; } public string DestinationDirectory { get; } public bool Decline { get; set; } }
public class ModelDownloadProgress
{ public ModelDownloadStatus Status; public string? CurrentFile; public long BytesDownloaded; public long TotalBytes; public int OverallBytesProgressPercent; public string StatusMessage; public string? ErrorMessage; }
public enum ModelDownloadStatus { NotStarted, Checking, Downloading, Completed, Failed }
public sealed class ModelDownloadDeclinedException : OperationCanceledException { public string ModelName { get; } public long TotalBytes { get; } }
```

```csharp
using TechieRag.Embedded;

ModelDownloadService.Instance.DownloadSizeKnown += (_, e) =>
    e.Decline = !UserAgreesToDownload(e.ModelName, e.DisplaySize);      // "91 MB" on a phone, "2.3 GB" on a desktop, before any byte
ModelDownloadService.Instance.ProgressChanged += (_, p) =>
    progressBar.Value = p.OverallBytesProgressPercent;                  // a cancelled download resumes from its .part file

var rag = new TechieRagBuilder()
    .UseModelRoot(Path.Combine(FileSystem.AppDataDirectory, "models"))   // optional; the default is the per-user app-data folder
    .UseEmbedded()                                                       // bge-m3 on desktops, all-MiniLM-L6-v2 on Android and iOS
    .UseSqliteVec()
    .Build();
await rag.InitializeAsync();
```

### 4. Agents package: `TechieRag.Agents`

Package `TechieRag.Agents` (Microsoft Agent Framework); namespaces `TechieRag.Agents`, `TechieRag.Agents.Interop`, `TechieRag.Agents.DependencyInjection`. The agent retrieves from the same `ITechieRag` through the core's agentic contract (`TechieRag.Agentic`, below), so the classic loop and the MAF agent share one tested retrieval behaviour.

```csharp
// TechieRag.Agents.TechieRagAgentBuilder
public TechieRagAgentBuilder(ITechieRag rag);
public TechieRagAgentBuilder UseLmStudio(string endpoint, string model);
public TechieRagAgentBuilder UseOllama(string endpoint = "http://localhost:11434", string model = "llama3.2");
public TechieRagAgentBuilder UseOpenAI(string apiKey, string model = "gpt-4o-mini", string endpoint = "https://api.openai.com");
public TechieRagAgentBuilder UseOpenAICompatible(string endpoint, string model, string? apiKey = null);
public TechieRagAgentBuilder UseConfiguredLlm();                          // rag's own ILlmProvider through LlmProviderChatClient
public TechieRagAgentBuilder UseCustomChatClient(Func<IChatClient> factory);
public TechieRagAgentBuilder UseRetrievalSource(IRetrievalSource source);
public TechieRagAgentBuilder WithRetrieval(Action<RetrievalToolOptions> configure);
public TechieRagAgentBuilder WithToolHandler(IToolHandler handler);       // any TechieRag tool handler, adapted
public TechieRagAgentBuilder WithTools(params AITool[] tools);
public TechieRagAgentBuilder WithInstructions(string value);
public TechieRagAgentBuilder WithAdditionalInstructions(string? value);
public TechieRagAgentBuilder WithMaxToolIterations(int max = 8);
public TechieRagAgentBuilder WithTrace(IProgress<AgentStep> progress);
public TechieRagAgentBuilder WithChatOptions(Action<ChatOptions> configure);
public TechieRagAgentBuilder WithChatHistoryProvider(ChatHistoryProvider provider);
public TechieRagAgentBuilder WithPrefetch(bool enabled = true);
public TechieRagAgentBuilder WithLogging(ILoggerFactory factory);
public TechieRagAgentBuilder WithName(string value);
public ITechieRagAgent Build();

// TechieRag.Agents.ITechieRagAgent
AIAgent Agent { get; }
ITechieRag Rag { get; }
Task<AgentSession> CreateSessionAsync(CancellationToken cancellationToken = default);
Task<AgentRagResponse> AskAsync(string question, AgentSession? session = null, CancellationToken cancellationToken = default);
Task<AgentRagResponse> AskAsync(IEnumerable<Microsoft.Extensions.AI.ChatMessage> messages, AgentSession? session = null, CancellationToken cancellationToken = default);
IAsyncEnumerable<RagStreamEvent> AskStreamAsync(string question, AgentSession? session = null, CancellationToken cancellationToken = default);

public sealed class AgentRagResponse
{
    public required string Answer { get; init; }
    public required IReadOnlyList<SearchResult> Sources { get; init; }
    public required IReadOnlyList<RetrievalTrace> Searches { get; init; }
    public required IReadOnlyList<ToolApprovalRequestContent> PendingApprovals { get; init; }
    public required AgentResponse Raw { get; init; }
}

// TechieRag.Agents.DependencyInjection - registers ITechieRagAgent and a keyed AIAgent ("techierag"); needs AddTechieRag first
public static IServiceCollection AddTechieRagAgent(this IServiceCollection services, Action<TechieRagAgentBuilder> configure);

// TechieRag.Agents.Interop - the seam adapters, public API
public LlmProviderChatClient(ILlmProvider provider);                                   // ILlmProvider -> IChatClient (streams over ChatStreamEventsAsync)
public static IList<AITool> ToolHandlerFunctions.From(IToolHandler handler);           // IToolHandler -> AITool[] (RequiresConfirmation -> approval)
public AIToolHandler(IEnumerable<AITool> tools);                                       // AITool[] -> IToolHandler
public static AIToolHandler AIToolHandler.FromAgent(AIAgent agent, AgentSession? session = null);   // an agent as one tool
public static AIAgent AgentStepReporter.WithAgentSteps(this AIAgent agent, IProgress<AgentStep> progress, int? maxIterations = null);
public ConversationMemoryChatHistoryProvider(IConversationMemory memory);              // IConversationMemory -> ChatHistoryProvider
```

```csharp
using TechieRag.Agents;
using TechieRag.Agents.Interop;

var agent = new TechieRagAgentBuilder(rag)
    .UseLmStudio("http://localhost:1234", "qwen3-8b")   // or .UseConfiguredLlm() to reuse rag's ILlmProvider
    .WithToolHandler(toolRegistry)
    .WithTrace(new Progress<AgentStep>(step => Console.WriteLine(step)))
    .Build();

var session = await agent.CreateSessionAsync();
var reply = await agent.AskAsync("Which invoices are overdue?", session);
Console.WriteLine(reply.Answer);
Console.WriteLine($"{reply.Searches.Count} searches, {reply.Sources.Count} sources");

await foreach (var ev in agent.AskStreamAsync("And last month?", session))
{
    if (ev.Type == RagStreamEventType.Token) Console.Write(ev.Token);
}

// ASP.NET Core
builder.Services.AddTechieRag(builder.Configuration.GetSection("TechieRag"));
builder.Services.AddTechieRagAgent(a => a.UseConfiguredLlm().WithMaxToolIterations(6));

// Seam adapters: one provider configuration and one tool catalogue for both worlds
IChatClient client = new LlmProviderChatClient(rag.GetLlmProvider()!);
IList<AITool> tools = ToolHandlerFunctions.From(toolRegistry);
IToolHandler agentAsTool = AIToolHandler.FromAgent(agent.Agent);
```

**Agentic retrieval on the classic loop** (core, namespace `TechieRag.Agentic`, no extra package). The model decides when and how often to search; every search is traced and every chunk gets a stable reference (`S1`, `S2`, ...).

```csharp
public static ToolRegistry RegisterKnowledgeBase(this ToolRegistry registry, IRetrievalSource source, RetrievalToolOptions? options, RetrievalTurnState state);
public TechieRagRetrievalSource(ITechieRag rag, bool rerank = false);          // IRetrievalSource over ITechieRag
public sealed class RetrievalToolOptions { TopK = 5; MaxTopK = 20; MaxSearchesPerTurn = 4; WeakScoreThreshold = 0.55f; NoneScoreThreshold = 0.35f; Rerank; MaxChunkChars = 1500; DocumentFilter; IncludeScores = true; }
public sealed class RetrievalTurnState { void BeginTurn(); int SearchesUsed; IReadOnlyList<SearchResult> Collected; IReadOnlyList<RetrievalTrace> Searches; string? GetRef(string chunkId); }
public static class AgenticInstructions { public const string Default; public static string WithDomainGuidance(string? extra); }
```

```csharp
using TechieRag.Agentic;

var state = new RetrievalTurnState();
var registry = new ToolRegistry()
    .RegisterKnowledgeBase(new TechieRagRetrievalSource(rag), new RetrievalToolOptions { TopK = 5 }, state);
var runner = new AgentLoopRunner(rag.GetLlmProvider()!, registry);

state.BeginTurn();                                               // once per user turn
var messages = new List<ChatMessage>
{
    ChatMessage.System(AgenticInstructions.Default),
    ChatMessage.User("Who signed the 2025 lease?")
};
var response = await runner.RunAsync(messages);
// state.Collected: the chunks the model retrieved (cite by state.GetRef(chunk.Id)); state.Searches: the trace
```

### 5. Subscription sign-in: `UseChatGptSubscriptionLlm`

Package `TechieRag`; namespaces `TechieRag`, `TechieRag.Llm`, `TechieRag.Models`, `TechieRag.Abstractions`. The user's own ChatGPT subscription is the LLM, reached through OpenAI's device-code sign-in instead of an API key. The host drives the browser; the library waits for the authorisation and keeps the session in an `ISubscriptionSessionStore` the host supplies (in-memory by default). **Only ChatGPT permits this today** (checked 2026-09-24): the other vendors in the catalog are rows with `Permitted = false` and have no builder method. Vendor terms are dated facts in `LlmConnectorCatalog`, never rules in code; show them before sign-in.

```csharp
// TechieRag.TechieRagBuilder
public TechieRagBuilder UseChatGptSubscriptionLlm(Func<SubscriptionSignInPrompt, CancellationToken, Task> signInCallback,
    ChatGptSubscriptionOptions? options = null);

public sealed record SubscriptionSignInPrompt { string ConnectorName; Uri VerificationUri; string UserCode; DateTimeOffset ExpiresAt; }   // TechieRag.Models

// TechieRag.Llm.ChatGptSubscriptionOptions
public sealed class ChatGptSubscriptionOptions
{
    public string Model { get; set; } = "gpt-6-luna";
    public ISubscriptionSessionStore? SessionStore { get; set; }          // null: InMemorySubscriptionSessionStore (lost on restart)
    public string ClientId { get; set; } = CodexPublicClientId;
    public Uri Issuer { get; set; } = new("https://auth.openai.com");
    public Uri BackendEndpoint { get; set; } = new("https://chatgpt.com/backend-api/codex");
    public TimeSpan SignInTimeout { get; set; } = TimeSpan.FromMinutes(15);
    public string DefaultInstructions { get; set; } = "You are a helpful assistant.";
    public bool UseLoopbackStandIn { get; set; }                         // host tests only, see below
}

// Host tests: run your own HTTP stand-in on this machine, point Issuer and BackendEndpoint at it
// (http://127.0.0.1:<port>) and set UseLoopbackStandIn = true, with its own SessionStore. Both must be a
// loopback IP or "localhost", no other name (ArgumentException otherwise); no redirect or proxy is used.
// The stand-in session has its own connector name, so a real one is never sent to it. Never set it in production.

// TechieRag.Abstractions.ISubscriptionSessionStore - implement over the platform's secure store
Task<SubscriptionSession?> LoadAsync(string connectorName, CancellationToken cancellationToken = default);
Task SaveAsync(SubscriptionSession session, CancellationToken cancellationToken = default);
Task ClearAsync(string connectorName, CancellationToken cancellationToken = default);
public sealed record SubscriptionSession { string ConnectorName; string AccessToken; string? RefreshToken; string? IdToken; ... }   // TechieRag.Models

// TechieRag.Llm.ChatGptSubscriptionLlmProvider : ILlmProvider
public Task SignInAsync(CancellationToken cancellationToken = default);    // sign in ahead of the first model call
public Task SignOutAsync(CancellationToken cancellationToken = default);

// TechieRag.Llm.SubscriptionSignInException : InvalidOperationException - switch on Code, never on the message
public string Code { get; }
public const string CodeExpired = "SubscriptionSignInExpired";
public const string CodeRejected = "SubscriptionSignInRejected";
public const string CodeSessionRejected = "SubscriptionSessionRejected";
public const string CodeSignInRequired = "SubscriptionSignInRequired";   // the sign-in callback threw (e.g. no window during a model turn); InnerException is the callback's
public const string CodeNotPermitted = "SubscriptionNotPermitted";

// The sign-in callback MAY throw when it cannot show the prompt now; the model call then fails with
// CodeSignInRequired (a SubscriptionSignInException the callback throws keeps its own code).
public const string LlmConnectorCatalog.ChatGptSubscriptionName = "chatgpt-subscription";   // the connector key; never hardcode the string

// TechieRag.Llm.LlmConnectorCatalog rows with Source == LlmSource.Subscription carry the vendor's terms
public sealed record SubscriptionTerms { bool Permitted; string Terms; string AppliesTo; DateOnly CheckedOn; IReadOnlyList<string> Sources; string? BuilderMethod; }
public static ILlmProvider LlmProviderFactory.CreateSubscription(ModelRoute route, Func<SubscriptionSignInPrompt, CancellationToken, Task> signInCallback,
    ISubscriptionSessionStore? sessionStore = null, ILoggerFactory? loggerFactory = null);
```

```csharp
var rag = new TechieRagBuilder()
    .UseEmbedded()
    .UseSqliteVec()
    .UseChatGptSubscriptionLlm(
        async (prompt, ct) =>
        {
            // Open prompt.VerificationUri in the system browser, show prompt.UserCode, and return; the library waits.
            await Browser.OpenAsync(prompt.VerificationUri);
            ShowSignInCode(prompt.UserCode, prompt.ExpiresAt);
        },
        new ChatGptSubscriptionOptions { Model = "gpt-6-luna", SessionStore = new SecureStorageSessionStore() })
    .Build();

try
{
    var reply = await rag.AskAsync("Summarise my notes from this week");
}
catch (SubscriptionSignInException ex) when (ex.Code == SubscriptionSignInException.CodeExpired)
{
    // the code expired before the user finished; ask again
}
catch (SubscriptionSignInException ex) when (ex.Code == SubscriptionSignInException.CodeSignInRequired)
{
    // the session is gone and the callback could not show a code now: tell the user to sign in again
}

// Which vendors permit it: dated facts from the catalog, shown before sign-in
foreach (var connector in LlmConnectorCatalog.All.Where(c => c.Source == LlmSource.Subscription))
{
    var terms = connector.Subscription!;
    Console.WriteLine($"{connector.DisplayName}: {(terms.Permitted ? "permitted" : "not permitted")} (checked {terms.CheckedOn})");
}
```

### 6. Provider routing: `UseLlmForModel`, `ModelRouter`, `LlmProviderFactory.CreateForModel`

Package `TechieRag`; namespace `TechieRag.Llm`. An application persists one string, the model name, and the catalog picks the service: `claude-sonnet-4-5` routes to Anthropic, `gemini-2.0-flash` to Google, `gpt-4o` to OpenAI. Open-weight names are served by several services, so they must be qualified with the connector (`groq/llama-3.3-70b-versatile`, `local/qwen2.5-0.5b-instruct`); an unqualified one throws `InvalidOperationException`.

```csharp
// TechieRag.TechieRagBuilder
public TechieRagBuilder UseLlmForModel(string modelName, string? apiKey = null);
public TechieRagBuilder UseLlmForModel(string modelName, string? apiKey, string? endpoint);   // the app's Base URL (REQ-RAG-130)

// TechieRag.Llm.ModelRouter
public static ModelRoute? Resolve(string? modelName);
public static ModelRoute Require(string modelName);
public sealed record ModelRoute(LlmConnectorDescriptor Connector, string ModelId) { string? Endpoint; LlmSource Source; bool EndpointFromRoute; }   // "connector/model@https://host" sets the endpoint, which wins

// TechieRag.Llm.LlmProviderFactory
public static ILlmProvider Create(ModelRoute route, string? apiKey, ILoggerFactory? loggerFactory = null, int maxTokens = 2048, int? contextTokens = null);
public static ILlmProvider CreateForModel(string modelName, string? apiKey, ILoggerFactory? loggerFactory = null, int maxTokens = 2048, int? contextTokens = null, string? endpoint = null);   // endpoint: another host for the route (REQ-RAG-127)
public static Task<IReadOnlyList<string>> ListModelsAsync(ModelRoute route, string? apiKey, string? endpoint = null, CancellationToken cancellationToken = default);   // REQ-RAG-126
public static Task<IReadOnlyList<string>> ListModelsAsync(LlmConnectorDescriptor connector, string? apiKey, string? endpoint = null, CancellationToken cancellationToken = default);

// TechieRag.Llm.ModelChooser : IModelChooser - a small model chooses the model for a request (REQ-RAG-128)
public ModelChooser(ILlmProvider smallModel, ModelChooserOptions? options = null);
public Task<ModelChoice> ChooseAsync(string request, IReadOnlyList<ModelCandidate> candidates, CancellationToken cancellationToken = default);
public sealed record ModelCandidate { required string ModelId; string? Tier; string? Notes; string? Cost; }
public sealed record ModelChoice(ModelCandidate Candidate, string Reason, ModelChoiceSource Source, TokenUsage? Usage) { string ModelId; }
public enum ModelChoiceSource { SmallModel, OnlyCandidate, Fallback }
public sealed class ModelChooserOptions { int MaxRequestCharacters = 4000; string? FallbackModelId; string? Guidance; int MaxTokens = 200; }

// TechieRag.Llm.LlmConnectorCatalog
public static IReadOnlyList<LlmConnectorDescriptor> All { get; }
public static LlmConnectorDescriptor? Find(string? name);
public static LlmConnectorDescriptor Require(string name);
public static IReadOnlyList<LlmConnectorInfo> Describe();   // one row per usable connector, for a settings page (REQ-RAG-132)
public sealed record LlmConnectorDescriptor { string Name; string DisplayName; LlmSource Source; string? Endpoint; IReadOnlyList<string> ModelPrefixes; string? DefaultModel; bool RequiresApiKey = true; bool RequiresEndpoint; bool IsLocal; string? ExampleModel; string? ExampleEndpoint; IReadOnlyDictionary<string, object>? RequestBodyFields; string? SessionHeader; SubscriptionTerms? Subscription; }
public sealed record LlmConnectorInfo { string Name; string DisplayName; bool RequiresApiKey; bool RequiresEndpoint; bool RequiresSignIn; bool IsLocal; string? DefaultEndpoint; string ExampleRoute; }
public const string OpenCodeGoName = "opencode-go";   // OpenCode Go: https://opencode.ai/zen/go/v1, session header x-opencode-session
public const string VeniceName = "venice";   // https://api.venice.ai/api/v1, Venice's own system prompt switched off (REQ-RAG-131)
public const string OpenAICompatibleName = "openai-compatible";   // any chat/completions service; needs an endpoint (REQ-RAG-130)
public const string AnthropicCompatibleName = "anthropic-compatible";   // any Anthropic Messages service; needs an endpoint

// TechieRag.LlmConfig - configuration can name the connector instead of pasting its URL
public string? Connector { get; set; }   // e.g. "groq"; an explicit Endpoint still wins
public Dictionary<string, string> Headers { get; set; }   // extra headers on every OpenAI-compatible request; set in code (WithLlmHeaders), refused in a configuration section; one named here replaces the library's own
public string? SessionHeader { get; set; }   // header carrying LlmCompletionOptions.SessionId; null = the connector's own (opencode-go: x-opencode-session)
public int? MaxContextTokens { get; set; }   // context window; Ollama gets it as options.num_ctx; null (default) = the runtime's own

// TechieRag.Models.LlmCompletionOptions
public string? SessionId { get; set; }   // stable per conversation; sent in the session header; null = one id per provider instance

// TechieRag.TechieRagBuilder - any OpenAI-compatible service that needs more than a key
public TechieRagBuilder UseOpenAICompatibleLlm(string endpoint, string apiKey, string model,
    IReadOnlyDictionary<string, string>? headers, string? sessionHeader = null);
```

OpenCode Go refuses a request without `x-opencode-session` (HTTP 400 `MissingSessionID`). The `opencode-go` connector sends it; pass the same `SessionId` on every turn of one conversation. Only Go's `chat/completions` models work through it (Kimi, GLM, DeepSeek, …); its `/responses` and `/messages` models need those wire formats. OpenAI-compatible requests carry `User-Agent: TechieRag/<version>` unless `Headers` names another, as OpenCode Go asks each client to name itself.

Ollama sizes its context window per request and defaults to a small one (2k–4k tokens), silently dropping the front of a longer prompt. Set `LlmConfig.MaxContextTokens`, or pass `contextTokens` to `Create` / `CreateForModel`, and the Ollama provider sends it as `options.num_ctx`. It is unset by default because Ollama allocates the whole window up front. A reply Ollama cut off at the token limit reports `FinishReason == "length"`, as the other providers do.

```csharp
var route = ModelRouter.Require("ollama/llama3.2");
var ollama = LlmProviderFactory.Create(route, null, contextTokens: 32768);   // sends options.num_ctx: 32768
var reply = await ollama.ChatAsync(messages, new LlmCompletionOptions { MaxTokens = 4000 });
if (reply.FinishReason == "length") { /* truncated: raise MaxTokens or continue */ }
```

```csharp
var rag = new TechieRagBuilder()
    .UseOllama()
    .UseSqliteVec()
    .UseConnectorLlm(LlmConnectorCatalog.OpenCodeGoName, openCodeGoKey, "kimi-k2.7-code")
    .Build();

var provider = LlmProviderFactory.CreateForModel("opencode-go/kimi-k3", openCodeGoKey);
var reply = await provider.ChatAsync(messages, new LlmCompletionOptions { SessionId = conversation.Id });
```

```csharp
var rag = new TechieRagBuilder()
    .UseOllama()
    .UseSqliteVec()
    .UseLlmForModel("claude-sonnet-4-5", apiKey: anthropicKey)   // routes to Anthropic
    .Build();

var route = ModelRouter.Require("groq/llama-3.3-70b-versatile");   // Connector.Name "groq", Source OpenAICompatible
var gemini = LlmProviderFactory.CreateForModel("gemini-2.0-flash", googleKey);
```

### 7. Connectors and web ingestion

Package `TechieRag`; namespaces `TechieRag.Connectors`, `TechieRag.Connectors.Repository`, `TechieRag.Connectors.Email`, `TechieRag.Connectors.Http`, `TechieRag.Web`. A connector lists items, keeps a `ConnectorSyncState` so the next run fetches only what changed, and stops cleanly at a budget with a `LimitCode` (the state is kept; the next run resumes). Every outbound HTTP call goes through the connect-time SSRF guard: private, loopback and link-local targets are refused, also after a redirect or a DNS rebinding.

```csharp
// TechieRag.Connectors.ConnectorRunner
public ConnectorRunner(ILogger<ConnectorRunner>? logger = null, TimeProvider? timeProvider = null);
public Task<ConnectorRunResult> RunAsync(IDataConnector connector, ConnectorSyncState? previousSync = null,
    ConnectorRunOptions? options = null, CancellationToken cancellationToken = default);
public Task<ConnectorRunResult> RunAsync(IDataConnector connector, ConnectorSyncState? previousSync, ConnectorRunOptions? options,
    Func<ConnectorDocument, CancellationToken, Task> onDocument, CancellationToken cancellationToken = default);
public sealed record ConnectorRunResult(IReadOnlyList<ConnectorDocument> Documents, IReadOnlyList<ConnectorItem> Unchanged,
    IReadOnlyList<ConnectorItemFailure> Failures, ConnectorSyncState Sync, bool ReachedLimit = false) { public string? LimitCode { get; init; } }

// TechieRag.Connectors.ConnectorIngestionExtensions - run and ingest into rag in one call
public static Task<ConnectorIngestionResult> IngestConnectorAsync(this ITechieRag rag, IDataConnector connector,
    ConnectorSyncState? previousSync = null, ConnectorRunOptions? options = null, CancellationToken cancellationToken = default);
public sealed record ConnectorIngestionResult(IReadOnlyList<string> DocumentIds, IReadOnlyList<ConnectorItemFailure> Skipped,
    ConnectorSyncState Sync, bool ReachedLimit = false) { public string? LimitCode { get; init; } }

public sealed class ConnectorRunOptions { MaxItems = 500; MaxPages = 200; MaxItemBytes = 2 MB; MaxTotalBytes = 64 MB; RequestDelay = 100 ms; MaxConsecutiveFailures = 25; ReportUnchanged; }

// TechieRag.Connectors.ConnectorErrorCodes - switch on these, never on the English message
public const string RunByteBudgetReached = "ConnectorRunByteBudgetReached";     // LimitCode
public const string RunItemLimitReached = "ConnectorRunItemLimitReached";       // LimitCode
public const string RunPageLimitReached = "ConnectorRunPageLimitReached";       // LimitCode
public const string ImapLiteralTooLarge = "ConnectorImapLiteralTooLarge";       // ConnectorException.ErrorCode
public const string ImapResponseLineTooLong = "ConnectorImapResponseLineTooLong";   // ConnectorException.ErrorCode

// TechieRag.Connectors.Repository - GitHub or GitLab
public RepositoryConnector(IConnectorTransport transport, RepositoryConnectorOptions options, ILogger<RepositoryConnector>? logger = null);
public sealed class RepositoryConnectorOptions { RepositoryHost Host = GitHub; string ProjectPath; string? Branch; string? ApiBaseUrl; string? WebBaseUrl; string? AccessToken; IList<string> IncludeGlobs; IList<string> ExcludeGlobs; int PageSize = 100; }
public enum RepositoryHost { GitHub, GitLab }
public HttpConnectorTransport(HttpClient httpClient, ILogger<HttpConnectorTransport>? logger = null, bool blockPrivateTargets = true);   // TechieRag.Connectors.Http

// TechieRag.Connectors.Email - IMAP or mbox
public EmailConnector(IMailTransport transport, EmailConnectorOptions options, IEnumerable<IDocumentProcessor>? attachmentProcessors = null, ILogger<EmailConnector>? logger = null);
public static ImapMailTransport ImapMailTransport.Create(ImapMailboxOptions options, ILogger<ImapMailTransport>? logger = null);
public sealed class ImapMailboxOptions { string Host; int Port = 993; string Username; string Password; bool UseOAuthBearer; TimeSpan Timeout = 60 s; long MaxMessageBytes = 64 MB; }
public MboxMailTransport(string path);
public sealed class EmailConnectorOptions { IList<string> Folders = ["INBOX"]; DateTimeOffset? SinceUtc; string? SenderContains; string? SubjectContains; string? AccountAddress; bool IncludeSentByMe; bool IncludeSpam; bool IncludeAttachments; IList<string> AttachmentExtensions; long MaxAttachmentBytes = 8 MB; bool StripQuotedReplies = true; bool StripSignatures = true; int PageSize = 50; }

// TechieRag.Connectors.Email - mail actions on the same IMAP login (the reader above stays read-only)
public static ImapMailActions ImapMailActions.Create(ImapMailboxOptions options, ILogger<ImapMailActions>? logger = null);
public Task<IReadOnlyList<MailActionResult>> ApplyAsync(IEnumerable<MailAction> actions, CancellationToken cancellationToken = default);
public Task<IReadOnlyList<MailActionPlan>> DryRunAsync(IEnumerable<MailAction> actions, CancellationToken cancellationToken = default);   // sends no command that changes the mailbox
public Task<IReadOnlyList<MailActionResult>> MoveAsync / TrashAsync / AddLabelAsync / RemoveLabelAsync(IEnumerable<MailMessageRef> messages, ...);
public sealed record MailMessageRef(string Folder, string Uid, string? UidValidity = null) { static FromHeader(MailHeader); static FromConnectorItemId(string); }
public sealed record MailAction(MailMessageRef Message, MailActionKind Kind, string? Target = null) { static Move(m, folder); AddLabel(m, label); RemoveLabel(m, label); Trash(m); }
public sealed record MailActionResult(MailAction Action, MailActionOutcome Outcome /* Done, Skipped, Failed */, MailMoveStrategy Strategy, string? TargetFolder, string? Code, string? Reason) { string? NewUid; string? NewUidValidity; }   // NewUid: the target folder's UID from COPYUID, null when the server sent none
public sealed record MailActionPlan(MailAction Action, MailActionOutcome Outcome, MailMoveStrategy Strategy /* Move, CopyAndExpunge */, string? TargetFolder, IReadOnlyList<string> Commands, string? Code, string? Reason);
// MailActionCodes: MoveNotSupported, LabelsNotSupported, TrashFolderNotFound, TargetFolderNotFound, MessageNotFound, UidValidityChanged, AlreadyInFolder, ServerRefused, CopiedNotRemoved, InvalidArgument, FolderNotFound, ConnectionLost
// Trash = the \Trash special-use folder or [Gmail]/Trash, never a permanent delete; move = UID MOVE, else UID COPY + \Deleted + UID EXPUNGE of that UID; labels = Gmail X-GM-LABELS only

// TechieRag.Web.WebIngestionExtensions
public static Task<string> IngestUrlAsync(this ITechieRag rag, string url, IWebContentFetcher fetcher, CancellationToken cancellationToken = default);   // returns the document id
public static Task<WebIngestionResult> IngestSiteAsync(this ITechieRag rag, string seedUrl, IWebContentFetcher fetcher,
    WebCrawlOptions? options = null, CancellationToken cancellationToken = default);
public sealed class WebCrawlOptions { int MaxDepth = 1; int MaxPages = 25; bool SameHostOnly = true; TimeSpan RequestDelay = 250 ms; bool BlockPrivateNetworkTargets = true; }

// TechieRag.Web.HttpWebContentFetcher : IWebContentFetcher (8 MB page cap)
public HttpWebContentFetcher(HttpClient httpClient, ILogger<HttpWebContentFetcher>? logger = null, bool blockPrivateTargets = true);
public static HttpClient CreateDefaultClient(bool blockPrivateTargets = true);          // an HttpClient over the guarded handler
public static SocketsHttpHandler CreateGuardedHandler(bool blockPrivateTargets = true);  // the SSRF guard, for your own HttpClient
```

```csharp
using TechieRag.Connectors;
using TechieRag.Connectors.Email;
using TechieRag.Connectors.Http;
using TechieRag.Connectors.Repository;
using TechieRag.Web;

// A GitHub repository, incrementally: keep result.Sync and pass it back as previousSync next time
var transport = new HttpConnectorTransport(new HttpClient());
var repo = new RepositoryConnector(transport, new RepositoryConnectorOptions
{
    Host = RepositoryHost.GitHub,
    ProjectPath = "techierathore/TechieRag",
    Branch = "main",
    AccessToken = config["GitHub:Token"],
    IncludeGlobs = ["docs/**/*.md"]
});
var result = await rag.IngestConnectorAsync(repo, previousSync: savedState, new ConnectorRunOptions { MaxItems = 200 });
if (result.ReachedLimit && result.LimitCode == ConnectorErrorCodes.RunItemLimitReached)
{
    // the budget ended the run early; result.Sync resumes it next time
}
savedState = result.Sync;

// Run without ingesting, to inspect the documents first
var run = await new ConnectorRunner().RunAsync(repo, savedState, new ConnectorRunOptions());

// Email over IMAP (or new MboxMailTransport("archive.mbox") for an exported mailbox)
var mail = new EmailConnector(
    ImapMailTransport.Create(new ImapMailboxOptions { Host = "imap.example.com", Username = user, Password = secret }),
    new EmailConnectorOptions { Folders = ["INBOX"], SinceUtc = DateTimeOffset.UtcNow.AddDays(-30), IncludeAttachments = true });
await rag.IngestConnectorAsync(mail);

// Act on mail over the same login: dry run first, then apply; one result per message
var mailActions = ImapMailActions.Create(new ImapMailboxOptions { Host = "imap.gmail.com", Username = user, Password = appPassword });
var message = MailMessageRef.FromConnectorItemId(item.Id);   // or MailMessageRef.FromHeader(header)
MailAction[] actions = [MailAction.Move(message, "Archive"), MailAction.AddLabel(message, "Receipts"), MailAction.Trash(other)];
var plans = await mailActions.DryRunAsync(actions);          // plans[i].Commands, .Strategy, .TargetFolder; mailbox unchanged
var results = await mailActions.ApplyAsync(actions);
foreach (var failed in results.Where(r => r.Outcome == MailActionOutcome.Failed))
{
    // switch on failed.Code, e.g. MailActionCodes.LabelsNotSupported on a non-Gmail server
}

// Web pages: one URL, or a crawl from a seed; both go through the SSRF guard
var fetcher = new HttpWebContentFetcher(HttpWebContentFetcher.CreateDefaultClient());
var documentId = await rag.IngestUrlAsync("https://example.com/handbook", fetcher);
var site = await rag.IngestSiteAsync("https://example.com/docs/", fetcher, new WebCrawlOptions { MaxDepth = 2, MaxPages = 50 });
```

### 8. Reranking: `WithReranker`, `UseEmbeddedReranker`, `SearchOptions.Rerank`

Package `TechieRag` (Cohere, Jina, custom) or `TechieRag.Embedded` (the ONNX cross-encoder bge-reranker-v2-m3, `RerankSource.LocalOnnx`, downloaded once). The vector search fetches `candidateCount` chunks, the reranker orders them and returns `topN`. Configuration alone cannot select `LocalOnnx`: `"Rerank": { "Source": "LocalOnnx" }` throws at `Build()` unless the Embedded package's `UseEmbeddedReranker()` supplied the reranker.

**`RerankConfig.Enabled` is the default, not the switch (REQ-RAG-047, Sevak TR-RAG-012).** It decides whether a search reranks when the call passes no `SearchOptions.Rerank` and no workspace decides. A reranker is built whenever `Source` is usable (Cohere or Jina with a key, a custom factory, `UseEmbeddedReranker()`), even with `Enabled = false`, so a call or a workspace can still opt in. To build no reranker, and so avoid the embedded model's download or an API key check, leave `Source = RerankSource.None`. `WithRerankEnabledByDefault(false)` after `WithReranker(...)` keeps the reranker for opt-in use with the default off.

```csharp
// TechieRag.TechieRagBuilder
public TechieRagBuilder WithReranker(RerankSource source, string apiKey, string? model = null, string? endpoint = null, int topN = 0, int candidateCount = 20);   // Cohere or Jina
public TechieRagBuilder WithReranker(Func<IReranker> factory, int topN = 0, int candidateCount = 20);                                                       // RerankSource.Custom
public enum RerankSource { None, Cohere, Jina, LocalOnnx, Custom }

// TechieRag.Embedded.TechieRagBuilderExtensions
public static TechieRagBuilder UseEmbeddedReranker(this TechieRagBuilder builder, string? modelDirectory = null, int topN = 0, int candidateCount = 20);   // sets RerankSource.LocalOnnx

// TechieRag.ITechieRag
Task<IReadOnlyList<SearchResult>> SearchAsync(string query, SearchOptions? options, CancellationToken cancellationToken = default);
IReranker? GetReranker();
public class SearchOptions { public int TopK { get; set; } = 5; public string? DocumentFilter { get; set; } public bool? Rerank { get; set; } }   // TechieRag.Models
```

```csharp
var rag = new TechieRagBuilder()
    .UseEmbedded()
    .UseSqliteVec()
    .UseEmbeddedReranker()                                       // RerankSource.LocalOnnx: bge-reranker-v2-m3, downloads once
    // .WithReranker(RerankSource.Cohere, apiKey: cohereKey)   // or an API reranker
    .Build();

var hits = await rag.SearchAsync("termination clause", new SearchOptions { TopK = 5, Rerank = true });
```

### 9. Workspaces and persistence: `WithPersistence`, `GetWorkspaceManager`

Package `TechieRag`; namespaces `TechieRag`, `TechieRag.Services`, `TechieRag.Models`. Conversation threads and workspaces (a name, a system prompt, a model, pinned documents) are stored in SQLite or PostgreSQL in tables the library creates on first use (`TrThread`, `TrMessage`, `TrWorkspace`, `TrWorkspaceDocument`).

```csharp
// TechieRag.TechieRagBuilder
public TechieRagBuilder WithPersistence(StoreProvider provider, string connectionString, string defaultUserId = "default");
public enum StoreProvider { None, Sqlite, Postgres }

// TechieRag.ITechieRag - null when WithPersistence was not called
IConversationStore? GetConversationStore();
Services.WorkspaceManager? GetWorkspaceManager();

// TechieRag.Services.WorkspaceManager
public Task<Workspace> CreateWorkspaceAsync(string name, Action<Workspace>? configure = null, CancellationToken cancellationToken = default);
public Task<IReadOnlyList<Workspace>> ListWorkspacesAsync(CancellationToken cancellationToken = default);
public Task<Workspace?> GetWorkspaceAsync(string workspaceId, CancellationToken cancellationToken = default);
public Task UpdateWorkspaceAsync(Workspace workspace, CancellationToken cancellationToken = default);
public Task DeleteWorkspaceAsync(string workspaceId, CancellationToken cancellationToken = default);
public Task<string> IngestTextAsync(...);  public Task<string> IngestFileAsync(...);  public Task AddExistingDocumentAsync(...);
public IWorkspaceStore GetStore();
public event EventHandler<ContextTruncatedEventArgs>? ContextTruncated;
```

```csharp
var rag = new TechieRagBuilder()
    .UseEmbedded()
    .UseSqliteVec("Data Source=app.db")
    .UseOllamaLlm()
    .WithPersistence(StoreProvider.Sqlite, "Data Source=ws.db")
    .Build();
await rag.InitializeAsync();

var workspaces = rag.GetWorkspaceManager()!;
var contracts = await workspaces.CreateWorkspaceAsync("Contracts", w => w.SystemPrompt = "Answer from the contracts only.");
var all = await workspaces.ListWorkspacesAsync();
```

### 10. MCP tool servers and flows

Package `TechieRag`; namespaces `TechieRag.Mcp`, `TechieRag.Orchestration`. An MCP server's tools join the agent loop as one `IToolHandler`; a trust policy decides what a server may do. A flow is a persisted graph of agent, tool, condition, handoff and terminal nodes, serialised as JSON and run by `FlowRunner`; its refusals are `FlowMessage` codes with arguments, never English sentences, so the host can localise.

```csharp
// TechieRag.Mcp
public sealed class McpServerConfig
{
    public required string Name { get; init; }
    public required McpTransportKind Transport { get; init; }        // Stdio or Http
    public string? Command { get; init; }                            // Stdio
    public IReadOnlyList<string> Arguments { get; init; } = [];      // Stdio
    public IReadOnlyDictionary<string, string> EnvironmentVariables { get; init; }
    public string? WorkingDirectory { get; init; }
    public string? Endpoint { get; init; }                           // Http
    public IReadOnlyDictionary<string, string> Headers { get; init; }
    public int TimeoutSeconds { get; init; } = 60;
    public IReadOnlyList<string> AllowedTools { get; init; } = [];   // empty: every tool the server lists
}
public sealed class McpTrustPolicy { public static McpTrustPolicy Strict { get; } bool AllowLocalProcessLaunch; IReadOnlyList<string> AllowedCommandDirectories; bool AllowPlaintextHttp; int MaxToolResultCharacters = 100000; }
public static McpClient McpClient.Create(McpServerConfig config, McpTrustPolicy policy, ILoggerFactory? loggerFactory = null);
public static Task<McpToolHandler> McpToolHandler.CreateAsync(IEnumerable<McpClient> clients, McpTrustPolicy policy,
    ILogger<McpToolHandler>? logger = null, CancellationToken cancellationToken = default);   // McpToolHandler : IToolHandler, IAsyncDisposable
public static string McpToolHandler.QualifyToolName(string serverName, string toolName);

// TechieRag.Orchestration
public static FlowDefinition FlowSerializer.FromJson(string json);
public static string FlowSerializer.ToJson(FlowDefinition flow);
public static bool FlowSerializer.TryFromJson(string? json, out FlowDefinition? flow, out string? error);
public FlowAgent(string id, ILlmProvider llmProvider, IToolHandler? tools = null);
public InMemoryFlowAgentResolver(params FlowAgent[] agents);            // IFlowAgentResolver
public FlowRuntime(IFlowAgentResolver agents);
public FlowRunner(FlowDefinition flow, FlowRuntime runtime, ILogger<FlowRunner>? logger = null, int depth = 0);
public Task<FlowRunResult> RunAsync(string input, IReadOnlyDictionary<string, string>? variables = null,
    IProgress<AgentStep>? progress = null, CancellationToken cancellationToken = default);
```

```csharp
using TechieRag.Mcp;
using TechieRag.Orchestration;

// MCP: a local server over stdio (the policy must allow launching a process)
var policy = new McpTrustPolicy { AllowLocalProcessLaunch = true };
var server = McpClient.Create(new McpServerConfig
{
    Name = "filesystem",
    Transport = McpTransportKind.Stdio,
    Command = "npx",
    Arguments = ["-y", "@modelcontextprotocol/server-filesystem", "./docs"]
}, policy);
await using var mcpTools = await McpToolHandler.CreateAsync([server], policy);

var rag = new TechieRagBuilder()
    .UseEmbedded()
    .UseSqliteVec()
    .UseOllamaLlm()
    .WithToolHandler(mcpTools)          // the server's tools, named "<server>.<tool>", in every AskAsync agent loop
    .Build();

// Flows: a persisted graph, run with the agents it names
var flow = FlowSerializer.FromJson(await File.ReadAllTextAsync("triage.flow.json"));
var runtime = new FlowRuntime(new InMemoryFlowAgentResolver(new FlowAgent("triage", rag.GetLlmProvider()!, mcpTools)));
var outcome = await new FlowRunner(flow, runtime).RunAsync("A customer reports a login failure");
```

### 11. Telemetry: `TechieRag.Telemetry`

Package `TechieRag.Telemetry`; namespace `TechieRag.Telemetry`. The core records traces and metrics through one `ActivitySource` and one `Meter`, both named `TechieRag` (`techierag.llm.*`, `techierag.ingestion.*`, `techierag.search.*`; the activity `TechieRag.Search`), gated by `TechieRagTelemetry.Enabled` (`EnableTelemetry` in configuration). Nothing leaves the process until this package is installed and tracing or metrics is enabled; a non-local endpoint is refused unless `AllowRemoteEndpoint` is set.

```csharp
// TechieRag.Telemetry.TechieRagTelemetryServiceCollectionExtensions
public static IServiceCollection AddTechieRagTelemetry(this IServiceCollection services, Action<TechieRagTelemetryOptions>? configure = null);

public sealed class TechieRagTelemetryOptions
{
    public const string DefaultEndpoint = "http://localhost:4318";
    public bool EnableTracing { get; set; }                                            // off by default: nothing is exported
    public bool EnableMetrics { get; set; }
    public TechieRagTelemetrySink Sink { get; set; } = TechieRagTelemetrySink.Otlp;   // or TechieRagTelemetrySink.Console
    public Uri Endpoint { get; set; } = new(DefaultEndpoint);
    public bool AllowRemoteEndpoint { get; set; }
    public TimeSpan MetricExportInterval { get; set; } = TimeSpan.FromSeconds(15);
    public string ServiceName { get; set; } = "TechieRag";
}
```

```csharp
using TechieRag.Telemetry;

builder.Services.AddTechieRag(builder.Configuration.GetSection("TechieRag"));
builder.Services.AddTechieRagTelemetry(o =>
{
    o.EnableTracing = true;
    o.EnableMetrics = true;
    o.Endpoint = new Uri("http://localhost:4318");   // an OTLP collector; Sink = TechieRagTelemetrySink.Console prints instead
});
```

### 12. Configuration: `AddTechieRag(IConfiguration)` maps every field except keys

`AddTechieRag(IConfiguration)` and `AddTechieRag(TechieRagConfig)` go through one mapper, so every bound field reaches the builder: the embedding `Dimensions`, `ApiFormat`, `ApiPath` and `RequestDelayMs`, the whole `Prompt` section, `Rerank`, `Persistence`, `Resilience`, `UsageTracking`, `LlmFallback`, `EnableTelemetry` and `Llm.Connector`. Pass the `TechieRag` section, not the root configuration.

**Keys and dependencies are injected only through code.** A section holding any `ApiKey` (embedding, vector store, LLM, fallback LLM, reranker) or `Headers` value is refused with an `InvalidOperationException` naming the setting, never its value. Pass keys with the second overload, which maps the section and then runs your code:

```csharp
// TechieRag.DependencyInjection.ServiceCollectionExtensions
public static IServiceCollection AddTechieRag(this IServiceCollection services, IConfiguration configuration, Action<TechieRagBuilder> configure);

// TechieRag.TechieRagBuilder
public TechieRagBuilder WithApiKeys(string? llm = null, string? embedding = null, string? vectorStore = null, string? rerank = null, string? llmFallback = null);
public TechieRagBuilder WithLlmHeaders(IReadOnlyDictionary<string, string> headers);

builder.Services.AddTechieRag(
    builder.Configuration.GetSection("TechieRag"),
    rag => rag.WithApiKeys(llm: secrets.OpenAiKey, vectorStore: secrets.QdrantKey));
```

`Llm.Source` accepts two new values:
- `Local` - the in-process model from `TechieRag.Local`. Call `LocalLlm.Register()` once at startup, before the first `Build()`; then `"Llm": { "Source": "Local", "Model": "qwen2.5-0.5b-instruct" }` needs no endpoint and no key. `"Model": "local/qwen2.5-0.5b-instruct"` reaches it through `UseLlmForModel` as well.
- `Subscription` - a consumer subscription reached through the vendor's sign-in flow. **It cannot be configured from appsettings alone**: the library needs the sign-in callback only the host can provide (open the browser, show the code), so register it in code with `UseChatGptSubscriptionLlm` inside `AddTechieRag(Action<TechieRagBuilder>)`.

```csharp
// Program.cs
LocalLlm.Register();                                                              // only when appsettings says "Source": "Local"
builder.Services.AddTechieRag(builder.Configuration.GetSection("TechieRag"));

// A subscription needs the host's sign-in callback, so it is registered in code, not from appsettings alone
builder.Services.AddTechieRag(rag => rag
    .UseEmbedded()
    .UseSqliteVec()
    .UseChatGptSubscriptionLlm(async (prompt, ct) => await OpenSignInAsync(prompt.VerificationUri, prompt.UserCode, ct)));
```

---

## Phase-3 Additions (Sevak feedback, cluster A)

Every member below is additive: no existing call changes meaning except where a row says so (the per-app SQLite default and the tool-registry replacement).

### Workspaces: one pinned search, the workspace rerank rule, `IWorkspaceManager`

Package `TechieRag`; namespaces `TechieRag.Abstractions`, `TechieRag.Models`. Pinned documents are retrieved with ONE search filtered to the whole pinned set (`SearchOptions.DocumentFilters`, `IVectorStore.SearchDocumentsAsync`). **Rerank rule:** every workspace retrieval, pinned results included, follows `Workspace.RerankEnabled`; the library-wide `Rerank.Enabled` never overrides it inside a workspace. Services built on workspaces take `IWorkspaceManager`, which `WorkspaceManager` implements and `AddTechieRag` registers with `TryAdd`, so a test double needs no library client.

```csharp
// One search over a set of documents
var hits = await rag.SearchAsync("refund window", new SearchOptions { TopK = 10, DocumentFilters = ["doc-1", "doc-2"], Rerank = false });
var raw = await vectorStore.SearchDocumentsAsync(queryVector, 10, ["doc-1", "doc-2"]);

// A host service depends on the interface; a test passes a double
public sealed class WorkspaceTitles(IWorkspaceManager workspaces)
{
    public async Task<IReadOnlyList<string>> AllAsync() => (await workspaces.ListWorkspacesAsync()).Select(w => w.Name).ToList();
}
IWorkspaceManager manager = rag.GetWorkspaceManager()!;   // GetWorkspaceManager() keeps returning WorkspaceManager
```

### Connectors: partial runs, typed outcomes, public metadata builder, re-sync by key

Package `TechieRag`; namespace `TechieRag.Connectors`. A cancelled run throws `ConnectorRunCanceledException` (still an `OperationCanceledException`) whose `PartialResult` carries the sync state and per-item reasons gathered so far; a failing run carries the same on `ConnectorException.PartialResult`. Through `IngestConnectorAsync` both also carry `PartialIngestion`. The partial sync state keeps the previous `LastRunUtc`, so the next run resumes. Each `ConnectorItemFailure` has a typed `Outcome` (`ConnectorItemOutcome.Failed` or `ConnectorItemOutcome.Skipped`); byte sizes in reasons are invariant digits with no thousands separator. `ConnectorIngestionExtensions.BuildMetadata` and `ConnectorIngestionExtensions.ConnectorDocumentKey` are public, and `IngestConnectorAsync` ingests each item under its key, so a re-synced item replaces its earlier document.

```csharp
try
{
    var result = await rag.IngestConnectorAsync(connector, previousSync, options, ct);
    await SaveSyncAsync(result.Sync);
    var skipped = result.Skipped.Where(f => f.Outcome == ConnectorItemOutcome.Skipped);
}
catch (ConnectorRunCanceledException cancelled)
{
    await SaveSyncAsync(cancelled.PartialIngestion?.Sync ?? cancelled.PartialResult.Sync);   // resume next time
}
catch (ConnectorException failed) when (failed.PartialResult is not null)
{
    await SaveSyncAsync(failed.PartialResult.Sync);
}

var metadata = ConnectorIngestionExtensions.BuildMetadata(connector, item);
var key = ConnectorIngestionExtensions.ConnectorDocumentKey(connector, item);
```

### Text ingestion under a caller key: `IngestTextAsync(text, name, sourceKey, metadata)`

Package `TechieRag`. Ingesting again under the same key replaces the earlier document (same document id, workspace memberships kept); the key is stored as `DocumentMetadataKeys.SourceKey`. A null key behaves like the original overload.

```csharp
var id = await rag.IngestTextAsync(noteText, "Meeting notes", sourceKey: "notes/2026-10-06", metadata: null);
```

### Mail parsing notes: `ParsedMailMessage.Notes`

Package `TechieRag`; namespace `TechieRag.Connectors.Email`. A part nested deeper than `MimeParser.MaxNestingDepth`, or beyond `MimeParser.MaxAttachments`, is listed as a `MailParseNote` (`Code` from `MailParseCodes`, `PartName`, `Depth`) instead of vanishing. Existing callers are unaffected.

```csharp
var parsed = MimeParser.Parse(rawBytes);
foreach (var note in parsed.Notes.Where(n => n.Code == MailParseCodes.NestingTooDeep))
{
    logger.LogWarning("Skipped {Part} at depth {Depth}", note.PartName, note.Depth);
}
```

Mail synced through `EmailConnector` carries the same notes on the item, under `EmailConnector.ParseNotesMetadataKey` (`"MailParseNotes"`), as `code: part name (depth n)` entries joined by `"; "`. The key is absent when the whole message was read.

```csharp
var document = await emailConnector.FetchAsync(item, ct);
if (document.Item.Metadata?.TryGetValue(EmailConnector.ParseNotesMetadataKey, out var notes) == true)
{
    logger.LogWarning("Mail {Name} was not read in full: {Notes}", document.Item.Name, notes);
}
```

### Tools: registering a name again replaces it

`ToolRegistry.Register` with a name already registered (case-insensitive) replaces the definition as well as the handler, keeping its position, so the tool list sent to the model holds each name once.

```csharp
tools.Register("get_weather", "Gets the weather", schema, args => "sunny");
tools.Register("get_weather", "Gets the weather in Celsius", schema, args => "21 C");   // one get_weather, the new one
```

### Per-app SQLite database: `DataRoot`, `UseSqliteVec()`, `WithPersistence(StoreProvider.Sqlite)`

Package `TechieRag`; namespace `TechieRag.Models`. When an app names no database folder, an existing `techierag.db` in the folder the app runs from is used (a warning names the folder; the file is never moved); otherwise the database is `<per-user TechieRag folder>/data/<app name>/techierag.db`, beside `models/`. Order: `DataRoot.Set` in code, then the data folder beside the model root (so `ModelRoot.Set` or `TECHIERAG_MODEL_ROOT` moves it), then `<LocalApplicationData>/TechieRag/data`. No new environment variable. `DataRoot.DefaultDatabasePath` returns the location; `DataRoot.SetAppName` overrides the entry-assembly name. Applies to `UseSqliteVec()`, the `VectorStore.ConnectionString` default, `WithPersistence(StoreProvider.Sqlite)` / Persistence `Provider: Sqlite` with no connection string, and the parameterless `SqliteVecStore(dimensions)`, `SqliteConversationStore()` and `SqliteWorkspaceStore()`. A path the caller sets is used exactly as given.

```csharp
DataRoot.SetAppName("HelpDesk");                       // optional; defaults to the entry assembly name
var rag = new TechieRagBuilder()
    .UseEmbedded()
    .UseSqliteVec()                                    // no folder: per-app default
    .WithPersistence(StoreProvider.Sqlite)             // same per-app database
    .Build();
Console.WriteLine(DataRoot.DefaultDatabasePath);       // ...\TechieRag\data\HelpDesk\techierag.db
```

**1.1.3 change (Sevak TR-RAG-049).** 1.1.2's `WithPersistence(StoreProvider provider, string defaultUserId)` is removed: it captured every existing two-argument call `WithPersistence(provider, "Data Source=…")` and turned the connection string into a user id. There is one method, `WithPersistence(StoreProvider provider, string? connectionString = null, string defaultUserId = "default")`, so a second positional argument is always a connection string; `connectionString: null` means the per-app default (SQLite only). To name a user with the default database, name the argument. `VectorStoreConfig.IsConnectionStringSet` is public, so a host that resolves the unset default into its own data folder can tell "unset" from a value; the getter of an unset `ConnectionString` returns the absolute per-app path.

```csharp
builder.WithPersistence(StoreProvider.Sqlite, $"Data Source={path}");     // a connection string, as in 1.0.8
builder.WithPersistence(StoreProvider.Sqlite, defaultUserId: "alice");    // per-app default database, user alice
var unset = !config.VectorStore.IsConnectionStringSet;                     // true until a value is set
```

### Flows: host step names and model use

Package `TechieRag`; namespace `TechieRag.Orchestration`. `FlowNodeCatalog.CreateNode(kind, id, stepName)` names the node; a host should pass its own, localized name, because the default is the catalogue's English label. `FlowDefinition.UsesLanguageModel()` and `FlowDefinition.GetLanguageModelSteps()` say whether, and which, steps call a model (methods, so they are never persisted).

```csharp
var node = FlowNodeCatalog.CreateNode(FlowNodeKind.Agent, id: null, stepName: localizer["StepTriage"]);
if (flow.UsesLanguageModel())
{
    var modelSteps = flow.GetLanguageModelSteps().Select(n => n.DisplayName);
}
```

### Model listing and endpoints: `ListModelsAsync`, `CreateForModel(…, endpoint)`

Package `TechieRag`; namespace `TechieRag.Llm` (REQ-RAG-126 and REQ-RAG-127, Lekhak TR-RAG-004 and TR-RAG-005). `LlmProviderFactory.ListModelsAsync(route or connector, apiKey, endpoint?)` asks the service which models it serves: LM Studio `GET /v1/models`, Ollama `GET /api/tags` (names as `ollama/<name>` takes them), any OpenAI-compatible connector `GET {endpoint}/models` with the key as a bearer token, Anthropic and any Anthropic-compatible connector `GET {endpoint}/v1/models` with `x-api-key` (REQ-RAG-130). The ids come back distinct and sorted. A server that is down throws `HttpRequestException`, and one that refuses throws its `LlmHttpException` subtype with the service's message (REQ-RAG-134), never an empty list; so does a service without a model list (404). Gemini, subscription and in-process connectors throw `NotSupportedException`. `CreateForModel(modelName, apiKey, endpoint: url)` sends to another host, so a LAN LM Studio or Ollama needs no rebuilt route. `endpoint` must be an absolute http or https URL. Code compiled against the five-argument `CreateForModel` keeps working.

```csharp
var ids = await LlmProviderFactory.ListModelsAsync(LlmConnectorCatalog.Require("lmstudio"), null, "http://192.168.1.20:1234");
var llm = LlmProviderFactory.CreateForModel($"lmstudio/{ids[0]}", null, endpoint: "http://192.168.1.20:1234");
var groqIds = await LlmProviderFactory.ListModelsAsync(ModelRouter.Require("groq/llama-3.3-70b-versatile"), groqKey);
```

### Local model: will it run and fit, before the download

Package `TechieRag.Local`; namespace `TechieRag.Local` (REQ-RAG-125, Sevak TR-RAG-047). Nothing here touches the network. `LocalLlmProvider.IsRuntimeAvailable` is false where there is no local runtime (an Intel Mac, a browser), where `LoadAsync` would throw `PlatformNotSupportedException`. `LocalModel.EstimateRequiredMemoryBytes(int? contextSize = null)` returns the free memory the load needs (weights + context cache + 256 MB runtime), the same figure the load checks; null when the weight size is not known yet (a Hugging Face model before `GetTermsAsync`, a missing host folder). For a Hugging Face model the context cache is counted only once its `genai_config.json` is on disk, so the figure before download is a lower bound. `AvailableMemory.Read()` returns the free memory the library measures, or null (on macOS and Mac Catalyst: the free, speculative and inactive pages). `LoadAsync` now refuses a model that cannot fit with `LocalModelMemoryException` before the terms are asked and before the first byte, and checks again after the download. `LocalLlmOptions.DownloadProgress` (`IProgress<ModelDownloadProgress>?`) receives this provider's download alone, each report a copy. To fetch a model without loading it, call `LocalModel.DownloadAsync(options)`: it takes the same `TermsAccepted` / `ConfirmTermsAsync` and `DownloadProgress`, checks each file's SHA-256, and a later `LoadAsync` finds the model ready; `IsDownloaded()` and `GetPendingBytes()` answer from the disk alone (REQ-RAG-204, Kal TR-RAG-003). Loading a model whose files are already verified writes nothing into its folder: `.techierag-verified` is written only when a file had to be checked (REQ-RAG-205, Kal TR-RAG-005).

```csharp
using var provider = new LocalLlmProvider(new LocalLlmOptions
{
    Model = LocalModel.Phi3Mini4kInstruct,
    DownloadProgress = new Progress<ModelDownloadProgress>(p => bar.Value = p.OverallBytesProgressPercent)
});
var needed = provider.Model.EstimateRequiredMemoryBytes(provider.ContextSize);
var free = AvailableMemory.Read();
var canOffer = LocalLlmProvider.IsRuntimeAvailable && (needed is null || free is null || free >= needed);
```

### Local model lifetime: dispose while calls are inside

Package `TechieRag.Local`; namespace `TechieRag.Local` (REQ-RAG-129, Sevak TR-RAG-053). `LocalLlmProvider.Dispose()` may be called while calls are loading, queued or generating. It refuses new calls, cancels the ones inside, and returns without blocking. Each of those calls ends with `ObjectDisposedException` at its next step, before it touches the model again; a caller's own cancellation stays `OperationCanceledException`. The native model is freed when the last call has left, never under a running token (one token step, about 0.3 s on a CPU). `await provider.DisposeAsync()` does the same and completes once the memory is freed, so await it before loading the next model. Every call made after the dispose, `EstimateTokenCount` included, throws `ObjectDisposedException`. A stream a host stops reading is freed when its `await foreach` ends.

```csharp
await oldProvider.DisposeAsync();            // calls still inside end with ObjectDisposedException
var next = LocalLlm.Create("phi-3-mini-4k-instruct");
try { reply = await oldProvider.ChatAsync(messages); }
catch (ObjectDisposedException) { /* the model was unloaded or swapped: retry on `next` */ }
```

### Local model tool calling

Package `TechieRag.Local`; namespace `TechieRag.Local` (TR-RAG-052). The built-in catalogue models `LocalModel.Qwen25Instruct05B` and `LocalModel.Phi3Mini4kInstruct` now report `SupportsToolCalling == true`. `LocalLlmProvider` injects the tool definitions into the system prompt in the model's own format (Hermes-style `<tools>` / `<tool_call>` blocks for Qwen2.5, JSON-mode for Phi-3), parses the generated `<tool_call>` or JSON output into `LlmResponse.ToolCalls`, and formats tool results back into the conversation. `AgentLoopRunner` can therefore run tools on the in-process model with no network and no other program. Host-supplied folder models do not enable tool calling unless explicitly configured.

```csharp
var registry = new ToolRegistry();
registry.Register("get_weather", "Gets the weather for a city.",
    """{"type":"object","properties":{"city":{"type":"string"}}}""",
    arguments => "Sunny, 22 C");

using var local = new LocalLlmProvider(new LocalLlmOptions
{
    Model = LocalModel.Qwen25Instruct05B,
    TermsAccepted = true
});

var runner = new AgentLoopRunner(local, registry);
var answer = await runner.RunAsync([ChatMessage.User("What's the weather in Paris?")]);
```

### Local picture reading: `LocalModel.ReadsImages`, `Phi35VisionInstruct`, `IMultimodalLlmProvider`

Package `TechieRag.Local`; namespace `TechieRag.Local` (owner, 2026-11-05; REQ-RAG-145 to REQ-RAG-151). A picture is read on the user's own machine with the same `ChatImage`, `ChatContentPart` and `ChatMessage.UserWithImages` code a hosted provider takes, so an app's code is the same for local and hosted. The model only turns the picture into text; checking dates, overlaps and duplicates is the app's job.

- **Models.** `LocalModel.Phi35VisionInstruct` (`phi-3.5-vision-instruct`, Microsoft's processor build, about 3.2 GB, MIT) runs on a laptop's processor. `LocalModel.Phi4MultimodalInstruct` (`phi-4-multimodal-instruct`, about 5.1 GB) is a graphics-card build: `LocalModel.RequiresGpu` is true, and loading it throws `NotSupportedException` before its terms are asked and before any download, because this package ships the processor engine only. Neither runs on Android or iOS.
- **Which models read pictures.** `LocalModel.ReadsImages` is true for the two picture models and false for Qwen2.5 0.5B and Phi-3 mini. For `FromHuggingFace` and `FromFolder` models it is read from the model's own `genai_config.json` (a `model.vision` section), so for a Hugging Face model it is known after the download. `LocalLlmProvider` implements `IMultimodalLlmProvider`; `SupportsInput(ChatContentKind.Image)` (and `SupportsVision()`) gives the same answer as `Model.ReadsImages`.
- **Asking for pictures.** `LocalLlmOptions.ReadsImages = true` with no model named runs `Phi35VisionInstruct` on a desktop; on a phone, or with a text model named, creating the provider throws `NotSupportedException`.
- **A text model given a picture** throws `LocalModelInputNotSupportedException` (a `NotSupportedException`) naming the model, before it is loaded or run; `ModelId`, `ModelName`, `InputKind` and `Count` say what was refused. A picture is never dropped without notice.
- **Bytes only.** Give pictures with `ChatImage.FromBytes` or `FromBase64`. A `ChatImage.FromUrl` picture throws `NotSupportedException`: the local provider never fetches anything.
- **Context.** A picture's tokens depend on its size: a 1200 × 900 calendar page took 1,960 tokens with its prompt. The engine counts them once it has read the picture; a prompt that does not fit throws `LocalPromptTooLongException` with that count. Keep `ContextSize` at 3,072 or more for a page-sized picture (the default is 4,096).

```csharp
using var llm = new LocalLlmProvider(new LocalLlmOptions { ReadsImages = true, TermsAccepted = true });
var turn = ChatMessage.UserWithImages(
    "Write one line for each meeting, in the form HH:MM - title.",
    ChatImage.FromBytes(await File.ReadAllBytesAsync("calendar.png"), "image/png"));
var reply = await llm.ChatAsync([turn], new LlmCompletionOptions { MaxTokens = 200, Temperature = 0 });
// reply.Content: "09:00 - Weekly planning\n10:30 - Budget review with Priya\n…"; the app parses and checks it.
```

### Choosing a model for a piece of work: `ModelChooser`

Package `TechieRag`; namespace `TechieRag.Llm` (REQ-RAG-128, Chatur TR-RAG-006). `ModelRouter` turns a model name into a service; `ModelChooser` decides which name. `new ModelChooser(smallModel, options?)` takes any `ILlmProvider`; a cheap or local one is enough. `ChooseAsync(request, candidates)` takes the request text and `ModelCandidate { ModelId, Tier?, Notes?, Cost? }` items, the free-text fields written in the host's own words. It returns a `ModelChoice` with `Candidate`, `ModelId`, `Reason` (one sentence to show and log), `Source` (`ModelChoiceSource.SmallModel`, `OnlyCandidate` or `Fallback`) and the small model's `Usage`. One candidate is returned without a model call. Otherwise the small model gets one chat call at temperature 0 in JSON mode, with the request cut to `ModelChooserOptions.MaxRequestCharacters` (default 4000). The reply's id is matched ignoring case. An id without its `connector/` prefix matches when exactly one candidate ends with it. **The answer is always a candidate:** a reply that is not JSON, or names a model that was not offered, gives `ModelChooserOptions.FallbackModelId` (else the first candidate) with `Source = Fallback`. **A failure of the small model is thrown** (unreachable, refused, cancelled), never turned into a choice; catch it to use the host's own rule. `ModelChooserOptions.Guidance` adds the host's rule to the instructions. The interface `IModelChooser` lets a unit test pass a fixed choice.

```csharp
var chooser = new ModelChooser(
    LlmProviderFactory.CreateForModel("ollama/llama3.2", null),
    new ModelChooserOptions { Guidance = "Prefer free models unless the work needs deep reasoning." });
var choice = await chooser.ChooseAsync(userText,
[
    new ModelCandidate { ModelId = "ollama/llama3.2", Tier = "fast", Cost = "free, local", Notes = "short answers" },
    new ModelCandidate { ModelId = "anthropic/claude-sonnet-5-5", Tier = "deep", Cost = "paid", Notes = "code, long reasoning" },
]);
log.LogInformation("Routed to {Model} ({Source}): {Reason}", choice.ModelId, choice.Source, choice.Reason);
var llm = LlmProviderFactory.CreateForModel(choice.ModelId, keyFor(choice.ModelId));
```

### Any service by route, and Venice: `openai-compatible/`, `anthropic-compatible/`, `venice/`

Package `TechieRag`; namespace `TechieRag.Llm` (REQ-RAG-130, REQ-RAG-131, REQ-RAG-133; owner report of 2026-10-11 from Lekhak's provider page). Two generic connectors reach a service the catalog does not list, without a release. `openai-compatible/<model>` uses the OpenAI chat/completions format. `anthropic-compatible/<model>` uses the Anthropic Messages format through `AnthropicLlmProvider`. Both need the service's endpoint. Give it as the app's Base URL (`CreateForModel(…, endpoint: url)`, `UseLlmForModel(route, key, endpoint)`, `LlmConfig.Endpoint`) or on the route itself as `openai-compatible/glm-4.6@https://api.z.ai/api/paas/v4`. An endpoint written on the route wins over the app's. Only `@http://` or `@https://` starts an endpoint, so `claude-3@20240229` stays one model id. Without an endpoint, creating the provider (or building, or listing models) throws `InvalidOperationException`, and the message names both ways to give one. Both require an API key, and a call without one is refused before any request with `InvalidOperationException` (hosted services such as OpenRouter, Azure AI Foundry and the Gemini API all need one). A self-hosted server that ignores keys takes any placeholder, e.g. `"none"`. `AnthropicLlmProvider` now keeps the endpoint's path: it posts to `{endpoint}/v1/messages`, and to `{endpoint}/messages` when the endpoint already ends in `/v1`. Before this, `https://api.z.ai/api/anthropic` was sent to `https://api.z.ai/v1/messages`.

`venice/<model>` reaches `https://api.venice.ai/api/v1`. It has no default model, so `venice/` alone is refused. What Venice adds on its own (docs checked 2026-10-11):
- **System prompt (handled):** Venice adds its own system prompt next to yours unless `venice_parameters.include_venice_system_prompt` is false; its default is true. The `venice` connector sends false on every plain and streamed request (`LlmConnectorDescriptor.RequestBodyFields`). To keep Venice's prompt, use `openai-compatible/<model>@https://api.venice.ai/api/v1`, which sends no Venice field.
- **Tool calls (work):** function tools, `tool_choice` and parallel calls follow the OpenAI shape. Support is per model: Venice's `/models` gives `model_spec.capabilities.supportsFunctionCalling`. On 2026-10-11, 125 of the 130 text models had it, `zai-org-glm-5-1` among them. The five without it were `grok-4-20-multi-agent`, `hermes-3-llama-3.1-405b` and three `e2ee-…` models, so check `/models` before offering tools.
- **Streaming (works):** `stream` and `stream_options.include_usage` are honoured, so streamed token usage arrives as usual.
- **Not exposed as options:** web search, web citations, scraping, characters, `strip_thinking_response` and `disable_thinking`. Venice reads them from `venice_parameters` or from a suffix on the model id (`venice/zai-org-glm-5-1:enable_web_search=on`). The model id is sent unchanged, so the suffix form works. Whether a suffix can switch the system prompt back on, against the body field, is not documented and was not tested; use the `openai-compatible` route for that.
- **Model list:** `ListModelsAsync(ModelRouter.Require("venice/x"), key)` asks `GET /models`, which returns Venice's text models.

```csharp
var glm = LlmProviderFactory.CreateForModel("anthropic-compatible/glm-4.6", zaiKey, endpoint: "https://api.z.ai/api/anthropic");
var vllm = LlmProviderFactory.CreateForModel("openai-compatible/qwen3-32b@http://gpu-box:8000/v1", null);
var venice = LlmProviderFactory.CreateForModel("venice/zai-org-glm-5-1", veniceKey);   // Venice's own system prompt off
var veniceIds = await LlmProviderFactory.ListModelsAsync(ModelRouter.Require("venice/x"), veniceKey);
builder.UseLlmForModel("anthropic-compatible/glm-4.6", zaiKey, "https://api.z.ai/api/anthropic");
```

### Connector list for app screens: `LlmConnectorCatalog.Describe()`

Package `TechieRag`; namespace `TechieRag.Llm` (REQ-RAG-132). `LlmConnectorCatalog.Describe()` returns one `LlmConnectorInfo` per connector an app can offer, in catalog order. Each row has `Name`, `DisplayName`, `RequiresApiKey`, `RequiresEndpoint` (show a Base URL field), `RequiresSignIn` (a subscription, no key), `IsLocal` (Ollama, LM Studio, the in-process model), `DefaultEndpoint` (null for the generic routes and the in-process model) and `ExampleRoute`. Every example route resolves through `ModelRouter` to its own connector, e.g. `venice/zai-org-glm-5-1`, `openrouter/anthropic/claude-sonnet-4.5` or `openai-compatible/glm-4.6@https://api.z.ai/api/paas/v4`. Subscription vendors that forbid sign-in are left out. A provider page builds its hint from this list instead of a hard-coded one.

```csharp
foreach (var c in LlmConnectorCatalog.Describe())
{
    hints.Add($"{c.DisplayName}: {c.ExampleRoute}{(c.RequiresApiKey ? " (key)" : "")}{(c.RequiresEndpoint ? " (Base URL)" : "")}");
}
```

### Why a call failed: `LlmHttpException`

Package `TechieRag`; namespace `TechieRag.Models` (REQ-RAG-134, Lekhak TR-RAG-007). When a service answers a chat, a stream, `ListModelsAsync` or an OpenAI-compatible speech call with a non-success status, the library throws `LlmHttpException`. It is an `HttpRequestException`, so existing `catch (HttpRequestException)` blocks still work. It has three things:
- `StatusCode`: the HTTP status.
- `ResponseBody`: what the service sent, cut to `LlmHttpException.MaxBodyLength` (4000) characters, or null.
- `ProviderMessage`: the service's own explanation, read from `error.message`, `error` as text (Ollama, LM Studio), `message` or `detail`, or null.

`Message` starts with the same status line as before (`Response status code does not indicate success: 404 (Not Found).`) and then adds ` Provider message: …`. A plain-text body is added as ` Response body: …` instead. An HTML error page adds nothing. The added text is cut to 500 characters. A stream throws before its first event. `LlmRateLimitException` (429, or 503 with `Retry-After`) now derives from `LlmHttpException`, so it carries the same three things as well as `RetryAfter`. Reranker and embedding calls are not covered yet; they still throw the plain `HttpRequestException`.

```csharp
try
{
    await llm.ChatAsync([ChatMessage.User("Say OK.")], new LlmCompletionOptions { MaxTokens = 5 });
    status.Text = "Connected.";
}
catch (LlmHttpException ex)
{
    // ex.StatusCode == HttpStatusCode.NotFound, ex.ProviderMessage == "Specified model not found: wrong-model"
    status.Text = $"{(int?)ex.StatusCode}: {ex.ProviderMessage ?? ex.Message}";
}
```

### Consumption monitoring and budgets

Package `TechieRag`; namespaces `TechieRag.Models`, `TechieRag.Services` (Lekhak TR-RAG-008 / TR-RAG-009 / TR-RAG-010). Every provider now reports its own prompt/completion/reasoning token counts, the route, and a caller tag on every call, streamed or not.

- `TokenUsage` carries `ReasoningTokens`, `IsEstimated`, `Route` and `CallerTag`.
- `TokenUsageSummary` carries `TotalReasoningTokens` and `TotalCompletionTokens`.
- `LlmCompletionOptions.CallerTag` names the agent or component making the call; it is copied into usage and the `OnCompletionCompleted` event but is never sent to the provider.
- `LlmCompletionOptions.RequestTimeout` overrides the provider's default timeout for one call.
- `LlmConfig.RequestTimeout` and `LlmFallback.RequestTimeout` set the default timeout from configuration or the builder.

```csharp
var tracker = new TokenUsageTracker();
tracker.SetBudget(new UsageBudget { MaxTotalTokens = 1_000_000, BlockOnExceeded = true });

var llm = new BudgetEnforcingLlmProvider(
    LlmProviderFactory.CreateForModel("venice/qwen-3-6-plus", key),
    tracker);

llm.OnCompletionCompleted += (_, args) =>
    Console.WriteLine($"{args.Route} {args.CallerTag}: {args.InputTokens}+{args.OutputTokens} (reasoning {args.ReasoningTokens})");

var reply = await llm.ChatAsync(messages, new LlmCompletionOptions
{
    CallerTag = "story-writer",
    MaxReasoningTokens = 500,
    RequestTimeout = TimeSpan.FromMinutes(5)
});
```

### Reasoning controls

Package `TechieRag`; namespace `TechieRag.Models` (Lekhak TR-RAG-009). `LlmCompletionOptions` exposes provider-neutral reasoning controls that each connector maps to its own wire fields.

- `DisableReasoning = true`: Venice sends `venice_parameters.disable_thinking` and `strip_thinking_response`; OpenAI-style services send `reasoning_effort: low`; Gemini sends `thinkingBudget: 0`; Ollama sends `think: false`; Anthropic and the ChatGPT subscription ask for no thinking.
- `MaxReasoningTokens`: Venice sends `venice_parameters.max_thinking_tokens`; OpenAI-style services send `max_reasoning_tokens`; Anthropic turns on extended thinking with that `budget_tokens` (at least 1024, and `max_tokens` is raised above it); Gemini sends `thinkingConfig` with that `thinkingBudget` and `includeThoughts: true`; Ollama sends `think: true`; the ChatGPT subscription asks for a reasoning summary.
- `ReasoningEffort`: standard values `low`, `medium`, `high`; mapped to `reasoning_effort` on OpenAI-style providers and to `reasoning.effort` on the ChatGPT subscription. Without a budget, Anthropic and Gemini turn it into one (low 1024; medium 4096 on Anthropic, 8192 on Gemini; high 16384 on Anthropic, 24576 on Gemini), and Ollama sends `think: true`.
- **Anthropic with thinking on** leaves out `temperature` and `top_p`, because the service refuses them while it thinks.

```csharp
var reply = await llm.ChatAsync(messages, new LlmCompletionOptions
{
    DisableReasoning = true,
    MaxReasoningTokens = 250
});
```

### Thinking text from reasoning models

Package `TechieRag`; namespaces `TechieRag.Models`, `TechieRag.Llm` (Chatur TR-RAG-008 and TR-RAG-009; REQ-RAG-137 to REQ-RAG-144). A reasoning model's thinking is kept out of the answer and handed to the host on its own, so a screen can show it, fold it away or ignore it.

- **Streaming.** `ChatStreamEventsAsync` yields `LlmStreamEventKind.Thinking` events, with the fragment in `Text`. They normally all come before the first `TextDelta`. `ChatStreamAsync` and `ToTextStreamAsync` return the answer only; thinking never reaches them.
- **Whole replies.** `ChatAsync` returns the thinking in `LlmResponse.Thinking` (null when there was none) and the answer alone in `Content`. `ToChatMessage()` leaves the thinking text out, so it is not sent back to the model on the next turn.
- **Rules every built-in provider keeps.** Thinking never appears in the answer text. A call with no thinking yields no `Thinking` event and a null `LlmResponse.Thinking`. The event order is unchanged: `Thinking` and `TextDelta` events, then `ToolCall` events, then exactly one `Completed`, last.
- **Token count.** The `Completed` event's `Usage.ReasoningTokens` (and `LlmResponse.Usage.ReasoningTokens`) is the count the service reported, inside `OutputTokens`; it is never estimated, and it stays 0 where the service reports none.
- **A leading `<think>` block.** Some models write their reasoning into the answer text as `<think>…</think>`. Where noted below it is split out, even when the tags arrive cut across chunks. Only a block at the very start counts, after optional white space; a `<think>` later in the answer is the model's own text and is kept. A block the model never closed (the token limit hit mid-thought) is all thinking.
- **Asking for thinking.** Anthropic, Gemini, Ollama and the ChatGPT subscription only return thinking when the call sets `MaxReasoningTokens` or `ReasoningEffort` (see Reasoning controls); the OpenAI-style services and the local model send what the model produces.

| Provider | Sends thinking | From | Reasoning token count |
|---|---|---|---|
| `OpenAICompatible` and every connector and route on it, `LmStudio`, `AzureAIFoundry` | Yes | `reasoning_content` (DeepSeek, Kimi, OpenCode Go) or `reasoning` (OpenRouter) field; a leading `<think>` block (minimax-m3, DeepSeek-R1 and Qwen builds) | `completion_tokens_details.reasoning_tokens` |
| `Anthropic` and `anthropic-compatible/` routes | Yes, when asked | `thinking` content blocks (`thinking_delta` while streaming) | No: the service counts thinking inside `output_tokens` without a separate figure, so it is 0 |
| `GoogleGemini` | Yes, when asked | parts marked `thought: true` | `thoughtsTokenCount` (added to `OutputTokens`) |
| `Ollama` | Yes | the `thinking` field of `/api/chat` (`think: true`); a leading `<think>` block when the model writes one | No: Ollama reports none |
| `TechieRag.Local` (`LocalLlmProvider`) | Yes | a leading `<think>` block (Qwen3, DeepSeek-R1 builds) | Counted with the model's own tokenizer |
| ChatGPT subscription (`ChatGptSubscriptionLlmProvider`) | A summary, when asked | `response.reasoning_summary_text.delta`; parts joined by a blank line | `output_tokens_details.reasoning_tokens` |
| A custom provider on the default `ChatStreamEventsAsync` | Only what its `ChatAsync` puts in `LlmResponse.Thinking`, sent first | | What it reports |

**What cannot be shown.** The ChatGPT subscription never returns its raw reasoning, only the summary. Anthropic `redacted_thinking` blocks carry encrypted data and no text. Neither is ever put in `Thinking`. A model that does not reason sends nothing, on every provider.

**Anthropic tool turns keep their thinking.** With thinking on, Anthropic refuses a tool-use turn whose earlier assistant message lost its signed thinking blocks. They travel in `ChatMessage.ProviderState`, an opaque string that `LlmResponse.ProviderState`, the `Completed` event's `ProviderState` and `ToChatMessage()` carry. The provider sends them back first and unchanged. Keep `ProviderState` when you store or rebuild the conversation; other providers ignore it. `AgentLoopRunner` keeps it on its own. Through `TechieRag.Agents` it rides a `TextReasoningContent` with empty text and the state in `ProtectedData`.

- **Agent Framework.** `LlmProviderChatClient` maps a `Thinking` event, and a whole reply's `LlmResponse.Thinking`, to `TextReasoningContent`.

```csharp
var thinking = new StringBuilder();
var answer = new StringBuilder();
await foreach (var e in llm.ChatStreamEventsAsync(messages))
{
    switch (e.Kind)
    {
        case LlmStreamEventKind.Thinking: thinking.Append(e.Text); break;   // show greyed, or fold away
        case LlmStreamEventKind.TextDelta: answer.Append(e.Text); break;
        case LlmStreamEventKind.Completed: Console.WriteLine($"reasoning tokens: {e.Usage!.ReasoningTokens}"); break;
    }
}
```

A `switch` over `LlmStreamEventKind` that treated every other value as `Completed` (a `default:` branch) must now name `Completed` itself, or it will read a `Thinking` event as the end of the stream.

### Per-call and per-provider request timeout

Package `TechieRag`; namespaces `TechieRag.Models`, `TechieRag.Llm` (Lekhak TR-RAG-010). The old fixed 120-second provider timeout is gone. The effective timeout is, in order:

1. `LlmCompletionOptions.RequestTimeout` on the call.
2. `LlmConfig.RequestTimeout` on the provider's configuration.
3. The default 120 seconds.

The caller's own cancellation token is always honoured and wins if it cancels sooner.

```csharp
// Per-call
await llm.ChatAsync(messages, new LlmCompletionOptions { RequestTimeout = TimeSpan.FromMinutes(5) });

// Per-provider from configuration
var section = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
{
    ["Llm:RequestTimeout"] = "00:05:00"
}).Build();
services.AddTechieRag(section);
```

### Codex agent

The TechieRag NuGet package now deploys a native Codex custom agent to `.codex/agents/techierag.toml` on every consumer build (TechieFlow TR-RAG-003). The agent reads `.techierag/TechieRag-AI-Reference.md` and the consumer's `AGENTS.md`, and contains no Claude or OpenCode-specific ritual. Build once after installing the package to make the specialist discoverable.

```csharp
// The agent is deployed automatically by the TechieRag NuGet target on every build.
// Verify it is present after building:
var agentPath = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
    ".codex", "agents", "techierag.toml");
Console.WriteLine(File.Exists(agentPath) ? "techierag agent ready" : "build to deploy");
```

### One PostgreSQL database for everything (REQ-RAG-152)

`UsePostgres(connectionString)` is `UsePgVector(connectionString)` plus `WithPersistence(StoreProvider.Postgres, connectionString)`. One call puts the vectors (`Documents`, `Chunks`), the conversations (`TrThread`, `TrMessage`) and the workspaces (`TrWorkspace`, `TrWorkspaceDocument`) in one database. The server needs pgvector. Proven on PostgreSQL 18 + pgvector in CI.

```csharp
var rag = new TechieRagBuilder()
    .UsePostgres("Host=db;Database=app;Username=app;Password=...", defaultUserId: userId)
    .UseEmbedding(EmbeddingSource.Ollama)
    .Build();
await rag.InitializeAsync();
var threads = rag.GetConversationStore();      // PostgresConversationStore
var workspaces = rag.GetWorkspaceManager();     // over PostgresWorkspaceStore
```

### Host data skill (REQ-RAG-153) and change records with Undo (REQ-RAG-154)

Namespace `TechieRag.Agentic.HostData`. A host registers its own entities. The agent gets ONE tool set for all of them: `host_data_list`, `host_data_read`, `host_data_create`, `host_data_update` and `host_data_delete`, each taking an `entity` argument. `HostDataSkill` is an `IToolHandler`: pass it to `AgentLoopRunner`, combine it with other tools in `CompositeToolHandler`, wrap it in `GuardedToolHandler`, or hand it to a `TechieRag.Agents` agent.

```csharp
var task = new HostEntity("task", "A to-do item of the user.",
[
    new HostEntityField("title", HostFieldType.Text, "What to do.", Required: true),
    new HostEntityField("due", HostFieldType.DateTime, "When it is due, local time."),
    new HostEntityField("priority", HostFieldType.Choice, "How important it is.") { Choices = ["low", "normal", "high"] }
])
{
    List   = (query, ct) => repo.FindAsync(query.Text, query.Limit, ct),     // IReadOnlyList<HostEntityRecord>
    Read   = (id, ct) => repo.ReadAsync(id, ct),                             // HostEntityRecord? (null = not found)
    Create = (values, ct) => repo.CreateAsync(values, ct),                   // values: IReadOnlyDictionary<string, JsonElement>
    Update = (id, values, ct) => repo.UpdateAsync(id, values, ct),           // only the named fields change
    Delete = (id, ct) => repo.DeleteAsync(id, ct)
};

var skill = new HostDataSkill(new HostDataSkillOptions
{
    OnChangeAsync = (change, ct) => changeLog.SaveAsync(change, ct)          // awaited before the model sees the result
}).Register(task);

skill.BeginTurn(turnId);                                                     // each change carries this turn id
var answer = await new AgentLoopRunner(llm, skill).RunAsync(messages);
foreach (HostDataChange change in skill.TurnChanges) { /* show a card with Undo */ }

HostDataChange reversal = await skill.UndoAsync(change);                     // through the host's own handlers
```

Rules:
- A null handler is an operation the entity does not offer. A tool appears only when some entity offers it, and its `entity` enum names only those entities. An entity that offers update or delete must offer read, because the skill reads the "before" state first; `Register` refuses one that does not.
- The model's `fields` are checked before any handler runs: the name must be known, the value must have the right type (`Date` is `yyyy-MM-dd`, `DateTime` is ISO 8601), a choice must be in `Choices`, and a create must name every required field. A mismatch goes back to the model as a failed `ToolResult` it can correct. `ToolResult.Message.Code` is one of `HostDataMessageCodes` for the trace. A handler that throws becomes `HostDataHandlerFailed`; the model is told, and the turn goes on.
- `HostDataChange`: `ChangeId`, `Entity`, `EntityId`, `Kind` (`Created`/`Updated`/`Deleted`), `Before`, `After` (`HostEntityRecord`: `Id` + `Values`), `TurnId`, `ToolCallId`, `UndoOf`, `At`. It is plain data: store it as JSON and undo it later.
- `UndoAsync`: Created → the delete handler; Updated → the update handler with `Before.Values`; Deleted → the create handler with `Before.Values` (the host may give a new id). It returns the reversal as a new change with `UndoOf` set, and raises it like any change. It throws `HostDataException` (`Code` `HostDataCannotUndo` or `HostDataUnknownEntity`) when the entity lacks the handler.
- The delete tool has `RequiresConfirmation = true` by default (`HostDataSkillOptions.DeleteRequiresConfirmation`).
- Each entity is described ONCE (REQ-RAG-160, Sevak TR-RAG-061): its description, its fields and, when it offers only some operations, `Can: list, read.` are written in the first tool's description (`host_data_list` when any entity offers list); the other four say "The entities and their fields are listed on host_data_list." Fifteen entities with 2 to 9 fields are about 7,100 characters of tool definitions, and a 4,096-token local model (Qwen 2.5 0.5B) has room for them. Before 1.1.10 every tool repeated every entity.
- Offer only the entities a turn needs, so a small model's prompt stays short: `skill.BeginTurn(turnId, ["task", "project"])` or `skill.OfferEntities(["task", "project"])`; `OfferEntities(null)` offers all again. Read `ToolDefinitions` after the call: the tools and their `entity` enums then name only those entities, and a call naming another is refused with `HostDataEntityNotOffered`. `OfferedEntities` lists them. A name that is not registered throws `ArgumentException`. `UndoAsync` still reaches every registered entity.

```csharp
skill.BeginTurn(turnId, router.EntitiesFor(userText));   // e.g. ["task", "project"] for "move my bank task to Friday"
var answer = await new AgentLoopRunner(localLlm, skill).RunAsync(messages);
```

### One option set for every provider (REQ-RAG-158) and tool requests written as text (REQ-RAG-159)

**Sampling options on Claude models (REQ-RAG-158, Sevak TR-RAG-063).** Claude Fable and Mythos, Claude Opus 4.7 and later, and every Claude model of generation 5 (`claude-sonnet-5-5`, `claude-opus-5-5`, `claude-haiku-5-5`, …) answer `temperature`, `top_p` or `top_k` with HTTP 400 ("temperature is deprecated for this model"). `AnthropicLlmProvider` leaves `Temperature` and `TopP` out of the request for those models and still sends them to Claude Opus 4.6, Sonnet 4.6, Haiku 4.5, older models and non-Claude models behind an Anthropic-compatible endpoint. A model the rule does not know that refuses one anyway gets the call sent again once without them, and is remembered for the rest of the process. So a host passes one `LlmCompletionOptions` to every provider:

```csharp
var claude = new AnthropicLlmProvider(apiKey, "claude-sonnet-5-5");
var reply = await claude.ChatAsync(messages, new LlmCompletionOptions { Temperature = 0.3f });   // temperature not sent; no 400
```

**Tool requests a model writes as text (REQ-RAG-159, Sevak TR-RAG-062).** Small local models (Phi-3 mini, Qwen 2.5 0.5B) often write the tool request in the answer instead of as a structured call. `AgentLoopRunner` (`RunAsync` and `RunStreamAsync`) reads three forms when they name one of the loop's tools: a bare JSON object `{"name": "rag-search", "arguments": {"query": "…"}}`, the same in a code fence, and `<tool_call>…</tool_call>` tags (several per turn). `{"tool_calls": [...]}`, an array, the OpenAI `{"function": {...}}` shape, `parameters` for `arguments` and arguments written as a JSON string are read too. The request runs through the loop's own `IToolHandler` (so `GuardedToolHandler`, the egress gate and every guardrail apply) and counts against `maxIterations`, exactly as a structured call; its result is fed back and the request text is never the final answer. JSON naming no offered tool stays the answer. While streaming, text that starts like a request (`{`, `[`, a fence or `<tool_call>`) is held back until the turn ends, then either run as a call or sent as one text delta.

```csharp
var answer = await new AgentLoopRunner(new LocalLlmProvider(LocalModel.Phi3Mini4kInstruct), tools).RunAsync(messages);
// The model wrote {"name": "rag-search", ...}; the loop ran rag-search and answer.Content is the model's next reply.
```

### PostgreSQL search returns every chunk (REQ-RAG-161)

**Sevak TR-RAG-060.** Before 1.1.10 `PgVectorStore.InitializeAsync` built an IVFFlat index on the empty `Chunks` table. IVFFlat trains its lists from the rows present when it is built, so with `ivfflat.probes = 1` a search over N chunks returned some, one or none of them. From 1.1.10:

- The index is HNSW (`CREATE INDEX IdxChunksEmbedding ON Chunks USING hnsw (Embedding vector_cosine_ops)`), which needs no training. On start-up an existing IVFFlat `IdxChunksEmbedding` is dropped and rebuilt as HNSW, with a logged warning.
- Each search runs in its own transaction with `SET LOCAL hnsw.ef_search = topK` (at least 40, at most 1,000) and, on pgvector 0.8.0 or later, `SET LOCAL hnsw.iterative_scan = strict_order`, so a search with topK of N or more returns all N in cosine order, with or without a document filter.
- On pgvector before 0.8.0 a filtered search, or one for more than 1,000 results, is answered by an exact scan. When HNSW cannot be built (pgvector before 0.5.0, or a vector wider than 2,000 dimensions) the store has no vector index and every search is exact.

A host that set `Options=-c ivfflat.probes=…` on its connection string can remove it; it does no harm if kept.

```csharp
var rag = new TechieRagBuilder().UseEmbedded().UsePostgres(connectionString).Build();
await rag.InitializeAsync();                       // an older IVFFlat index is replaced by HNSW here, once
await rag.IngestTextAsync("The ledger closes on Friday.", "ledger.txt");
await rag.IngestTextAsync("The van is serviced in March.", "van.txt");
var results = await rag.SearchAsync("When is the van serviced?", topK: 2);   // both chunks, every time
```

### Token usage by day and by month (REQ-RAG-162)

**Sevak TR-RAG-059.** `ITokenTracker` kept the session only. From 1.1.10 every usage can also go to a durable `ITokenUsageLog`, and the tracker answers ranges:

```csharp
var rag = new TechieRagBuilder()
    .UseSqliteVec()
    .WithPersistence(StoreProvider.Sqlite)          // also keeps usage in TrTokenUsage (UsageTracking.PersistUsage, default true)
    .Build();

var tracker = rag.GetTokenTracker();
var today = DateOnly.FromDateTime(DateTime.Now);
var india = TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
var spentToday = tracker.GetUsageByDay(today, today, india)[today].TotalEstimatedCostUsd;
var spentThisMonth = tracker.GetUsageByMonth(today, today, india)[new DateOnly(today.Year, today.Month, 1)].TotalEstimatedCostUsd;
var lastHour = tracker.GetUsageBetween(DateTime.UtcNow.AddHours(-1), DateTime.UtcNow);
```

- `GetUsageBetween(fromUtc, toUtc)`: half-open UTC range. `GetUsageByDay(firstDay, lastDay, timeZone)` and `GetUsageByMonth(firstDay, lastDay, timeZone)`: one entry per day (or per month, keyed by its first day), empty ones at zero; `timeZone` null means this machine's.
- With a log the ranges include usage from before a restart; without one, only this session's.
- Built-in logs: `SqliteTokenUsageLog(connectionString)`, `PostgresTokenUsageLog(connectionString)` (table `TrTokenUsage`, created on first use). Any other: implement `ITokenUsageLog` (`Append`, `Read`) and pass it with `WithTokenUsageLog(log)`. Writes are synchronous on purpose, so a UI thread never waits on an asynchronous write.
- A log write that fails raises `TokenUsageTracker.OnUsageLogFailed`; the model call is not failed and the usage still counts in the session.
- A custom `ITokenTracker` gets the three methods as default members that throw `NotSupportedException`.

### Embedded model: downloaded flag and folder (REQ-RAG-163)

**AstroLyfe TR-RAG-001.** `EmbeddedEmbeddingProvider.IsModelDownloaded()` said false, and `GetModelDirectory()` named an empty folder, while the model ran from another folder. From 1.1.10 both answer for the folder the model runs from:

- `IsModelDownloaded()` is true when the default model is complete under the model root, complete in an older version's folder next to the assembly, or loaded by a provider in this process from any folder (including `new EmbeddedEmbeddingProvider(folder)`), as long as that folder still holds the model file.
- `GetModelDirectory()` returns the folder a provider loaded the model from, else the folder one would load it from now. The folder a download writes to is `EmbeddedModel.GetModelDirectory()`; `EmbeddedModel.GetLoadDirectory()` is the per-model form of the new rule.
- New on the provider: `ModelDirectory` (the folder this provider loaded from, null before) and `IsLoaded`.

```csharp
using var embedder = new EmbeddedEmbeddingProvider("/srv/models/bge-m3");
await embedder.EmbedAsync("warm-up");
var health = new { Downloaded = EmbeddedEmbeddingProvider.IsModelDownloaded(), Folder = embedder.ModelDirectory }; // true, /srv/models/bge-m3
```

### Claude prices and "price not known" (REQ-RAG-164)

**Sevak TR-RAG-064.** The built-in price table had no current Claude model, and a model it did not know cost $0, so a host's spend read $0.00 and a cost budget never warned. From 1.1.10 the table carries Anthropic's list prices per million input and output tokens, read on 2026-11-13 from https://platform.claude.com/docs/en/about-claude/pricing:

| Model id | Input | Output |
|---|---|---|
| `claude-fable-5-2`, `claude-mythos-5-2` | $8 | $40 |
| `claude-fable-5-1`, `claude-mythos-5-1`, `claude-fable-5`, `claude-mythos-5` | $10 | $50 |
| `claude-opus-5-5` | $4 | $20 |
| `claude-opus-5`, `claude-opus-4-8`, `claude-opus-4-7`, `claude-opus-4-6`, `claude-opus-4-5` | $5 | $25 |
| `claude-opus-4-1`, `claude-opus-4` (retired except on Bedrock and Google Cloud) | $15 | $75 |
| `claude-sonnet-5-5`, `claude-sonnet-5` | $2 | $10 |
| `claude-sonnet-4-6`, `claude-sonnet-4-5`, `claude-sonnet-4` | $3 | $15 |
| `claude-haiku-5-5` (prompt up to 100,000 tokens / above) | $0.10 / $0.50 | $0.50 / $2.50 |
| `claude-haiku-4-5` | $1 | $5 |

- A key prices the plain id, a dated id (`claude-opus-4-5-20251101`), a Vertex id (`claude-haiku-4-5@20251001`) and a Bedrock id (`us.anthropic.claude-sonnet-4-5-20250929-v1:0`). It never prices another version: `claude-opus-5` does not price `claude-opus-5-7`, which stays "price not known" until it is added. The longest fitting key wins.
- Claude Haiku 5.5's prompt length counts input, cache read and cache write tokens. Cache reads and writes themselves are not priced by the table.
- **Telling "price not known" from $0:** `TokenUsage.IsPriceKnown` is false (a known price that came to $0 stays true); `TokenUsageSummary.UnpricedOperationCount`, `UnpricedTokens` and `UnpricedModels` count them apart from `TotalEstimatedCostUsd`, and `IsCostComplete` is false; `BudgetStatus.IsCostIncomplete` is true; `TokenUsageTracker.OnPriceNotKnown` fires for each one; `TryGetPricing(model, out pricing)` asks before a call. The usage log keeps the mark.
- **The call's own usage:** `LlmResponse.Usage` and a stream's completed usage carry the price too, with tracking on including your configured prices. `LlmCompletionEventArgs.Usage` is that same record; a custom provider should set it so a configured price reaches its response.
- **Default when nobody priced a usage:** a `TokenUsage` with tokens and no cost reads `IsPriceKnown = false`, a host-built one included, and so do calls on models with no price (Ollama, LM Studio, `LocalLlmProvider`, ChatGPT subscription models missing from the table). Give a free model a price of 0 (`WithModelPricing(model, 0, 0)`) to have it read as $0. A cost above 0 written onto a usage is a known price and a tracker keeps it.
- **Structured output on an OpenAI-compatible service:** `LlmCompletionOptions.JsonSchema` is sent as `response_format: json_schema`, and one that is not valid JSON throws `ArgumentException` before anything is sent; a `response_format` in the connector's `RequestBodyFields` is never overwritten; `CompleteAsync<T>` falls back to a schema built from `T` when the service refuses `json_object` (LM Studio does), remembered per model.

```csharp
var tracker = (TokenUsageTracker)rag.GetTokenTracker();
tracker.OnPriceNotKnown += (_, usage) => logger.LogWarning("No price for {Model}; add it with SetModelPricing", usage.ModelName);
var today = tracker.GetUsageByDay(day, day)[day];
var label = today.IsCostComplete
    ? $"${today.TotalEstimatedCostUsd:F2} today"
    : $"${today.TotalEstimatedCostUsd:F2} today + {today.UnpricedTokens:N0} tokens with no price";
tracker.SetModelPricing("claude-opus-5-7", 4m, 20m);   // a model the table does not know yet
```

### Image generation (REQ-RAG-155)

Namespaces: the providers and `ImageGenerationProviderFactory` are in `TechieRag.ImageGeneration`, the interface in `TechieRag.Abstractions`, and `ImageSize`, `GeneratedImage`, `ImageGenerationOptions` and `ImageGenerationUsage` in `TechieRag.Models`. `IImageGenerationProvider.GenerateImageAsync(prompt, ImageSize size, ImageGenerationOptions? options)` returns `GeneratedImage(Bytes, MediaType, Size, Usage)`. `MediaType` and `Size` are read from the image bytes, so you can see when a service sent something other than what you asked for. Routes work like chat routes:

```csharp
var images = ImageGenerationProviderFactory.CreateForModel("openai/gpt-image-1", apiKey);   // also "gemini/...", "venice/..."
GeneratedImage image = await images.GenerateImageAsync("a lighthouse at dawn", ImageSize.Square1024);
await File.WriteAllBytesAsync("hero.png", image.Bytes);   // image.Usage.TotalTokens, image.Usage.Images
```

| Connector | Default model | Sizes | Usage |
|---|---|---|---|
| `openai` | `gpt-image-1` (PNG, `output_format`) | 1024x1024, 1536x1024, 1024x1536 (DALL·E 3/2 have their own lists) | input, output and total tokens |
| `gemini` | `gemini-2.5-flash-image` (`generateContent`, image output) | by aspect ratio 1:1, 2:3, 3:2, 3:4, 4:3, 4:5, 5:4, 9:16, 16:9, 21:9; tier 1K/2K/4K from the long side; 1024x1024 exact | `usageMetadata` tokens |
| `venice` | `venice-sd35` (PNG, width and height) | any up to 1280 a side | image count only (Venice reports no tokens) |
| `openai-compatible` | none: name it, `openai-compatible/<model>` (REQ-RAG-156) | the service's; GPT Image and DALL·E names get OpenAI's lists | whatever the service returns in OpenAI's `usage` |
| `azure-openai` | none: the deployment, `azure-openai/<deployment>` (REQ-RAG-157) | the service's; name `Model = "gpt-image-1"` in the options to check sizes first | OpenAI's `usage` |

The last two need an endpoint, as an argument or an `@https://` suffix like the chat routes. Without one they are refused before any request:

```csharp
var compatible = ImageGenerationProviderFactory.CreateForModel("openai-compatible/flux-dev@https://images.example.com/v1", key);
var azure = ImageGenerationProviderFactory.CreateForModel("azure-openai/hero-images", azureKey,
    endpoint: "https://my-resource.openai.azure.com");   // api-key header, api-version 2025-04-01-preview
// Or directly: new AzureOpenAIImageGenerationProvider(azureKey, "hero-images", endpoint, apiVersion: "…")
```

A bare model name resolves when it names one service: `gpt-image-*` and `dall-e-*` are OpenAI, `gemini-*` is Gemini. A size the model does not make throws `ArgumentException` before any request, and a refusal throws `LlmHttpException`. The key is held in memory and sent only in a header (`Authorization`, or `x-goog-api-key` for Gemini). It is never put in a URL, a log or a file. Options: `Model`, `Quality` (OpenAI, Venice), `NegativePrompt` and `Seed` (Venice), `Timeout` (default 120 s).

---

## 1.3.0 Additions

Nine packages ship together at one version: TechieRag, TechieRag.Embedded, TechieRag.Telemetry, TechieRag.Agents, TechieRag.Local, TechieRag.PgVector, TechieRag.Qdrant, TechieRag.Media and TechieRag.Terminals. TechieRag.PgVector and TechieRag.Qdrant came with 1.3.0, TechieRag.Media and TechieRag.Terminals after it.

### PostgreSQL and Qdrant are packages of their own (REQ-RAG-168)

**TrStudio TR-RAG-006.** The core package no longer carries Npgsql, Pgvector, Qdrant.Client (and its three gRPC libraries) or Azure.AI.OpenAI, so an app that uses only SQLite ships none of them. Add `TechieRag.PgVector` for `UsePgVector`, `UsePostgres`, `WithPersistence(StoreProvider.Postgres)` and `PgVectorStore` / `PostgresConversationStore` / `PostgresWorkspaceStore` / `PostgresTokenUsageLog`; add `TechieRag.Qdrant` for `UseQdrant` and `QdrantStore`. Namespaces and builder calls are unchanged, so code compiles as before; the builder finds the package at build time. Without it, `Build()` throws `InvalidOperationException` naming the package to add. `AzureOpenAIEmbeddingProvider` now sends the same request over raw HTTP (`api-version` 2024-10-21, key in `api-key`); its constructor that took the SDK's `EmbeddingClient` is gone.

```csharp
// dotnet add package TechieRag.PgVector   (same version as TechieRag)
var rag = new TechieRagBuilder()
    .UseEmbedded()
    .UsePostgres(connectionString)   // unchanged call; now served by TechieRag.PgVector
    .Build();
```

### Embedded bge-m3 with 8-bit weights for bulk ingest (REQ-RAG-165)

**Sevak TR-RAG-065.** On a processor, 88 percent of bge-m3's time per chunk is 32-bit float matrix multiplication. `EmbeddedModel.BgeM3Int8` (`bge-m3-int8`) is the same graph with 8-bit weights: 1024 dimensions, the same tokenizer and languages, a 0.6 GB download pinned to one commit of `Xenova/bge-m3` (MIT). On the same 34 chunks of 500 characters, one at a time, median per chunk: bge-m3 962 ms, bge-m3-int8 360 ms under WSL; 1,186 ms and 388 ms on Windows (Intel Core i5-11300H). Its vectors are about 0.98 cosine to bge-m3's, but its `EmbeddingSignature` differs, so a corpus embedded with bge-m3 reads as stale and is embedded again, never mixed. Batching chunks into one padded pass was measured and not adopted: slower in 32-bit, and in 8-bit the padding changes each text's quantization scale. `BgeM3` stays the default; desktop only.

```csharp
var rag = new TechieRagBuilder()
    .UseEmbedded(EmbeddedModel.BgeM3Int8)   // 0.6 GB once; about 2.5 times as fast on a processor
    .UseSqliteVec()
    .Build();
var stale = await rag.DetectStaleEmbeddingsAsync();   // a bge-m3 corpus shows here: re-ingest it
```

### Model list with price, data handling and reasoning (REQ-RAG-166)

**Lekhak TR-RAG-011.** `LlmProviderFactory.ListModelDetailsAsync(route or connector, apiKey, endpoint?)` returns `LlmModelDetails` per model: `Id`, `InputPricePerMillionUsd`, `OutputPricePerMillionUsd`, `DataHandling` (`LlmModelDataHandling.NotKnown`, `RunsItself`, `PassesOn`, `Local`) and `SupportsReasoning`, each empty when the service says nothing. It makes the same one request as `ListModelsAsync` and returns the same ids. Read today: Venice (`model_spec.pricing` per million, `privacy` "private" = runs it itself, "anonymized" = passes the text on, `capabilities.supportsReasoning`) and OpenRouter (`pricing.prompt` / `completion` per token, scaled to a million; `supported_parameters` naming `reasoning`), recognised by the answer's shape; LM Studio and Ollama models are `Local`. The library keeps no price table for this list.

```csharp
var models = await LlmProviderFactory.ListModelDetailsAsync(ModelRouter.Require("venice/x"), key);
foreach (var model in models)
{
    var price = model.InputPricePerMillionUsd is { } input ? $"${input}/M in, ${model.OutputPricePerMillionUsd}/M out" : "price not known";
    var leaves = model.DataHandling == LlmModelDataHandling.PassesOn;   // warn: the text goes to another company
}
```

### Metadata filter in search (REQ-RAG-169)

**TrStudio TR-RAG-003.** `SearchOptions.MetadataFilter` (`IReadOnlyDictionary<string, string>`) keeps only chunks whose metadata carries every given value, compared as text (a number or true/false by its JSON form). SqliteVec and PgVector apply it in their own query, so the result is the best matching chunks even when other chunks are closer; other stores take the default `IVectorStore.SearchMatchingAsync`, which widens its candidate set until it has enough matches. It combines with `DocumentFilter` / `DocumentFilters`. A key may not hold `"` or `\`. An `ITechieRag` implementation that does not override the options overload throws `NotSupportedException` instead of returning unfiltered results.

```csharp
var results = await rag.SearchAsync(query, new SearchOptions
{
    TopK = 5,
    MetadataFilter = new Dictionary<string, string> { ["userId"] = userId.ToString(), ["characterId"] = characterId.ToString() }
});
```

### Embedding service unavailable (REQ-RAG-170)

**TrStudio TR-RAG-004.** When an embedding service cannot be reached (connection refused, host not found, TLS failure) or does not answer in time, every built-in HTTP embedding provider throws `EmbeddingUnavailableException` (namespace `TechieRag.Models`, an `HttpRequestException`, with `ProviderName`). It reaches the caller of `IngestTextAsync`, `IngestAsync` and `SearchAsync`. A service that answers with an error status still throws a plain `HttpRequestException` with `StatusCode`; a cancellation the caller asked for stays an `OperationCanceledException`.

```csharp
try
{
    results = await rag.SearchAsync(query);
}
catch (EmbeddingUnavailableException)
{
    results = KeywordSearch(query);   // embeddings are down; fall back
}
```

### Exact counts, sources and abstention (REQ-RAG-172)

**MyDiary TR-RAG-001.** `ITechieRag.FindMatchesAsync(query, new MatchOptions { MinScore = … })` returns a `MatchReport`: every document with a chunk at or above the score (`Documents`, each `MatchedDocument` with `DocumentId`, `DocumentName`, `BestScore`, `Chunks`), `DocumentCount`, `ChunkCount`, `IsEmpty`, `IsComplete`. The count is the library's: matches are read best-first until one scores below `MinScore` (cap `MaxMatches`, 10,000), with no model involved. `AskWithEvidenceAsync(question, new EvidenceAskOptions { Match = … })` counts first; when nothing matches it returns at once with `RagResponse.Abstained` true, an empty answer and no model call; otherwise it answers from the best matching chunks with the exact count and names in the prompt, asking the model to begin its reply with the count, and sets `RagResponse.Matches`. No tool call is needed, so it works with `TechieRag.Local`. `MinScore` is required: the right value depends on the embedding model (for bge-m3 start near 0.5 to 0.6 and check against your data). `MatchOptions` also takes `DocumentFilters` and `MetadataFilter`.

```csharp
var response = await rag.AskWithEvidenceAsync("How many times did I go to the gym in October?", new EvidenceAskOptions
{
    Match = new MatchOptions { MinScore = 0.55f, MetadataFilter = new Dictionary<string, string> { ["month"] = "2026-10" } }
});
if (response.Abstained)
{
    ShowNoMatchingEntries();                       // the host's own words and language
}
else
{
    ShowCount(response.Matches!.DocumentCount);    // the library's count, not the model's
    ShowSources(response.Matches.Documents);
    ShowAnswer(response.Answer);
}
```

## Fixes from app feedback (28 November 2026)

### Built-in model JSON calls on a native build without guidance (REQ-RAG-174)

**Sevak TR-RAG-067.** `LocalLlmProvider` asks ONNX Runtime GenAI for `json_schema` guidance when a call sets `JsonSchema` or `JsonMode`. A native build without guidance reports it in one of two places: the Windows and Linux builds throw from `SetGuidance`, and the iOS and Mac Catalyst builds throw from the `Generator` constructor. Both are now caught. The call is made again without guidance and answers. Every later call in the process skips guidance and relies on the JSON instruction and the strict parse, as with every other provider. Nothing changes for the host: the same call now works on every platform.

```csharp
var reply = await local.ChatAsync(messages, new LlmCompletionOptions { JsonSchema = schemaJson });
var answer = JsonSerializer.Deserialize<BrowserJob>(reply.Content!); // on a Mac too
```

### A tool call cut off at the output limit is reported (REQ-RAG-176)

**Chatur TR-RAG-010.** A streamed call that stops at its output limit part-way through a tool call's arguments no longer ends silently. The cut-off call is never sent as a `ToolCall` event, because its arguments are not whole. The `Completed` event says what happened instead. `OutputLimitReached` is true when `FinishReason` is `length` or `max_tokens`. `IncompleteToolCall` holds the call's name, id and the arguments written so far. The agent loop copies both onto its `LlmResponse` (`OutputLimitReached`, `IncompleteToolCall`). This applies to Anthropic and to the OpenAI chat-completions reader (OpenAI-compatible, LM Studio, Azure AI Foundry). The Responses reader reports a function call that was opened but not finished when the response ends incomplete. To recover, raise `LlmCompletionOptions.MaxTokens` and ask again. **The default output limit when `MaxTokens` is not set:** Anthropic sends its default, 2048 unless the host sets another (`LlmConfig.MaxTokens`, or `maxTokens` on the constructor or `LlmProviderFactory`). OpenAI-compatible, LM Studio, Azure AI Foundry, Gemini and Ollama send no limit, so the service's own default applies.

```csharp
await foreach (var e in llm.ChatStreamEventsAsync(messages, options))
{
    if (e.Kind == LlmStreamEventKind.Completed && e.OutputLimitReached && e.IncompleteToolCall is { } cut)
    {
        logger.LogWarning("{Tool} was cut off at the output limit", cut.Name);
        options.MaxTokens = 32_000;                      // then ask again
    }
}
```

### Mail HTML and the UID after a move (REQ-RAG-178)

**Sevak TR-RAG-066.** `ParsedMailMessage.Html` is the message's `text/html` part, decoded from base64 or quoted-printable and its charset, with its links as sent. It is null when there is none. `Body` is still the readable text. Sanitise the HTML before showing it. `MailActionResult.NewUid` and `NewUidValidity` name the moved message in its target folder when the server answers with `COPYUID` (UIDPLUS, RFC 4315). This covers both `UID MOVE` and `UID COPY`. Without `COPYUID` they are null; search the folder as before.

```csharp
var links = MimeParser.Parse(raw).Html;                       // the newsletter's anchors and hrefs
var moved = (await actions.MoveAsync([message], "Money")).Single();
if (moved.NewUid is { } uid)
{
    await actions.MoveAsync([new MailMessageRef(moved.TargetFolder!, uid, moved.NewUidValidity)], "INBOX"); // Undo
}
```

## ITechieRag Interface - Complete Method Reference

### Document Processing (v1)

```csharp
// Initialize the client (must be called before other operations)
Task InitializeAsync(CancellationToken ct = default);

// Ingest a single file; returns the new document's id
Task<string> IngestAsync(string filePath, CancellationToken ct = default);

// Ingest all files in a directory; returns the new documents' ids
Task<IReadOnlyList<string>> IngestDirectoryAsync(string directoryPath, string searchPattern = "*.*",
    CancellationToken ct = default);

// Ingest raw text directly; returns the new document's id. Metadata values are object (REQ-RAG-171, TrStudio
// TR-RAG-002): pass strings, numbers or true/false. They come back on SearchResult.Chunk.Metadata as object too
// (a JsonElement once read from a store), so read them with ?.ToString() before parsing (for example Guid.TryParse).
Task<string> IngestTextAsync(string text, string documentName,
    Dictionary<string, object>? metadata = null, CancellationToken ct = default);

// The same under a caller key: an earlier document stored under that key is replaced (REQ-RAG-120)
Task<string> IngestTextAsync(string text, string documentName, string? sourceKey,
    Dictionary<string, object>? metadata, CancellationToken ct = default);

// Search for similar content
Task<IReadOnlyList<SearchResult>> SearchAsync(string query, int topK = 5,
    string? documentFilter = null, CancellationToken ct = default);

// Search with per-call options: document set, metadata filter (REQ-RAG-169), rerank switch
Task<IReadOnlyList<SearchResult>> SearchAsync(string query, SearchOptions? options, CancellationToken ct = default);

// Delete a document and its vectors
Task DeleteDocumentAsync(string documentId, CancellationToken ct = default);
```

### Auto-RAG Methods (v2)

```csharp
// RAG: search + generate answer
Task<RagResponse> AskAsync(string question, int topK = 5,
    string? systemPrompt = null, string? documentFilter = null,
    LlmCompletionOptions? options = null, CancellationToken ct = default);

// RAG with streaming response
IAsyncEnumerable<string> AskStreamAsync(string question, int topK = 5,
    string? systemPrompt = null, string? documentFilter = null,
    LlmCompletionOptions? options = null, CancellationToken ct = default);

// RAG chat with conversation history
Task<RagResponse> ChatWithRagAsync(string userMessage,
    IReadOnlyList<ChatMessage>? conversationHistory = null,
    int topK = 5, string? systemPrompt = null,
    LlmCompletionOptions? options = null, CancellationToken ct = default);

// RAG chat with streaming
IAsyncEnumerable<string> ChatWithRagStreamAsync(string userMessage,
    IReadOnlyList<ChatMessage>? conversationHistory = null,
    int topK = 5, string? systemPrompt = null,
    LlmCompletionOptions? options = null, CancellationToken ct = default);
```

### Direct Access (v2)

```csharp
// Get the LLM provider for direct use
ILlmProvider? GetLlmProvider();

// Get the token usage tracker
ITokenTracker GetTokenTracker();

// Get conversation memory (if configured)
IConversationMemory? GetConversationMemory();
```

### Added in v3

```csharp
// Search with options (Rerank = true runs the configured reranker)
Task<IReadOnlyList<SearchResult>> SearchAsync(string query, SearchOptions? options,
    CancellationToken cancellationToken = default);

// Streaming RAG that yields the sources first, then tokens, then the completed answer
IAsyncEnumerable<RagStreamEvent> AskStreamWithSourcesAsync(...);   // RagStreamEventType: Sources, Token, Completed

// Optional stages and stores (null when not configured)
IReranker? GetReranker();
IConversationStore? GetConversationStore();
Services.WorkspaceManager? GetWorkspaceManager();

// Extension methods from other namespaces
Task<string> IngestUrlAsync(string url, IWebContentFetcher fetcher, CancellationToken ct = default);                                  // TechieRag.Web
Task<WebIngestionResult> IngestSiteAsync(string seedUrl, IWebContentFetcher fetcher, WebCrawlOptions? options = null, CancellationToken ct = default);   // TechieRag.Web
Task<ConnectorIngestionResult> IngestConnectorAsync(IDataConnector connector, ConnectorSyncState? previousSync = null,
    ConnectorRunOptions? options = null, CancellationToken ct = default);                                                            // TechieRag.Connectors
```

---

## ILlmProvider Interface

Access via `rag.GetLlmProvider()` for direct LLM operations without RAG context.

```csharp
public interface ILlmProvider
{
    string Name { get; }
    string ModelName { get; }
    bool SupportsToolCalling { get; }
    bool SupportsStreaming { get; }

    // Single prompt completion
    Task<LlmResponse> CompleteAsync(string prompt,
        LlmCompletionOptions? options = null, CancellationToken ct = default);

    // Streaming completion
    IAsyncEnumerable<string> CompleteStreamAsync(string prompt,
        LlmCompletionOptions? options = null, CancellationToken ct = default);

    // Multi-turn chat
    Task<LlmResponse> ChatAsync(IReadOnlyList<ChatMessage> messages,
        LlmCompletionOptions? options = null, CancellationToken ct = default);

    // Streaming chat
    IAsyncEnumerable<string> ChatStreamAsync(IReadOnlyList<ChatMessage> messages,
        LlmCompletionOptions? options = null, CancellationToken ct = default);

    // Typed/structured output (JSON deserialization)
    Task<T> CompleteAsync<T>(string prompt,
        LlmCompletionOptions? options = null, CancellationToken ct = default) where T : class;

    // Token estimation
    int EstimateTokenCount(string text);

    // Telemetry event
    event EventHandler<LlmCompletionEventArgs>? OnCompletionCompleted;
}
```

---

## Models Reference

### ChatMessage

```csharp
public class ChatMessage
{
    public required string Role { get; set; }    // "system", "user", "assistant", "tool"
    public string? Content { get; set; }
    public IReadOnlyList<ToolCall>? ToolCalls { get; set; }
    public string? ToolCallId { get; set; }
    public string? Name { get; set; }
    public DateTime CreatedAt { get; init; }

    // Factory methods
    public static ChatMessage System(string content);
    public static ChatMessage User(string content);
    public static ChatMessage Assistant(string content);
    public static ChatMessage Tool(string toolCallId, string content);
}
```

### LlmCompletionOptions

```csharp
public class LlmCompletionOptions
{
    public float? Temperature { get; set; }           // 0.0 - 2.0
    public int? MaxTokens { get; set; }
    public float? TopP { get; set; }
    public float? FrequencyPenalty { get; set; }
    public float? PresencePenalty { get; set; }
    public IReadOnlyList<string>? StopSequences { get; set; }
    public string? SystemPrompt { get; set; }
    public bool JsonMode { get; set; }
    public string? JsonSchema { get; set; }
    public IReadOnlyList<ToolDefinition>? Tools { get; set; }
    public string? ToolChoice { get; set; }           // "auto", "none", "required"
    public int? Seed { get; set; }
    public string? Model { get; set; }                // per-request model override; null = provider default
    public PromptCacheOptions? PromptCache { get; set; }
    public string? SessionId { get; set; }            // carried in the connector's session header, e.g. x-opencode-session
    public string? CallerTag { get; set; }            // names the agent/component; copied into TokenUsage.CallerTag
    public bool DisableReasoning { get; set; }        // ask the provider to disable reasoning
    public int? MaxReasoningTokens { get; set; }      // cap on reasoning tokens
    public string? ReasoningEffort { get; set; }      // "low", "medium", "high" for OpenAI-style providers
    public TimeSpan? RequestTimeout { get; set; }     // per-call timeout; overrides provider/config default
}
```

### LlmResponse

```csharp
public class LlmResponse
{
    public string? Content { get; set; }
    public IReadOnlyList<ToolCall>? ToolCalls { get; set; }
    public bool HasToolCalls { get; }
    public required TokenUsage Usage { get; set; }
    public string FinishReason { get; set; }          // "stop", "tool_calls", "length"
    public string ModelName { get; set; }
    public ChatMessage ToChatMessage();
}
```

### RagResponse

```csharp
public class RagResponse
{
    public required string Answer { get; set; }
    public required IReadOnlyList<SearchResult> Sources { get; set; }
    public required TokenUsage Usage { get; set; }
    public required string Query { get; set; }
    public string ModelName { get; set; }
}
```

### TokenUsage & Budget

```csharp
public class TokenUsage
{
    public int InputTokens { get; set; }
    public int OutputTokens { get; set; }             // includes ReasoningTokens
    public int TotalTokens { get; }
    public int ReasoningTokens { get; set; }          // separately reported reasoning portion
    public bool IsEstimated { get; set; }             // true when the provider sent no usage
    public string? Route { get; set; }                // e.g. "venice/qwen-3-6-plus"
    public string? CallerTag { get; set; }            // from LlmCompletionOptions.CallerTag
    public int CacheReadTokens { get; set; }
    public int CacheWriteTokens { get; set; }
    public decimal EstimatedCostUsd { get; set; }
    public bool IsPriceKnown { get; set; }            // false: no price known (the default for tokens with no cost), cost 0 is NOT "free"
    public string ModelName { get; set; }
    public string ProviderName { get; set; }
    public DateTime Timestamp { get; set; }
}

public class TokenUsageSummary
{
    public long TotalInputTokens { get; set; }
    public long TotalOutputTokens { get; set; }
    public long TotalTokens { get; }
    public long TotalReasoningTokens { get; set; }
    public long TotalCompletionTokens { get; }        // output minus reasoning
    public decimal TotalEstimatedCostUsd { get; set; } // priced operations only
    public int OperationCount { get; set; }
    public int UnpricedOperationCount { get; set; }   // 1.1.10: operations with no known price
    public long UnpricedTokens { get; set; }
    public IReadOnlyList<string> UnpricedModels { get; set; }
    public bool IsCostComplete { get; }               // UnpricedOperationCount == 0
}

public class UsageBudget
{
    public long MaxTotalTokens { get; set; }          // 0 = unlimited
    public decimal MaxCostUsd { get; set; }           // 0 = unlimited
    public float AlertThreshold { get; set; }         // 0.0-1.0, default 0.8
    public bool BlockOnExceeded { get; set; }
}
```

### ToolDefinition, ToolCall, ToolResult

```csharp
public class ToolDefinition
{
    public required string Name { get; set; }
    public required string Description { get; set; }
    public required string ParametersSchema { get; set; }  // JSON Schema
    public bool RequiresConfirmation { get; set; }
}

public class ToolCall
{
    public required string Id { get; set; }
    public required string Name { get; set; }
    public required string ArgumentsJson { get; set; }
    public T GetArguments<T>() where T : class;
}

public class ToolResult
{
    public required string ToolCallId { get; set; }
    public required string Content { get; set; }
    public bool IsSuccess { get; set; }
    public string? ErrorMessage { get; set; }
}
```

---

## Configuration via appsettings.json

### Full Configuration

```json
{
  "TechieRag": {
    "Embedding": {
      "Source": "Ollama",
      "Endpoint": "http://localhost:11434",
      "Model": "bge-m3"
    },
    "VectorStore": {
      "Type": "SqliteVec",
      "ConnectionString": "Data Source=techierag.db"
    },
    "Processing": {
      "DefaultChunkSize": 500,
      "DefaultChunkOverlap": 50
    },
    "Llm": {
      "Source": "OpenAICompatible",
      "Endpoint": "https://api.openai.com/v1",
      "Model": "gpt-4o",
      "Temperature": 0.7,
      "MaxTokens": 2048
    },
    "LlmFallback": {
      "Source": "Ollama",
      "Endpoint": "http://localhost:11434",
      "Model": "llama3.2",
      "MaxContextTokens": 32768
    },
    "UsageTracking": {
      "Enabled": true,
      "MaxTotalTokens": 1000000,
      "MaxCostUsd": 50.00,
      "AlertThreshold": 0.8,
      "BlockOnExceeded": false
    },
    "Prompt": {
      "SystemPrompt": "You are a helpful assistant. Answer based on the provided context.",
      "MaxContextChunks": 5,
      "MaxContextTokens": 4000
    },
    "Resilience": {
      "MaxRetries": 3,
      "InitialRetryDelayMs": 1000,
      "MaxRetryDelayMs": 30000,
      "BackoffMultiplier": 2.0,
      "HandleRateLimiting": true,
      "CircuitBreakerThreshold": 5,
      "CircuitBreakerRecoverySeconds": 30,
      "TimeoutSeconds": 120
    },
    "Rerank": {
      "Enabled": true,
      "Source": "Cohere",
      "Model": null,
      "TopN": 0,
      "CandidateCount": 20
    },
    "Persistence": {
      "Provider": "Sqlite",
      "ConnectionString": "Data Source=ws.db",
      "DefaultUserId": "default"
    },
    "EnableTelemetry": true
  }
}
```

**Keys never go in this section.** `AddTechieRag(IConfiguration)` refuses any `ApiKey` or `Headers` value with an error naming the setting (never its value). Pass keys in code:

```csharp
builder.Services.AddTechieRag(
    builder.Configuration.GetSection("TechieRag"),
    rag => rag.WithApiKeys(llm: secrets.OpenAiKey, rerank: secrets.CohereKey)   // also embedding:, vectorStore:, llmFallback:
              .WithLlmHeaders(new Dictionary<string, string> { ["User-Agent"] = "myapp/1.0" }));
```

`AddTechieRag(TechieRagConfig)` with a config object built in code may carry keys. The library reads no key from an environment variable.

v3 notes: `Embedding.Dimensions`, the `Prompt` section, `Rerank` and `Persistence` are all bound and applied. `Llm.Connector` names a catalog connector (`"groq"`) instead of pasting its URL. `Llm.Source: "Local"` needs `LocalLlm.Register()` at startup; `Llm.Source: "Subscription"` cannot be configured from appsettings alone (see Phase-2 Features, 12).

### Minimal Configuration (Embedding Only)

```json
{
  "TechieRag": {
    "Embedding": {
      "Source": "Ollama",
      "Endpoint": "http://localhost:11434",
      "Model": "bge-m3"
    },
    "VectorStore": {
      "Type": "SqliteVec",
      "ConnectionString": "Data Source=techierag.db"
    }
  }
}
```

### LLM Source Values

| LlmSource Value | Provider |
|-----------------|----------|
| `None` | No LLM (embedding/retrieval only - v1 compatibility) |
| `Ollama` | Ollama local server |
| `LmStudio` | LM Studio local server |
| `OpenAICompatible` | OpenAI-compatible REST API |
| `AzureAIFoundry` | Azure AI Foundry |
| `GoogleGemini` | Google Gemini API |
| `Anthropic` | Anthropic Claude API |
| `Subscription` | v3: a consumer subscription through the vendor's sign-in flow (ChatGPT today). Needs the host's sign-in callback, so it is registered in code with `UseChatGptSubscriptionLlm`, not from appsettings alone |
| `Local` | v3: the in-process model from `TechieRag.Local`; no endpoint, no key. Call `LocalLlm.Register()` once before `Build()` |

---

## Dependency Injection (ASP.NET Core)

### Option A: Using appsettings.json

```csharp
// Program.cs - pass the TechieRag section
builder.Services.AddTechieRag(builder.Configuration.GetSection("TechieRag"));
```

### Option B: Using Builder (Fluent API)

```csharp
// Program.cs
builder.Services.AddTechieRag(rag =>
{
    rag.UseOllama()
       .UseSqliteVec()
       .UseOpenAICompatibleLlm("https://api.openai.com/v1", "sk-...", "gpt-4o")
       .WithUsageTracking()
       .WithConversationMemory();
});
```

### Injecting into Services/Pages

```csharp
// In a Blazor page or service:
@inject ITechieRag Rag

// Or via constructor injection:
public class MyService
{
    private readonly ITechieRag rag;

    public MyService(ITechieRag rag)
    {
        this.rag = rag;
    }

    public async Task<string> GetAnswer(string question)
    {
        var response = await rag.AskAsync(question);
        return response.Answer;
    }
}
```

---

## IToolHandler Interface

For custom tool handler implementations:

```csharp
public interface IToolHandler
{
    IReadOnlyList<ToolDefinition> ToolDefinitions { get; }
    Task<ToolResult> ExecuteToolAsync(ToolCall toolCall, CancellationToken ct = default);
}
```

### ToolRegistry (Built-in Implementation)

```csharp
// Register tools with lambda handlers via the builder:
builder.WithTools(tools =>
{
    tools.Register(
        name: "tool_name",
        description: "What this tool does (helps LLM decide when to use it)",
        parametersSchema: """{"type":"object","properties":{"param1":{"type":"string"}},"required":["param1"]}""",
        handler: async (argumentsJson, cancellationToken) =>
        {
            // Parse arguments
            var args = JsonSerializer.Deserialize<MyArgs>(argumentsJson)!;
            // Execute logic
            var result = DoSomething(args.Param1);
            // Return string result (will be sent back to LLM)
            return JsonSerializer.Serialize(result);
        });
});
```

---

## IConversationMemory Interface

```csharp
public interface IConversationMemory
{
    string ConversationId { get; }
    Task AddMessageAsync(ChatMessage message, CancellationToken ct = default);
    Task<IReadOnlyList<ChatMessage>> GetHistoryAsync(CancellationToken ct = default);
    Task<IReadOnlyList<ChatMessage>> GetTrimmedHistoryAsync(int maxTokens,
        Func<string, int> tokenCounter, CancellationToken ct = default);
    Task ClearAsync(CancellationToken ct = default);
    Task StartNewConversationAsync(string? conversationId = null,
        string? systemMessage = null, CancellationToken ct = default);
}
```

---

## ITokenTracker Interface

```csharp
public interface ITokenTracker
{
    void RecordUsage(TokenUsage usage);
    TokenUsageSummary GetSessionUsage();
    IReadOnlyDictionary<string, TokenUsageSummary> GetUsageByModel();
    decimal GetEstimatedCost();
    void SetBudget(UsageBudget budget);
    BudgetStatus? GetBudgetStatus();
    void Reset();
    event EventHandler<BudgetAlertEventArgs>? OnBudgetAlert;
    event EventHandler<TokenUsage>? OnUsageRecorded;
}
```

---

## IPromptTemplate Interface

```csharp
public interface IPromptTemplate
{
    IReadOnlyList<ChatMessage> BuildRagPrompt(string userQuery,
        IReadOnlyList<SearchResult> searchResults, string? systemPrompt = null);

    IReadOnlyList<ChatMessage> BuildRagChatPrompt(string userMessage,
        IReadOnlyList<SearchResult> searchResults,
        IReadOnlyList<ChatMessage>? conversationHistory = null,
        string? systemPrompt = null);
}
```

---

## Common Implementation Patterns

### Pattern 1: RAG-Powered Chat Page (Blazor)

```csharp
@page "/chat"
@inject ITechieRag Rag

<h1>Ask a Question</h1>
<input @bind="question" />
<button @onclick="AskQuestion">Ask</button>

@if (answer != null)
{
    <div>@answer</div>
    <h4>Sources:</h4>
    @foreach (var source in sources)
    {
        <p>@source.Chunk.Metadata["SourceFile"] (Relevance: @source.Score:P0)</p>
    }
}

@code {
    private string question = "";
    private string? answer;
    private IReadOnlyList<SearchResult> sources = [];

    private async Task AskQuestion()
    {
        var response = await Rag.AskAsync(question, topK: 5);
        answer = response.Answer;
        sources = response.Sources;
    }
}
```

### Pattern 2: Streaming Chat (Blazor)

```csharp
@code {
    private string currentResponse = "";
    private bool isStreaming;

    private async Task StreamAnswer()
    {
        isStreaming = true;
        currentResponse = "";

        await foreach (var token in Rag.AskStreamAsync(question))
        {
            currentResponse += token;
            StateHasChanged();
        }

        isStreaming = false;
    }
}
```

### Pattern 3: Multi-Turn Conversation

```csharp
@code {
    private List<ChatMessage> history = new();

    private async Task SendMessage(string userMessage)
    {
        history.Add(ChatMessage.User(userMessage));

        var response = await Rag.ChatWithRagAsync(
            userMessage,
            conversationHistory: history,
            topK: 5);

        history.Add(ChatMessage.Assistant(response.Answer));
    }
}
```

### Pattern 4: Background Service with RAG

```csharp
public class RagBackgroundService : BackgroundService
{
    private readonly ITechieRag rag;

    public RagBackgroundService(ITechieRag rag) => this.rag = rag;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await rag.InitializeAsync(stoppingToken);
        await rag.IngestDirectoryAsync("./knowledge-base", cancellationToken: stoppingToken);

        // Ready to answer queries
    }
}
```

### Pattern 5: Custom Tool Handler Class

```csharp
public class AstrologyToolHandler : IToolHandler
{
    public IReadOnlyList<ToolDefinition> ToolDefinitions => new[]
    {
        new ToolDefinition
        {
            Name = "calculate_birth_chart",
            Description = "Calculates astrological birth chart for given date and location",
            ParametersSchema = """
            {
                "type": "object",
                "properties": {
                    "birthDate": { "type": "string", "description": "Date in YYYY-MM-DD" },
                    "birthTime": { "type": "string", "description": "Time in HH:MM" },
                    "location": { "type": "string", "description": "City name" }
                },
                "required": ["birthDate", "location"]
            }
            """
        }
    };

    public async Task<ToolResult> ExecuteToolAsync(ToolCall toolCall, CancellationToken ct)
    {
        var args = toolCall.GetArguments<BirthChartArgs>();
        var chart = await CalculateChart(args.BirthDate, args.BirthTime, args.Location);

        return new ToolResult
        {
            ToolCallId = toolCall.Id,
            Content = JsonSerializer.Serialize(chart),
            IsSuccess = true
        };
    }
}

// Register:
builder.WithToolHandler(new AstrologyToolHandler());
```

---

## Coding Standards

When generating code that uses TechieRag, follow these conventions:

1. **PascalCase** for classes, methods, properties, constants
2. **camelCase** for private fields: `private readonly ITechieRag rag;`
3. **No underscores** in any names
4. **Async suffix** on all async methods
5. **XML documentation** on public members
6. **File-scoped namespaces**
7. **Nullable reference types** enabled
8. **ConfigureAwait(false)** in library code (not in Blazor/UI code)
9. **Early returns** for validation
10. **One class per file**, file name matches class name

---

## Backward Compatibility

- All v1 methods (IngestAsync, SearchAsync, etc.) work unchanged
- When `Llm.Source` is `None` (default), LLM methods throw `InvalidOperationException`
- No changes needed to existing v1 code
- v2 upgrade: just add LLM configuration to existing builder

---

## Namespace Reference

| Namespace | Contains |
|-----------|----------|
| `TechieRag` | ITechieRag, TechieRagClient, TechieRagBuilder, TechieRagConfig, LlmSource, RerankSource, StoreProvider |
| `TechieRag.Abstractions` | ILlmProvider, IToolHandler, IConversationMemory, ITokenTracker, IPromptTemplate, IVectorStore, IEmbeddingProvider, IReranker, IConversationStore, IWorkspaceStore, ISubscriptionSessionStore |
| `TechieRag.Models` | ChatMessage, LlmResponse, RagResponse, RagStreamEvent, LlmStreamEvent, AgentStreamEvent, LlmCompletionOptions, SearchOptions, ToolDefinition, ToolCall, ToolResult, TokenUsage, UsageBudget, SearchResult, Workspace, SubscriptionSignInPrompt, SubscriptionSession, ModelRoot |
| `TechieRag.Llm` | OllamaLlmProvider, LmStudioLlmProvider, OpenAICompatibleLlmProvider, AzureAIFoundryLlmProvider, GoogleGeminiLlmProvider, AnthropicLlmProvider, ChatGptSubscriptionLlmProvider, ChatGptSubscriptionOptions, SubscriptionSignInException, LlmProviderFactory, ModelRouter, ModelRoute, LlmConnectorCatalog, LlmConnectorDescriptor, LlmStreamEventExtensions |
| `TechieRag.Services` | TokenUsageTracker, InMemoryConversationMemory, AgentLoopRunner, ToolRegistry, PromptTemplateEngine, RetryHandler, FallbackLlmHandler, WorkspaceManager |
| `TechieRag.Agentic` | RegisterKnowledgeBase (ToolRegistry extension), TechieRagRetrievalSource, IRetrievalSource, RetrievalToolOptions, RetrievalTurnState, RetrievalTrace, AgenticInstructions, KnowledgeBaseTools |
| `TechieRag.Connectors` (+ `.Repository`, `.Email`, `.Http`) | ConnectorRunner, IngestConnectorAsync, ConnectorRunOptions, ConnectorSyncState, ConnectorErrorCodes, RepositoryConnector, EmailConnector, ImapMailTransport, ImapMailActions, MailActionCodes, MboxMailTransport, HttpConnectorTransport |
| `TechieRag.Web` | IngestUrlAsync, IngestSiteAsync, HttpWebContentFetcher, WebCrawlOptions, WebIngestionResult |
| `TechieRag.Mcp` | McpClient, McpServerConfig, McpTrustPolicy, McpToolHandler |
| `TechieRag.Orchestration` | FlowDefinition, FlowSerializer, FlowRunner, FlowRuntime, FlowAgent, InMemoryFlowAgentResolver, FlowMessage |
| `TechieRag.DependencyInjection` | ServiceCollectionExtensions (AddTechieRag) |
| `TechieRag.Embedded` (package `TechieRag.Embedded`) | UseEmbedded, UseModelRoot, UseEmbeddedReranker, EmbeddedModel, ModelDownloadService, OnnxCrossEncoderReranker |
| `TechieRag.Local` (package `TechieRag.Local`) | UseLocalLlm, LocalLlm, LocalLlmProvider, LocalModel, LocalLlmOptions, LocalModelTerms, LocalChatTemplate, LocalModelTermsNotAcceptedException, LocalModelMemoryException, LocalPromptTooLongException |
| `TechieRag.Agents` (+ `.Interop`, `.DependencyInjection`; package `TechieRag.Agents`) | TechieRagAgentBuilder, ITechieRagAgent, AgentRagResponse, LlmProviderChatClient, ToolHandlerFunctions, AIToolHandler, AgentStepReporter, ConversationMemoryChatHistoryProvider, AddTechieRagAgent |
| `TechieRag.Telemetry` (package `TechieRag.Telemetry`) | AddTechieRagTelemetry, TechieRagTelemetryOptions, TechieRagTelemetrySink |

---

*This reference describes TechieRag v3 (2026-09-25): the v2 core plus the phase-2 features and the `TechieRag.Telemetry`, `TechieRag.Local` and `TechieRag.Agents` packages. The consumer-facing guide is `docs/TechieRag-UsageGuide.md`; the maintainer's map is `docs/TechieRag-DevGuide.md`.*
