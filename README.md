# TechieRag

[![Build and Publish NuGet](https://github.com/techierathore/TechieRag/actions/workflows/publish-nuget.yml/badge.svg)](https://github.com/techierathore/TechieRag/actions/workflows/publish-nuget.yml)
[![NuGet TechieRag](https://img.shields.io/nuget/v/TechieRag?label=TechieRag)](https://www.nuget.org/packages/TechieRag)
[![NuGet TechieRag.Embedded](https://img.shields.io/nuget/v/TechieRag.Embedded?label=TechieRag.Embedded)](https://www.nuget.org/packages/TechieRag.Embedded)
[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](https://opensource.org/licenses/MIT)

A flexible, configurable RAG (Retrieval-Augmented Generation) library for .NET. Build powerful document search and retrieval systems with minimal code.

## Features

- **Multiple Embedding Providers**: Ollama, LM Studio, OpenAI, Azure OpenAI, ONNX, or any HTTP-compatible API
- **Multiple Vector Stores**: SQLite (local, in the core package), PostgreSQL/pgvector (`TechieRag.PgVector`), Qdrant (`TechieRag.Qdrant`)
- **Built-in Document Processors**: PDF, DOCX, HTML, Markdown, JSON, TOML, and code files
- **Fluent Builder API**: Easy configuration with method chaining
- **Offline after one download**: `TechieRag.Embedded` downloads the BGE-M3 model once, then works offline; `TechieRag.Local` does the same for an in-process language model

## Packages

| Package | Description | User Guide |
|---------|-------------|------------|
| `TechieRag` | Core library with all embedding providers and vector stores | [User Guide](docs/TechieRag-UserGuide.md) |
| `TechieRag.Embedded` | ONNX embeddings and reranking; the BGE-M3 model downloads once, then works offline | [User Guide](docs/TechieRag.Embedded-UserGuide.md) |
| `TechieRag.Media` (NuGet, macOS on Apple Silicon) | Pictures (stable-diffusion.cpp) and talking video (MiniMax H3) made in your app's own process: `new MediaGenerator().GeneratePictureAsync(...)` / `GenerateVideoAsync(...)` return a file and report progress | [Architecture §3.3](docs/TechieRag-Architecture.md) |

## Installation

Both packages are published on [nuget.org](https://www.nuget.org/packages/TechieRag). No account, no token,
no `nuget.config` edit — the default NuGet feed every .NET SDK already has is all you need.

```bash
# Core package — bring your own embedding service (Ollama, OpenAI, Azure OpenAI, LM Studio, ...)
dotnet add package TechieRag

# OR the embedded package — the BGE-M3 model downloads once, then works offline
dotnet add package TechieRag.Embedded
```

Or in your `.csproj`:

```xml
<PackageReference Include="TechieRag" Version="1.*" />
```

`TechieRag` targets **.NET 8 and .NET 10**; `TechieRag.Embedded` targets **.NET 10**.

### Your first search in five minutes

The fastest zero-cost path uses [Ollama](https://ollama.com) for embeddings (a one-time ~1.2 GB model pull)
and the built-in SQLite vector store. Nothing else to install or configure.

```bash
# 1. An embedding model, served locally
ollama pull bge-m3

# 2. A new console app with TechieRag
dotnet new console -n MyRagApp && cd MyRagApp
dotnet add package TechieRag
```

Replace `Program.cs` with:

```csharp
using TechieRag;

var rag = new TechieRagBuilder()
    .UseOllama("http://localhost:11434", "bge-m3")   // embeddings from Ollama
    .UseSqliteVec("myapp.db")                         // local SQLite vector store
    .Build();

await rag.InitializeAsync();

await rag.IngestTextAsync(
    "TechieRag is a RAG library for .NET with pluggable embedding providers and vector stores.",
    documentName: "about-techierag");
await rag.IngestTextAsync(
    "Ollama runs open-weight language and embedding models on your own machine.",
    documentName: "about-ollama");

var results = await rag.SearchAsync("What is TechieRag?", topK: 2);
foreach (var result in results)
    Console.WriteLine($"{result.Score:F3}  {result.Chunk.Text}");
```

```bash
# 3. Run it
dotnet run
```

You should see two scored results, the `about-techierag` chunk first. From here, `IngestAsync("file.pdf")`
and `IngestDirectoryAsync("./docs", "*.md")` bring in real documents — see the [Quick Start](#quick-start).

### GitHub Packages — internal development builds only

> **Public consumers never need this section.** It exists for maintainers working on TechieRag itself
> who want pre-release builds from the private feed. Every merge and every GitHub Release publishes there;
> a release reaches nuget.org only when a maintainer runs the public workflow against its tag.

<details>
<summary>Consuming the private GitHub Packages feed</summary>

1. Create a GitHub Personal Access Token (classic) with the `read:packages` scope.
2. Register the source (or put the same three values in a `nuget.config` next to your solution):
   ```bash
   dotnet nuget add source "https://nuget.pkg.github.com/techierathore/index.json" \
     --name "github-techierathore" \
     --username YOUR_GITHUB_USERNAME \
     --password YOUR_GITHUB_PAT \
     --store-password-in-clear-text
   ```
3. Pin the source when installing, so the private feed is a deliberate choice rather than a fallback:
   ```bash
   dotnet add package TechieRag --source github-techierathore --prerelease
   ```

Never commit a `nuget.config` that carries the token. The publishing pipeline for both feeds is described in
[NUGET-PUBLISHING.md](NUGET-PUBLISHING.md).

</details>

### Local packages from the Mac mini: today's TechieRag in your app without waiting for GitHub

Use this when an app needs a TechieRag change that is in this repository but not yet released.

1. **On the Mac mini**, in this repository, run:
   ```bash
   bash pack-local.sh
   ```
   It makes all nine TechieRag packages from the code as it stands, the native libraries of `TechieRag.Media`
   and `TechieRag.Local` included, and prints the version, the time it took and the folder. Make them on the
   Mac: Windows cannot compile the Mac native parts. The first run compiles the native parts (minutes);
   later runs compile only what changed.
2. Every package of one run carries the same version, `<next patch>-local.<N>`, for example `1.3.1-local.4`.
   It is above the last published version and never used twice. The packages go into `nupkg/local`, which git
   ignores. The command keeps the last two local versions and removes the older ones it made, from that folder
   and from this Mac's package store. No other package and no published version is touched. Only one run works
   at a time: a second one waits for the first (up to 15 minutes), and a run that was killed leaves no lock behind
   that blocks the next.
3. **In the app**, add the folder as a package source in the app's `nuget.config` (keep nuget.org as well,
   for the packages TechieRag needs):
   ```xml
   <add key="techierag-local" value="/path/to/TechieRag/nupkg/local" />
   ```
   Then set **every** TechieRag package to the printed version, never mixing two runs:
   ```xml
   <PackageReference Include="TechieRag"       Version="1.3.1-local.4" />
   <PackageReference Include="TechieRag.Media" Version="1.3.1-local.4" />
   ```
4. A local package does not rewrite the TechieRag help pages your app keeps in git (`.techierag`, `.claude`,
   `.opencode`, `.codex`). A published package writes them as before. Set
   `<TechieRagWriteHelpPages>true</TechieRagWriteHelpPages>` in the app to have a local package write them anyway.
5. Before the app is released, move it back to a published version. Local versions exist only on this Mac;
   `pack-local.sh` never publishes, tags or commits, and the GitHub release workflows do not use it.

## Quick Start

### Using TechieRag.Embedded (downloads once, then works offline)

```csharp
using TechieRag;
using TechieRag.Embedded;

// Create TechieRag with embedded BGE-M3 model and SQLite storage
var rag = new TechieRagBuilder()
    .UseEmbedded()      // Uses local ONNX BGE-M3 model
    .UseSqliteVec()     // Local SQLite vector store
    .Build();

// Initialize (downloads model on first run, ~2.3GB, cached locally)
await rag.InitializeAsync();

// Ingest documents from files
await rag.IngestAsync("path/to/document.pdf");
await rag.IngestDirectoryAsync("./docs", "*.md");

// Ingest raw text directly (great for database content, API responses, etc.)
await rag.IngestTextAsync(
    text: "Your article or story content here...",
    documentName: "my-article",
    metadata: new Dictionary<string, object> { { "Source", "database" } }
);

// Search
var results = await rag.SearchAsync("What is machine learning?", topK: 5);
foreach (var result in results)
{
    Console.WriteLine($"Score: {result.Score:F3} - {result.Chunk.Text}");
}
```

### Using TechieRag with Ollama

```csharp
using TechieRag;

var rag = new TechieRagBuilder()
    .UseOllama("http://localhost:11434", "bge-m3")
    .UseSqliteVec("myapp.db")
    .Build();

await rag.InitializeAsync();
```

### Using TechieRag with OpenAI

```csharp
using TechieRag;

var rag = new TechieRagBuilder()
    .UseOpenAI("your-api-key", "text-embedding-3-small")
    .UseSqliteVec()
    .Build();

await rag.InitializeAsync();
```

### Using TechieRag with Qdrant

```csharp
using TechieRag;

var rag = new TechieRagBuilder()
    .UseOllama()
    .UseQdrant("http://localhost:6334", apiKey: "your-qdrant-api-key")
    .Build();

await rag.InitializeAsync();
```

## Configuration Options

### Embedding Providers

| Provider | Method | Requirements |
|----------|--------|--------------|
| Embedded (BGE-M3) | `.UseEmbedded()` | TechieRag.Embedded package |
| Ollama | `.UseOllama(endpoint, model)` | Ollama running locally |
| LM Studio | `.UseLmStudio(endpoint)` | LM Studio running locally |
| OpenAI | `.UseOpenAI(apiKey, model, endpoint)` | OpenAI API key |
| Azure OpenAI | `.UseAzureOpenAI(endpoint, apiKey, model)` | Azure OpenAI resource |
| ONNX | `.UseOnnx(modelPath)` | ONNX model file |
| HTTP (Generic) | `.UseHttp(endpoint, format, model)` | Any HTTP embedding API |

### Vector Stores

| Store | Method | Connection String Example |
|-------|--------|--------------------------|
| SQLite-vec | `.UseSqliteVec(dbPath)` | `techierag.db` |
| PostgreSQL/pgvector (package `TechieRag.PgVector` since 1.3.0) | `.UsePgVector(connectionString)` | `Host=localhost;Database=mydb;...` |
| Qdrant (package `TechieRag.Qdrant` since 1.3.0) | `.UseQdrant(endpoint, apiKey)` | `http://localhost:6334` |

### LLM routes

An app stores one string, the route, and `UseLlmForModel(route, apiKey)` or `LlmProviderFactory.CreateForModel(route, apiKey, endpoint: …)` picks the service. A route is `connector/model`. Unique names such as `gpt-4o-mini`, `claude-…` or `gemini-…` work without the connector part. Any route can end in `@https://host/…` to name the endpoint, and that endpoint wins over the one the app passes. `LlmConnectorCatalog.Describe()` returns this table at run time, so a settings page can build its hint from it.

| Route | Service | Key | Endpoint |
|-------|---------|-----|----------|
| `openai/gpt-4o` or `gpt-4o` | OpenAI | yes | `https://api.openai.com/v1` |
| `anthropic/claude-sonnet-4-5-20250929` | Anthropic | yes | `https://api.anthropic.com` |
| `gemini/gemini-2.0-flash` | Google Gemini | yes | `https://generativelanguage.googleapis.com` |
| `mistral/…`, `deepseek/…`, `xai/…`, `cohere/…`, `perplexity/…` | named service | yes | built in |
| `groq/llama-3.3-70b-versatile` | Groq | yes | built in |
| `together/…`, `fireworks/…`, `cerebras/…` | named host | yes | built in |
| `openrouter/anthropic/claude-sonnet-4.5` | OpenRouter | yes | `https://openrouter.ai/api/v1` |
| `venice/zai-org-glm-5-1` | Venice AI (Venice's own system prompt switched off) | yes | `https://api.venice.ai/api/v1` |
| `opencode-go/kimi-k2.7-code` | OpenCode Go | yes | built in |
| `openai-compatible/<model>@https://host/v1` | any service with the OpenAI chat/completions format | yes | **you give it** (Base URL or `@` suffix) |
| `anthropic-compatible/<model>@https://host` | any service with the Anthropic Messages format, e.g. GLM at `https://api.z.ai/api/anthropic` | yes | **you give it** (Base URL or `@` suffix) |
| `ollama/llama3.2` | Ollama (local) | no | `http://localhost:11434` |
| `lmstudio/qwen3-8b` | LM Studio (local) | no | `http://localhost:1234` |
| `local/qwen2.5-0.5b-instruct` | in-process model (`TechieRag.Local`) | no | none |
| `chatgpt-subscription/gpt-6-luna` | ChatGPT subscription | sign-in | built in |

Without an endpoint, the two generic routes are refused, and the error message shows both ways to give one. `LlmProviderFactory.ListModelsAsync` lists models for every route above except Gemini, the in-process model and subscriptions. For a generic route it lists them only when the service offers `/models`.

### Processing Options

```csharp
var rag = new TechieRagBuilder()
    .UseEmbedded()
    .UseSqliteVec()
    .WithChunkSize(500, overlap: 50)  // Configure chunking
    .WithLogging(loggerFactory)        // Add logging
    .WithTelemetry(true)               // Enable telemetry
    .Build();
```

## Supported Document Types

| Type | Extensions | Processor |
|------|------------|-----------|
| PDF | `.pdf` | PdfProcessor |
| Word | `.docx` | DocxProcessor |
| HTML | `.html`, `.htm` | HtmlProcessor |
| Markdown | `.md`, `.markdown` | MarkdownProcessor |
| JSON | `.json` | JsonProcessor |
| TOML | `.toml` | TomlProcessor |
| Code | `.cs`, `.py`, `.js`, `.ts`, etc. | CodeProcessor |
| Plain Text | `.txt` | TextProcessor |
| Other Text | `*` | GenericTextProcessor (fallback) |

## API Reference

### Core Interface: `ITechieRag`

```csharp
public interface ITechieRag
{
    // Initialize the RAG system
    Task InitializeAsync(CancellationToken ct = default);

    // Ingest a single file
    Task<string> IngestAsync(string filePath, CancellationToken ct = default);

    // Ingest raw text
    Task<string> IngestTextAsync(string text, string documentName,
        Dictionary<string, object>? metadata = null, CancellationToken ct = default);

    // Ingest all matching files in a directory
    Task<IReadOnlyList<string>> IngestDirectoryAsync(string directoryPath,
        string searchPattern = "*.*", CancellationToken ct = default);

    // Search for relevant documents
    Task<IReadOnlyList<SearchResult>> SearchAsync(string query, int topK = 5,
        string? documentFilter = null, CancellationToken ct = default);

    // Delete a document and its chunks
    Task DeleteDocumentAsync(string documentId, CancellationToken ct = default);

    // List all ingested documents
    Task<IReadOnlyList<Document>> ListDocumentsAsync(CancellationToken ct = default);

    // Get ingestion statistics
    Task<IngestionStats> GetStatsAsync(CancellationToken ct = default);

    // Clear all data
    Task ClearAsync(CancellationToken ct = default);
}
```

### Search Results

```csharp
var results = await rag.SearchAsync("your query", topK: 10);

foreach (var result in results)
{
    Console.WriteLine($"Document: {result.Chunk.DocumentId}");
    Console.WriteLine($"Score: {result.Score}");
    Console.WriteLine($"Content: {result.Chunk.Text}");
    Console.WriteLine($"Page: {result.Chunk.PageNumber}  Chunk: {result.Chunk.ChunkIndex}");
    foreach (var (key, value) in result.Chunk.Metadata)
        Console.WriteLine($"  {key} = {value}");
}
```

## Advanced Usage

### Custom Embedding Provider

```csharp
public class MyCustomEmbeddingProvider : IEmbeddingProvider
{
    public int Dimensions => 1024;

    public Task<float[]> GetEmbeddingAsync(string text, CancellationToken ct)
    {
        // Your implementation
    }

    public Task<float[][]> GetEmbeddingsAsync(IEnumerable<string> texts, CancellationToken ct)
    {
        // Your implementation
    }
}

var rag = new TechieRagBuilder()
    .UseCustomEmbeddingProvider(() => new MyCustomEmbeddingProvider())
    .UseSqliteVec()
    .Build();
```

### Dependency Injection

```csharp
// In Program.cs or Startup.cs
services.AddSingleton<ITechieRag>(sp =>
{
    var loggerFactory = sp.GetRequiredService<ILoggerFactory>();

    return new TechieRagBuilder()
        .UseEmbedded()
        .UseSqliteVec("app.db")
        .WithLogging(loggerFactory)
        .Build();
});
```

### Text Ingestion (Raw Text)

Perfect for ingesting content from databases, APIs, or any text source without saving to files first:

```csharp
// Ingest text content directly
var documentId = await rag.IngestTextAsync(
    text: articleContent,           // Your raw text content
    documentName: "article-123",    // Unique name for this document
    metadata: new Dictionary<string, object>
    {
        { "Source", "PostgreSQL" },
        { "ArticleId", 123 },
        { "Category", "Technology" }
    }
);

Console.WriteLine($"Ingested with ID: {documentId}");
```

Use cases:
- Embedding articles fetched from a database
- Processing API responses (news feeds, blog posts)
- Ingesting user-generated content
- Testing embeddings with sample text

## Sample Application

**Sevak** (TechieDesk until 2026-09-24) is the application that shows the full capabilities of TechieRag: document library, workspaces and chat with sources, LLM settings for every provider, agents and flows, connectors, token usage, Qdrant administration. Since 2026-09-24 it lives in its own repository and consumes `TechieRag` and `TechieRag.Embedded` from NuGet exactly as any other application does. The repository is private until Sevak v0.1; the link will appear here with the first release.

A small four-platform probe app (`samples/TechieRag.Probe`, .NET MAUI for Windows, macOS, Android and iOS) is planned in this repository; see `docs/TechieRag-P2-BRD.md`.

## Documentation

For comprehensive guides on using TechieRag, see:

- **[TechieRag User Guide](docs/TechieRag-UserGuide.md)** - Complete guide for the core package
- **[TechieRag.Embedded User Guide](docs/TechieRag.Embedded-UserGuide.md)** - Guide for the self-contained embedded package

## Requirements

- `TechieRag`: .NET 8.0 or .NET 10.0; `TechieRag.Embedded`: .NET 10.0
- For `TechieRag.Embedded`: ~2.3GB disk space for the BGE-M3 model (downloaded on first use)

## License

MIT License - see [LICENSE](LICENSE) for details.

## Contributing

Contributions are welcome! Please feel free to submit a Pull Request.

## Acknowledgments

- [BGE-M3](https://huggingface.co/BAAI/bge-m3) - Multilingual embedding model
- [SQLite-vec](https://github.com/asg017/sqlite-vec) - Vector search for SQLite
- [Qdrant](https://qdrant.tech/) - Vector database
- [pgvector](https://github.com/pgvector/pgvector) - Vector extension for PostgreSQL
