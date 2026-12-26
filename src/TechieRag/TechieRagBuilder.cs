using Microsoft.Extensions.Logging;
using TechieRag.Abstractions;
using TechieRag.Llm;
using TechieRag.Models;
using TechieRag.Services;

namespace TechieRag;

public class TechieRagBuilder
{
    private readonly TechieRagConfig config = new();
    private Func<Abstractions.IEmbeddingProvider>? customEmbeddingProviderFactory;
    private Func<ILlmProvider>? customLlmProviderFactory;
    private Func<IPromptTemplate>? customPromptTemplateFactory;
    private ITokenUsageLog? customTokenUsageLog;
    private Func<IReranker>? customRerankerFactory;
    private Func<IChunker>? customChunkerFactory;
    private IToolHandler? toolHandler;
    private bool useConversationMemory;
    private ISpeechToText? speechToText;

    /// <summary>
    /// Enables audio ingestion by supplying the transcription provider to use (REQ-RAG-040).
    /// </summary>
    /// <param name="provider">The speech-to-text provider audio files are transcribed with.</param>
    /// <returns>The same builder, for chaining.</returns>
    /// <remarks>
    /// Without this, an audio file has no processor and is rejected at ingestion. Transcription is
    /// opt-in rather than on by default because every provider is either a network call or a local
    /// model download — neither is something a library should arrange behind the caller's back.
    /// </remarks>
    public TechieRagBuilder UseSpeechToText(ISpeechToText provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        speechToText = provider;
        return this;
    }

    public TechieRagBuilder UseCustomEmbeddingProvider(Func<Abstractions.IEmbeddingProvider> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        customEmbeddingProviderFactory = factory;
        return this;
    }

    public TechieRagBuilder UseEmbedding(
        EmbeddingSource source,
        string? endpoint = null,
        string? apiKey = null,
        string? model = null,
        string? modelPath = null)
    {
        config.Embedding = new EmbeddingConfig
        {
            Source = source,
            Endpoint = endpoint,
            ApiKey = apiKey,
            Model = model ?? "bge-m3",
            ModelPath = modelPath
        };
        return this;
    }

    public TechieRagBuilder UseOllama(string endpoint = "http://localhost:11434", string model = "bge-m3")
        => UseEmbedding(EmbeddingSource.Ollama, endpoint, model: model);

    public TechieRagBuilder UseLmStudio(string endpoint = "http://localhost:1234")
        => UseEmbedding(EmbeddingSource.LmStudio, endpoint);

    public TechieRagBuilder UseOnnx(string modelPath)
    {
        ArgumentNullException.ThrowIfNull(modelPath);
        return UseEmbedding(EmbeddingSource.Onnx, modelPath: modelPath);
    }

    public TechieRagBuilder UseAzureOpenAI(string endpoint, string apiKey, string model = "text-embedding-3-small")
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        ArgumentNullException.ThrowIfNull(apiKey);
        return UseEmbedding(EmbeddingSource.AzureOpenAI, endpoint, apiKey, model);
    }

    public TechieRagBuilder UseOpenAI(string apiKey, string model = "text-embedding-3-small", string endpoint = "https://api.openai.com")
    {
        ArgumentNullException.ThrowIfNull(apiKey);
        return UseEmbedding(EmbeddingSource.OpenAI, endpoint, apiKey, model);
    }

    /// <summary>
    /// Configures the builder to use a generic HTTP embedding service.
    /// </summary>
    /// <param name="endpoint">Base URL of the embedding service (e.g., http://localhost:7997).</param>
    /// <param name="apiFormat">API format to use (OpenAI, Ollama, or Simple). Default: OpenAI.</param>
    /// <param name="model">Model name to send in requests. Default: bge-m3.</param>
    /// <param name="dimensions">Vector dimensions. Default: 1024 for BGE-M3.</param>
    /// <param name="apiPath">Custom API path. If null, uses format default.</param>
    /// <param name="apiKey">Optional API key for authentication.</param>
    /// <returns>The builder instance for method chaining.</returns>
    /// <remarks>
    /// <para><b>Use Cases:</b></para>
    /// <list type="bullet">
    /// <item><description>ONNX models deployed in Docker containers</description></item>
    /// <item><description>TechieRag.Embedded exposed as a web service</description></item>
    /// <item><description>Any OpenAI-compatible embedding API</description></item>
    /// </list>
    /// <para><b>Examples:</b></para>
    /// <code>
    /// // ONNX container with OpenAI-compatible API
    /// builder.UseHttp("http://localhost:7997");
    ///
    /// // Custom path
    /// builder.UseHttp("http://localhost:7997", apiPath: "/api/embed");
    ///
    /// // Ollama-compatible format
    /// builder.UseHttp("http://localhost:11434", HttpApiFormat.Ollama);
    /// </code>
    /// </remarks>
    public TechieRagBuilder UseHttp(
        string endpoint,
        HttpApiFormat apiFormat = HttpApiFormat.OpenAI,
        string model = "bge-m3",
        int dimensions = 1024,
        string? apiPath = null,
        string? apiKey = null,
        int requestDelayMs = 100)
    {
        ArgumentNullException.ThrowIfNull(endpoint);
        config.Embedding = new EmbeddingConfig
        {
            Source = EmbeddingSource.Http,
            Endpoint = endpoint,
            ApiKey = apiKey,
            Model = model,
            Dimensions = dimensions,
            ApiFormat = apiFormat,
            ApiPath = apiPath,
            RequestDelayMs = requestDelayMs
        };
        return this;
    }

    /// <summary>
    /// Configures Cohere as the embedding provider (REQ-RAG-035).
    /// </summary>
    /// <param name="apiKey">Cohere API key.</param>
    /// <param name="model">Embedding model, default <c>embed-v4.0</c>.</param>
    /// <param name="dimensions">Vector dimensionality, default 1536.</param>
    /// <returns>The builder instance for method chaining.</returns>
    /// <remarks>Cohere's models are asymmetric; the library embeds ingested chunks as documents.</remarks>
    public TechieRagBuilder UseCohereEmbedding(string apiKey, string model = "embed-v4.0", int dimensions = 1536)
    {
        ArgumentException.ThrowIfNullOrEmpty(apiKey);
        config.Embedding = new EmbeddingConfig
        {
            Source = EmbeddingSource.Cohere,
            ApiKey = apiKey,
            Model = model,
            Dimensions = dimensions
        };
        return this;
    }

    /// <summary>
    /// Configures Voyage AI as the embedding provider (REQ-RAG-035).
    /// </summary>
    /// <param name="apiKey">Voyage API key.</param>
    /// <param name="model">Embedding model, default <c>voyage-3.5</c>.</param>
    /// <param name="dimensions">Vector dimensionality, default 1024.</param>
    /// <returns>The builder instance for method chaining.</returns>
    public TechieRagBuilder UseVoyageEmbedding(string apiKey, string model = "voyage-3.5", int dimensions = 1024)
    {
        ArgumentException.ThrowIfNullOrEmpty(apiKey);
        config.Embedding = new EmbeddingConfig
        {
            Source = EmbeddingSource.Voyage,
            ApiKey = apiKey,
            Model = model,
            Dimensions = dimensions
        };
        return this;
    }

    /// <summary>
    /// Configures Mistral as the embedding provider (REQ-RAG-035).
    /// </summary>
    /// <param name="apiKey">Mistral API key.</param>
    /// <param name="model">Embedding model, default <c>mistral-embed</c>.</param>
    /// <param name="dimensions">Vector dimensionality, default 1024.</param>
    /// <returns>The builder instance for method chaining.</returns>
    public TechieRagBuilder UseMistralEmbedding(string apiKey, string model = "mistral-embed", int dimensions = 1024)
    {
        ArgumentException.ThrowIfNullOrEmpty(apiKey);
        config.Embedding = new EmbeddingConfig
        {
            Source = EmbeddingSource.Mistral,
            ApiKey = apiKey,
            Model = model,
            Dimensions = dimensions
        };
        return this;
    }

    /// <summary>
    /// Configures Google Gemini as the embedding provider (REQ-RAG-035).
    /// </summary>
    /// <param name="apiKey">Google AI API key.</param>
    /// <param name="model">Embedding model, default <c>gemini-embedding-001</c>.</param>
    /// <param name="dimensions">Vector dimensionality, default 3072.</param>
    /// <returns>The builder instance for method chaining.</returns>
    public TechieRagBuilder UseGeminiEmbedding(string apiKey, string model = "gemini-embedding-001", int dimensions = 3072)
    {
        ArgumentException.ThrowIfNullOrEmpty(apiKey);
        config.Embedding = new EmbeddingConfig
        {
            Source = EmbeddingSource.GoogleGemini,
            ApiKey = apiKey,
            Model = model,
            Dimensions = dimensions
        };
        return this;
    }

    public TechieRagBuilder UseVectorStore(VectorStoreType type, string connectionString, string? apiKey = null)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        config.VectorStore = new VectorStoreConfig
        {
            Type = type,
            ConnectionString = connectionString,
            ApiKey = apiKey
        };
        return this;
    }

    /// <summary>Uses the SQLite vector store in the given database file.</summary>
    /// <param name="databasePath">
    /// The database file, absolute or relative, used exactly as given (REQ-RAG-122); or a SQLite connection
    /// string that names it, such as <c>"Data Source=app.db"</c>, used as it is (REQ-RAG-167, TrStudio TR-RAG-005).
    /// </param>
    /// <returns>The builder instance for method chaining.</returns>
    /// <remarks>
    /// <para>The store needs no native SQLite extension: it keeps each vector in a column and ranks by an exact
    /// cosine scan in managed code, the same on every platform. It creates two tables, <c>Documents</c> and
    /// <c>Chunks</c>.</para>
    /// <para>Before 1.3.0 a connection string was wrapped in a second <c>Data Source=</c> and opening the
    /// database failed with <c>SQLite Error 14: 'unable to open database file'</c>.</para>
    /// </remarks>
    public TechieRagBuilder UseSqliteVec(string databasePath = "techierag.db")
    {
        ArgumentNullException.ThrowIfNull(databasePath);
        return UseVectorStore(VectorStoreType.SqliteVec, VectorStores.SqliteConnectionStrings.FromPathOrConnectionString(databasePath));
    }

    /// <summary>
    /// Uses the SQLite vector store in the per-app default database (REQ-RAG-122 / BRD-182).
    /// </summary>
    /// <returns>The builder instance for method chaining.</returns>
    /// <remarks>
    /// <para>The database is <see cref="DataRoot.DefaultDatabasePath"/>: an existing <c>techierag.db</c> in
    /// the folder the app runs from is kept (with a logged warning naming that folder); otherwise
    /// <c>&lt;per-user TechieRag folder&gt;/data/&lt;app name&gt;/techierag.db</c>, created at build time.
    /// Move it with <see cref="DataRoot.Set"/> or with the model root's override.</para>
    /// <para><see cref="UseSqliteVec(string)"/> with a path keeps that path exactly as given.</para>
    /// </remarks>
    public TechieRagBuilder UseSqliteVec() => UseVectorStoreAtDefaultLocation(VectorStoreType.SqliteVec, apiKey: null);

    /// <summary>
    /// Selects a vector store type without a connection string, so a SQLite store uses the per-app
    /// default database (REQ-RAG-122).
    /// </summary>
    /// <param name="type">The vector store type.</param>
    /// <param name="apiKey">Optional API key.</param>
    /// <returns>The builder instance for method chaining.</returns>
    internal TechieRagBuilder UseVectorStoreAtDefaultLocation(VectorStoreType type, string? apiKey)
    {
        config.VectorStore = new VectorStoreConfig
        {
            Type = type,
            ApiKey = apiKey
        };
        return this;
    }

    /// <summary>Uses the PostgreSQL (pgvector) vector store.</summary>
    /// <param name="connectionString">The PostgreSQL connection string; the server needs the <c>vector</c> extension.</param>
    /// <returns>The builder instance for method chaining.</returns>
    /// <remarks>Since 1.3.0 the store is in the <c>TechieRag.PgVector</c> package, which the app must reference;
    /// without it <see cref="Build"/> throws an <see cref="InvalidOperationException"/> naming the package
    /// (REQ-RAG-168, TrStudio TR-RAG-006).</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="connectionString"/> is null.</exception>
    public TechieRagBuilder UsePgVector(string connectionString)
    {
        ArgumentNullException.ThrowIfNull(connectionString);
        return UseVectorStore(VectorStoreType.PgVector, connectionString);
    }

    /// <summary>
    /// Puts the vectors, the conversations and the workspaces in one PostgreSQL database
    /// (REQ-RAG-152 / BRD-210).
    /// </summary>
    /// <param name="connectionString">The PostgreSQL connection string; the server needs the <c>vector</c>
    /// extension available (pgvector).</param>
    /// <param name="defaultUserId">Default user for persistent conversation memory.</param>
    /// <returns>The builder instance for method chaining.</returns>
    /// <remarks>
    /// The same as <see cref="UsePgVector(string)"/> followed by
    /// <c>WithPersistence(StoreProvider.Postgres, connectionString, defaultUserId)</c>: one call, one database,
    /// so a host can offer its users a server database of their own. Each store creates its own tables
    /// on first use (<c>Documents</c>/<c>Chunks</c>, <c>TrThread</c>/<c>TrMessage</c>, <c>TrWorkspace</c>/<c>TrWorkspaceDocument</c>).
    /// Since 1.3.0 the stores are in the <c>TechieRag.PgVector</c> package, which the app must reference (REQ-RAG-168).
    /// </remarks>
    /// <exception cref="ArgumentException"><paramref name="connectionString"/> is null or empty.</exception>
    public TechieRagBuilder UsePostgres(string connectionString, string defaultUserId = "default")
    {
        ArgumentException.ThrowIfNullOrEmpty(connectionString);
        UsePgVector(connectionString);
        return WithPersistence(StoreProvider.Postgres, connectionString, defaultUserId);
    }

    /// <summary>Uses the Qdrant vector store.</summary>
    /// <param name="endpoint">The Qdrant gRPC endpoint.</param>
    /// <param name="apiKey">The Qdrant API key, or null when the server needs none.</param>
    /// <returns>The builder instance for method chaining.</returns>
    /// <remarks>Since 1.3.0 the store is in the <c>TechieRag.Qdrant</c> package, which the app must reference;
    /// without it <see cref="Build"/> throws an <see cref="InvalidOperationException"/> naming the package (REQ-RAG-168).</remarks>
    public TechieRagBuilder UseQdrant(string endpoint = "http://localhost:6334", string? apiKey = null)
        => UseVectorStore(VectorStoreType.Qdrant, endpoint, apiKey);

    public TechieRagBuilder WithChunkSize(int size, int overlap = 50)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);
        ArgumentOutOfRangeException.ThrowIfNegative(overlap);
        config.Processing.DefaultChunkSize = size;
        config.Processing.DefaultChunkOverlap = overlap;
        return this;
    }

    public TechieRagBuilder WithLogging(ILoggerFactory loggerFactory)
    {
        ArgumentNullException.ThrowIfNull(loggerFactory);
        config.LoggerFactory = loggerFactory;
        return this;
    }

    public TechieRagBuilder WithTelemetry(bool enabled = true)
    {
        config.EnableTelemetry = enabled;
        return this;
    }

    // === NEW: LLM Provider Configuration ===

    /// <summary>
    /// Configures the LLM provider with full control over all settings.
    /// </summary>
    public TechieRagBuilder UseLlm(LlmSource source, string? endpoint = null, string? apiKey = null,
        string? model = null, float temperature = 0.7f, int maxTokens = 2048)
    {
        config.Llm = new LlmConfig
        {
            Source = source,
            Endpoint = endpoint,
            ApiKey = apiKey,
            Model = model ?? string.Empty,
            Temperature = temperature,
            MaxTokens = maxTokens
        };
        return this;
    }

    /// <summary>
    /// Configures Ollama as the LLM provider.
    /// </summary>
    public TechieRagBuilder UseOllamaLlm(string endpoint = "http://localhost:11434", string model = "llama3.2")
        => UseLlm(LlmSource.Ollama, endpoint, model: model);

    /// <summary>
    /// Configures LM Studio as the LLM provider.
    /// </summary>
    public TechieRagBuilder UseLmStudioLlm(string endpoint = "http://localhost:1234", string? model = null)
        => UseLlm(LlmSource.LmStudio, endpoint, model: model ?? "default");

    /// <summary>
    /// Configures an OpenAI-compatible REST API as the LLM provider.
    /// </summary>
    public TechieRagBuilder UseOpenAICompatibleLlm(string endpoint, string apiKey, string model = "gpt-4o")
        => UseLlm(LlmSource.OpenAICompatible, endpoint, apiKey, model);

    /// <summary>
    /// Configures an OpenAI-compatible REST API that needs extra request headers (REQ-RAG-109).
    /// </summary>
    /// <param name="endpoint">The base endpoint, e.g. <c>https://opencode.ai/zen/go/v1</c>.</param>
    /// <param name="apiKey">The API key.</param>
    /// <param name="model">The model id.</param>
    /// <param name="headers">Headers sent on every request, e.g. <c>User-Agent</c>; null for none.</param>
    /// <param name="sessionHeader">The header that carries <see cref="LlmCompletionOptions.SessionId"/>,
    /// e.g. <c>x-opencode-session</c>; null for none.</param>
    /// <returns>The builder instance for method chaining.</returns>
    /// <remarks>For OpenCode Go, <c>UseConnectorLlm("opencode-go", key, model)</c> sets the session header itself.</remarks>
    public TechieRagBuilder UseOpenAICompatibleLlm(
        string endpoint,
        string apiKey,
        string model,
        IReadOnlyDictionary<string, string>? headers,
        string? sessionHeader = null)
    {
        UseLlm(LlmSource.OpenAICompatible, endpoint, apiKey, model);
        config.Llm.SessionHeader = sessionHeader;
        if (headers is not null)
        {
            config.Llm.Headers = new Dictionary<string, string>(headers, StringComparer.OrdinalIgnoreCase);
        }

        return this;
    }

    /// <summary>
    /// Configures Azure AI Foundry as the LLM provider.
    /// </summary>
    public TechieRagBuilder UseAzureAIFoundryLlm(string endpoint, string apiKey, string model,
        string apiVersion = "2024-12-01-preview")
    {
        config.Llm = new LlmConfig
        {
            Source = LlmSource.AzureAIFoundry,
            Endpoint = endpoint,
            ApiKey = apiKey,
            Model = model,
            ApiVersion = apiVersion
        };
        return this;
    }

    /// <summary>
    /// Configures Google Gemini as the LLM provider.
    /// </summary>
    public TechieRagBuilder UseGeminiLlm(string apiKey, string model = "gemini-2.0-flash")
        => UseLlm(LlmSource.GoogleGemini, "https://generativelanguage.googleapis.com", apiKey, model);

    /// <summary>
    /// Configures Anthropic Claude as the LLM provider.
    /// </summary>
    public TechieRagBuilder UseAnthropicLlm(string apiKey, string model = "claude-sonnet-4-5-20250929")
        => UseLlm(LlmSource.Anthropic, "https://api.anthropic.com", apiKey, model);

    /// <summary>
    /// Configures a named LLM connector from <see cref="LlmConnectorCatalog"/> (REQ-RAG-034).
    /// </summary>
    /// <param name="connectorName">The connector key, e.g. <c>groq</c>, <c>deepseek</c>, <c>openrouter</c>.</param>
    /// <param name="apiKey">The API key; may be null or empty for local runtimes.</param>
    /// <param name="model">The model id, or null to use the connector's default model.</param>
    /// <returns>The builder instance for method chaining.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the connector name is unknown, or when
    /// it has no default model and none was supplied.</exception>
    /// <remarks>Saves memorising base URLs. A service the catalog does not list still works through
    /// <see cref="UseOpenAICompatibleLlm"/> with an explicit endpoint.</remarks>
    public TechieRagBuilder UseConnectorLlm(string connectorName, string? apiKey = null, string? model = null)
    {
        var connector = LlmConnectorCatalog.Require(connectorName);
        var modelId = model ?? connector.DefaultModel
            ?? throw new InvalidOperationException(
                $"Connector '{connector.Name}' serves models from several vendors and has no default; pass an explicit model.");

        return ApplyRoute(new ModelRoute(connector, modelId), apiKey);
    }

    /// <summary>
    /// Configures the LLM by model name, routing to whichever service serves it (REQ-RAG-034).
    /// </summary>
    /// <param name="modelName">A bare model name such as <c>claude-sonnet-4-5</c>, or an explicit
    /// <c>connector/model</c> such as <c>groq/llama-3.3-70b-versatile</c>.</param>
    /// <param name="apiKey">The API key for the resolved service.</param>
    /// <returns>The builder instance for method chaining.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the model name does not identify one
    /// service; open-weight names are served by several providers and must be qualified.</exception>
    /// <remarks>Lets an application persist one string — the model — instead of keeping a provider
    /// enum, an endpoint and a model name in agreement.</remarks>
    public TechieRagBuilder UseLlmForModel(string modelName, string? apiKey = null)
        => ApplyRoute(ModelRouter.Require(modelName), apiKey);

    /// <summary>
    /// Configures the LLM by model name at the given endpoint, e.g. the app's Base URL for an
    /// <c>openai-compatible/&lt;model&gt;</c> or <c>anthropic-compatible/&lt;model&gt;</c> route (REQ-RAG-130).
    /// </summary>
    /// <param name="modelName">A model name or route; an endpoint written on it (<c>…@https://host</c>) wins.</param>
    /// <param name="apiKey">The API key for the service, or null for one that needs none.</param>
    /// <param name="endpoint">The service's base URL in place of the connector's; null keeps it.</param>
    /// <returns>The builder instance for method chaining.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the model name does not identify one service.</exception>
    /// <exception cref="ArgumentException">Thrown when <paramref name="endpoint"/> is not an absolute http or https URL.</exception>
    /// <example>
    /// <code>builder.UseLlmForModel("anthropic-compatible/glm-4.6", zaiKey, "https://api.z.ai/api/anthropic");</code>
    /// </example>
    public TechieRagBuilder UseLlmForModel(string modelName, string? apiKey, string? endpoint)
        => ApplyRoute(LlmProviderFactory.WithEndpoint(ModelRouter.Require(modelName), endpoint), apiKey);

    private TechieRagBuilder ApplyRoute(ModelRoute route, string? apiKey)
    {
        config.Llm = new LlmConfig
        {
            Source = route.Source,
            Endpoint = route.Endpoint,
            ApiKey = apiKey,
            Model = route.ModelId,
            Connector = route.Connector.Name
        };
        return this;
    }

    /// <summary>
    /// Configures a custom LLM provider implementation.
    /// </summary>
    public TechieRagBuilder UseCustomLlmProvider(Func<ILlmProvider> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        customLlmProviderFactory = factory;
        return this;
    }

    /// <summary>
    /// Uses the signed-in user's ChatGPT subscription as the LLM, through OpenAI's device-code sign-in
    /// instead of an API key (REQ-RAG-069 / BRD-112).
    /// </summary>
    /// <param name="signInCallback">Called with the sign-in page and one-time code when the user must
    /// sign in. The host opens the page in a browser (or shows it with the code) and returns; the library
    /// waits for the authorisation. Called on the first model call, or on
    /// <see cref="ChatGptSubscriptionLlmProvider.SignInAsync"/>, and again only if the session is refused.
    /// It may throw when it cannot show the prompt now (e.g. during a model turn); the call then fails with
    /// <see cref="SubscriptionSignInException.CodeSignInRequired"/>.</param>
    /// <param name="options">Model, session store and endpoints; null uses the defaults (model
    /// <c>gpt-6-luna</c>, in-memory session).</param>
    /// <returns>The builder instance for method chaining.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="signInCallback"/> is null.</exception>
    /// <remarks>
    /// <para>Persist the session across restarts by setting <see cref="ChatGptSubscriptionOptions.SessionStore"/>
    /// to an <see cref="ISubscriptionSessionStore"/> over the platform's secure store.</para>
    /// <para>OpenAI's terms for this, as checked, are in <see cref="LlmConnectorCatalog"/> under
    /// <c>chatgpt-subscription</c>; show them before sign-in. Vendors whose terms do not permit subscription
    /// sign-in have no method.</para>
    /// </remarks>
    public TechieRagBuilder UseChatGptSubscriptionLlm(
        Func<Models.SubscriptionSignInPrompt, CancellationToken, Task> signInCallback,
        ChatGptSubscriptionOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(signInCallback);

        var providerOptions = options ?? new ChatGptSubscriptionOptions();
        config.Llm = new LlmConfig
        {
            Source = LlmSource.Subscription,
            Model = providerOptions.Model,
            Connector = SubscriptionConnectorRows.ChatGptName
        };
        customLlmProviderFactory = () => new ChatGptSubscriptionLlmProvider(
            signInCallback,
            providerOptions,
            config.LoggerFactory?.CreateLogger<ChatGptSubscriptionLlmProvider>(),
            config.Llm.RequestTimeout)
        {
            Route = $"{SubscriptionConnectorRows.ChatGptName}/{providerOptions.Model}"
        };
        return this;
    }

    /// <summary>
    /// Configures a fallback LLM provider that activates when the primary provider fails.
    /// </summary>
    public TechieRagBuilder WithFallbackLlm(Action<LlmConfig> configure)
    {
        config.LlmFallback = new LlmConfig();
        configure(config.LlmFallback);
        return this;
    }

    /// <summary>
    /// Sets the keys of sections already configured, without changing anything else (REQ-FN-066 / BRD-159).
    /// </summary>
    /// <param name="llm">The LLM key, or null to leave it.</param>
    /// <param name="embedding">The embedding provider key, or null to leave it.</param>
    /// <param name="vectorStore">The vector store key, or null to leave it.</param>
    /// <param name="rerank">The API reranker key, or null to leave it.</param>
    /// <param name="llmFallback">The fallback LLM key, or null to leave it.</param>
    /// <returns>The builder instance for method chaining.</returns>
    /// <exception cref="InvalidOperationException"><paramref name="llmFallback"/> is given and no fallback LLM is configured.</exception>
    /// <remarks>Keys are injected only through code: an <c>IConfiguration</c> section supplies the rest and
    /// this call, in <c>AddTechieRag(section, rag => rag.WithApiKeys(...))</c>, supplies the keys.</remarks>
    public TechieRagBuilder WithApiKeys(
        string? llm = null,
        string? embedding = null,
        string? vectorStore = null,
        string? rerank = null,
        string? llmFallback = null)
    {
        if (llm is not null) config.Llm.ApiKey = llm;
        if (embedding is not null) config.Embedding.ApiKey = embedding;
        if (vectorStore is not null) config.VectorStore.ApiKey = vectorStore;
        if (rerank is not null) config.Rerank.ApiKey = rerank;
        if (llmFallback is not null)
        {
            (config.LlmFallback ?? throw new InvalidOperationException("No fallback LLM is configured to take a key."))
                .ApiKey = llmFallback;
        }

        return this;
    }

    /// <summary>
    /// Sets the extra request headers of the configured OpenAI-compatible LLM (REQ-RAG-109, REQ-FN-066).
    /// </summary>
    /// <param name="headers">Headers sent on every request; one named here replaces the library's own value.</param>
    /// <returns>The builder instance for method chaining.</returns>
    /// <remarks>Headers can carry secrets, so like keys they come only through code.</remarks>
    public TechieRagBuilder WithLlmHeaders(IReadOnlyDictionary<string, string> headers)
    {
        ArgumentNullException.ThrowIfNull(headers);
        config.Llm.Headers = new Dictionary<string, string>(headers, StringComparer.OrdinalIgnoreCase);
        return this;
    }

    /// <summary>
    /// Configures token usage tracking and budgets.
    /// </summary>
    public TechieRagBuilder WithUsageTracking(Action<UsageTrackingConfig>? configure = null)
    {
        config.UsageTracking.Enabled = true;
        configure?.Invoke(config.UsageTracking);
        return this;
    }

    /// <summary>
    /// Enables optional conversation memory for multi-turn chat.
    /// </summary>
    public TechieRagBuilder WithConversationMemory()
    {
        useConversationMemory = true;
        return this;
    }

    /// <summary>
    /// Configures the RAG prompt template.
    /// </summary>
    public TechieRagBuilder WithPromptTemplate(string? systemPrompt = null, string? contextTemplate = null)
    {
        if (systemPrompt != null) config.Prompt.SystemPrompt = systemPrompt;
        if (contextTemplate != null) config.Prompt.ContextChunkTemplate = contextTemplate;
        return this;
    }

    /// <summary>
    /// Provides a custom IPromptTemplate implementation.
    /// </summary>
    public TechieRagBuilder WithCustomPromptTemplate(Func<IPromptTemplate> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        customPromptTemplateFactory = factory;
        return this;
    }

    /// <summary>
    /// Configures retry and resilience behavior for LLM calls.
    /// </summary>
    public TechieRagBuilder WithResilience(Action<ResilienceConfig>? configure = null)
    {
        configure?.Invoke(config.Resilience);
        return this;
    }

    /// <summary>
    /// Registers a tool handler for function calling with the agent loop.
    /// </summary>
    public TechieRagBuilder WithToolHandler(IToolHandler handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        toolHandler = handler;
        return this;
    }

    /// <summary>
    /// Registers individual tool functions for the agent loop.
    /// </summary>
    public TechieRagBuilder WithTools(Action<ToolRegistry> configure)
    {
        ArgumentNullException.ThrowIfNull(configure);
        var registry = new ToolRegistry();
        configure(registry);
        toolHandler = registry;
        return this;
    }

    // === NEW: Reranking, chunking, persistence, and pricing configuration ===

    /// <summary>
    /// Enables the rerank stage using a built-in API reranker (Cohere or Jina).
    /// </summary>
    /// <param name="source">The reranker source (Cohere or Jina).</param>
    /// <param name="apiKey">API key for the rerank service.</param>
    /// <param name="model">Optional model name override (defaults per source).</param>
    /// <param name="endpoint">Optional endpoint override.</param>
    /// <param name="topN">How many results the reranker returns (0 = same as requested topK).</param>
    /// <param name="candidateCount">How many vector search candidates are fetched for reranking.</param>
    /// <returns>The builder instance for method chaining.</returns>
    public TechieRagBuilder WithReranker(
        RerankSource source,
        string apiKey,
        string? model = null,
        string? endpoint = null,
        int topN = 0,
        int candidateCount = 20)
    {
        ArgumentException.ThrowIfNullOrEmpty(apiKey);
        config.Rerank = new RerankConfig
        {
            Enabled = true,
            Source = source,
            ApiKey = apiKey,
            Model = model,
            Endpoint = endpoint,
            TopN = topN,
            CandidateCount = candidateCount
        };
        return this;
    }

    /// <summary>
    /// Enables the rerank stage using a custom IReranker implementation
    /// (e.g. the local ONNX cross-encoder from the TechieRag.Embedded package).
    /// </summary>
    /// <param name="factory">Factory that creates the reranker.</param>
    /// <param name="topN">How many results the reranker returns (0 = same as requested topK).</param>
    /// <param name="candidateCount">How many vector search candidates are fetched for reranking.</param>
    /// <returns>The builder instance for method chaining.</returns>
    public TechieRagBuilder WithReranker(Func<IReranker> factory, int topN = 0, int candidateCount = 20)
    {
        ArgumentNullException.ThrowIfNull(factory);
        customRerankerFactory = factory;
        config.Rerank.Enabled = true;
        config.Rerank.Source = RerankSource.Custom;
        config.Rerank.TopN = topN;
        config.Rerank.CandidateCount = candidateCount;
        return this;
    }

    /// <summary>
    /// Sets whether the rerank stage runs by default for searches that do not specify
    /// <see cref="Models.SearchOptions.Rerank"/>.
    /// </summary>
    /// <param name="enabled">True to rerank by default; false to rerank only when a caller
    /// (or a workspace) opts in.</param>
    /// <returns>The builder instance for method chaining.</returns>
    /// <remarks>
    /// <para><b>Purpose:</b> REQ-RAG-047. <c>WithReranker</c> turns reranking on globally as a
    /// convenience. Call this afterwards with <c>false</c> to keep the reranker instance available
    /// for per-call and per-workspace opt-in while leaving the global default off.</para>
    /// </remarks>
    public TechieRagBuilder WithRerankEnabledByDefault(bool enabled)
    {
        config.Rerank.Enabled = enabled;
        return this;
    }

    /// <summary>
    /// Selects the chunking strategy used during ingestion.
    /// </summary>
    /// <param name="strategy">The chunking strategy (Recursive, Token, Markdown, or Sentence).</param>
    /// <returns>The builder instance for method chaining.</returns>
    public TechieRagBuilder WithChunking(ChunkingStrategy strategy)
    {
        config.Processing.ChunkingStrategy = strategy;
        return this;
    }

    /// <summary>
    /// Provides a custom IChunker implementation used during ingestion.
    /// </summary>
    /// <param name="factory">Factory that creates the chunker.</param>
    /// <returns>The builder instance for method chaining.</returns>
    public TechieRagBuilder WithCustomChunker(Func<IChunker> factory)
    {
        ArgumentNullException.ThrowIfNull(factory);
        customChunkerFactory = factory;
        return this;
    }

    /// <summary>
    /// Enables relational persistence for conversation threads and workspaces
    /// (TrThread, TrMessage, TrWorkspace, TrWorkspaceDocument tables — self-created).
    /// </summary>
    /// <param name="provider">The persistence provider (Sqlite or Postgres).</param>
    /// <param name="connectionString">
    /// The database connection string; null uses the per-app default database
    /// (<see cref="DataRoot.DefaultDatabasePath"/>, the same one <see cref="UseSqliteVec()"/> uses), which only
    /// SQLite has (REQ-RAG-122 / BRD-182).
    /// </param>
    /// <param name="defaultUserId">Default user for persistent conversation memory.</param>
    /// <returns>The builder instance for method chaining.</returns>
    /// <remarks>
    /// One method takes both the connection string and the user, so a two-argument call
    /// <c>WithPersistence(provider, "Data Source=…")</c> always means a connection string. To name only a user
    /// with the default database, name the argument: <c>WithPersistence(StoreProvider.Sqlite, defaultUserId: "alice")</c>
    /// (Sevak TR-RAG-049: 1.1.2's <c>WithPersistence(provider, defaultUserId)</c> overload captured existing
    /// two-argument calls and was removed in 1.1.3).
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// <paramref name="connectionString"/> is empty, or it is null and <paramref name="provider"/> is not
    /// <see cref="StoreProvider.Sqlite"/>.
    /// </exception>
    public TechieRagBuilder WithPersistence(StoreProvider provider, string? connectionString = null, string defaultUserId = "default")
    {
        if (connectionString is null)
        {
            if (provider != StoreProvider.Sqlite)
            {
                throw new ArgumentException("Only SQLite has a default database; pass a connection string for any other provider.", nameof(provider));
            }
        }
        else
        {
            ArgumentException.ThrowIfNullOrEmpty(connectionString);
        }

        config.Persistence = new PersistenceConfig
        {
            Provider = provider,
            ConnectionString = connectionString,
            DefaultUserId = defaultUserId
        };
        return this;
    }

    /// <summary>
    /// Enables SQLite persistence in the per-app default database, for the default user (REQ-RAG-122).
    /// </summary>
    /// <param name="provider">Must be <see cref="StoreProvider.Sqlite"/>.</param>
    /// <returns>The builder instance for method chaining.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="provider"/> is not <see cref="StoreProvider.Sqlite"/>.</exception>
    public TechieRagBuilder WithPersistence(StoreProvider provider) => WithPersistence(provider, connectionString: null);

    /// <summary>
    /// Writes every token usage to <paramref name="usageLog"/>, so <c>GetUsageByDay</c> and
    /// <c>GetUsageByMonth</c> include usage from before a restart (REQ-RAG-162, Sevak TR-RAG-059).
    /// </summary>
    /// <param name="usageLog">The log, for example a <see cref="Persistence.SqliteTokenUsageLog"/>.</param>
    /// <returns>The builder instance for method chaining.</returns>
    /// <remarks>Not needed with <c>WithPersistence</c>, which keeps usage in the same database by default.</remarks>
    public TechieRagBuilder WithTokenUsageLog(ITokenUsageLog usageLog)
    {
        ArgumentNullException.ThrowIfNull(usageLog);
        customTokenUsageLog = usageLog;
        return this;
    }

    /// <summary>
    /// Sets or overrides the cost-estimation pricing for a model.
    /// </summary>
    /// <param name="modelName">The model name (matched case-insensitively and by substring).</param>
    /// <param name="inputPerMillionUsd">Input token price per one million tokens in USD.</param>
    /// <param name="outputPerMillionUsd">Output token price per one million tokens in USD.</param>
    /// <returns>The builder instance for method chaining.</returns>
    public TechieRagBuilder WithModelPricing(string modelName, decimal inputPerMillionUsd, decimal outputPerMillionUsd)
    {
        ArgumentException.ThrowIfNullOrEmpty(modelName);
        config.UsageTracking.Pricing[modelName] = new Models.ModelPricing
        {
            InputPerMillionUsd = inputPerMillionUsd,
            OutputPerMillionUsd = outputPerMillionUsd
        };
        return this;
    }

    public ITechieRag Build()
    {
        // The embedder is built first so the store's vector width is the one the embedder actually
        // produces (REQ-RAG-106 / BRD-158); a 1536- or 3072-dimension model against a store fixed at
        // 1024 fails on the first upsert.
        var embeddingProvider = CreateEmbeddingProvider();
        var vectorStore = CreateVectorStore(embeddingProvider);
        var processors = CreateProcessors();
        var logger = config.LoggerFactory?.CreateLogger<TechieRagClient>()
            ?? Microsoft.Extensions.Logging.Abstractions.NullLogger<TechieRagClient>.Instance;

        // Create LLM provider (if configured)
        ILlmProvider? llmProvider = null;
        if (config.Llm.Source != LlmSource.None || customLlmProviderFactory != null)
        {
            llmProvider = CreateLlmProvider();

            // Wrap with retry handler
            llmProvider = new RetryHandler(llmProvider, config.Resilience,
                config.LoggerFactory?.CreateLogger<RetryHandler>());

            // Wrap with fallback (if configured)
            if (config.LlmFallback is not null && config.LlmFallback.Source != LlmSource.None)
            {
                var fallbackProvider = CreateLlmProviderFromConfig(config.LlmFallback);
                llmProvider = new FallbackLlmHandler(llmProvider, fallbackProvider,
                    config.LoggerFactory?.CreateLogger<FallbackLlmHandler>());
            }
        }

        // Create token tracker
        ITokenTracker? tokenTracker = null;
        if (config.UsageTracking.Enabled)
        {
            tokenTracker = new TokenUsageTracker(config.UsageTracking, CreateTokenUsageLog());
            if (llmProvider != null)
            {
                llmProvider.OnCompletionCompleted += (_, args) => tokenTracker.RecordUsage(args.Usage ?? new Models.TokenUsage
                {
                    InputTokens = args.InputTokens,
                    OutputTokens = args.OutputTokens,
                    ModelName = args.ModelName,
                    ProviderName = args.ProviderName
                });
            }
        }

        // Create persistence stores (if configured)
        IConversationStore? conversationStore = CreateConversationStore();
        IWorkspaceStore? workspaceStore = CreateWorkspaceStore();

        // Create conversation memory (persistent when a conversation store is available)
        IConversationMemory? conversationMemory = useConversationMemory
            ? conversationStore is not null
                ? new DbConversationMemory(conversationStore, config.Persistence.DefaultUserId)
                : new InMemoryConversationMemory()
            : null;

        // Create prompt template
        IPromptTemplate promptTemplate = customPromptTemplateFactory?.Invoke()
            ?? new PromptTemplateEngine(config.Prompt, config.LoggerFactory?.CreateLogger<PromptTemplateEngine>());

        // Create reranker (if configured)
        var reranker = CreateReranker();

        // Create chunker
        var chunker = customChunkerFactory?.Invoke() ?? CreateChunkerFromStrategy(config.Processing.ChunkingStrategy);

        return new TechieRagClient(vectorStore, embeddingProvider, processors, config, logger,
            llmProvider, tokenTracker, conversationMemory, promptTemplate,
            reranker, chunker, conversationStore, workspaceStore);
    }

    /// <summary>
    /// Creates the configured reranker, or null when no reranker source is usable.
    /// </summary>
    /// <returns>The reranker instance, or null.</returns>
    /// <remarks>
    /// <para><b>REQ-RAG-047:</b> The reranker is now built whenever a usable source is configured,
    /// regardless of <c>Rerank.Enabled</c>. <c>Enabled</c> is the <i>default</i> for calls that do
    /// not pass <see cref="Models.SearchOptions.Rerank"/>; a workspace with
    /// <c>RerankEnabled = true</c> must still be able to rerank while the global default is off,
    /// which is impossible if no instance exists.</para>
    /// <para><b>Back-compat:</b> A source configured without the credentials it needs still yields
    /// null rather than throwing, unless <c>Rerank.Enabled</c> is set — matching the old behaviour
    /// for callers that only half-configured the section.</para>
    /// </remarks>
    internal IReranker? CreateReranker()
    {
        if (customRerankerFactory is not null)
            return customRerankerFactory();

        if (config.Rerank.Source is RerankSource.None or RerankSource.Custom)
            return null;

        if (config.Rerank.Source is RerankSource.LocalOnnx)
        {
            return config.Rerank.Enabled
                ? throw new InvalidOperationException(
                    "RerankSource.LocalOnnx requires the TechieRag.Embedded package. " +
                    "Install the package and use .WithReranker(() => new OnnxCrossEncoderReranker(...)).")
                : null;
        }

        return CreateApiReranker();
    }

    /// <summary>
    /// Creates the configured API reranker (Cohere or Jina).
    /// </summary>
    /// <returns>The reranker instance, or null when no API key is configured and the global
    /// rerank default is off.</returns>
    private IReranker? CreateApiReranker()
    {
        if (string.IsNullOrEmpty(config.Rerank.ApiKey))
        {
            return config.Rerank.Enabled
                ? throw new InvalidOperationException($"ApiKey is required for the {config.Rerank.Source} reranker.")
                : null;
        }

        return config.Rerank.Source switch
        {
            RerankSource.Cohere => new Reranking.CohereReranker(
                config.Rerank.ApiKey,
                config.Rerank.Model ?? "rerank-v3.5",
                config.Rerank.Endpoint,
                config.LoggerFactory?.CreateLogger<Reranking.CohereReranker>()),

            RerankSource.Jina => new Reranking.JinaReranker(
                config.Rerank.ApiKey,
                config.Rerank.Model ?? "jina-reranker-v2-base-multilingual",
                config.Rerank.Endpoint,
                config.LoggerFactory?.CreateLogger<Reranking.JinaReranker>()),

            _ => throw new InvalidOperationException($"Unsupported reranker source: {config.Rerank.Source}")
        };
    }

    /// <summary>
    /// Creates the chunker for the given strategy.
    /// </summary>
    internal static IChunker CreateChunkerFromStrategy(ChunkingStrategy strategy) => strategy switch
    {
        ChunkingStrategy.Recursive => Processors.Chunking.RecursiveChunker.Instance,
        ChunkingStrategy.Token => new Processors.Chunking.TokenChunker(),
        ChunkingStrategy.Markdown => new Processors.Chunking.MarkdownChunker(),
        ChunkingStrategy.Sentence => new Processors.Chunking.SentenceChunker(),
        _ => Processors.Chunking.RecursiveChunker.Instance
    };

    private IConversationStore? CreateConversationStore() => config.Persistence.Provider switch
    {
        StoreProvider.None => null,
        StoreProvider.Sqlite => new Persistence.SqliteConversationStore(RequirePersistenceConnectionString()),
        StoreProvider.Postgres => VectorStores.StorePackages.Require(
            () => VectorStores.StorePackages.PostgresConversationStore, VectorStores.StorePackages.PgVectorPackage, "The PostgreSQL conversation store")(RequirePersistenceConnectionString()),
        _ => throw new InvalidOperationException($"Unsupported persistence provider: {config.Persistence.Provider}")
    };

    /// <summary>
    /// The durable usage log: the one a host supplied, else the persistence database's <c>TrTokenUsage</c>
    /// table when persistence is set and <see cref="UsageTrackingConfig.PersistUsage"/> is on (REQ-RAG-162).
    /// </summary>
    /// <returns>The log, or null when usage stays in the session.</returns>
    private ITokenUsageLog? CreateTokenUsageLog()
    {
        if (customTokenUsageLog is not null)
        {
            return customTokenUsageLog;
        }

        if (!config.UsageTracking.PersistUsage)
        {
            return null;
        }

        return config.Persistence.Provider switch
        {
            StoreProvider.Sqlite => new Persistence.SqliteTokenUsageLog(RequirePersistenceConnectionString()),
            StoreProvider.Postgres => VectorStores.StorePackages.Require(
                () => VectorStores.StorePackages.PostgresTokenUsageLog, VectorStores.StorePackages.PgVectorPackage, "The PostgreSQL token-usage log")(RequirePersistenceConnectionString()),
            _ => null
        };
    }

    private IWorkspaceStore? CreateWorkspaceStore() => config.Persistence.Provider switch
    {
        StoreProvider.None => null,
        StoreProvider.Sqlite => new Persistence.SqliteWorkspaceStore(RequirePersistenceConnectionString()),
        StoreProvider.Postgres => VectorStores.StorePackages.Require(
            () => VectorStores.StorePackages.PostgresWorkspaceStore, VectorStores.StorePackages.PgVectorPackage, "The PostgreSQL workspace store")(RequirePersistenceConnectionString()),
        _ => throw new InvalidOperationException($"Unsupported persistence provider: {config.Persistence.Provider}")
    };

    private string RequirePersistenceConnectionString()
    {
        if (!string.IsNullOrEmpty(config.Persistence.ConnectionString))
        {
            return config.Persistence.ConnectionString;
        }

        // REQ-RAG-122: SQLite with no connection string uses the per-app default database.
        if (config.Persistence.Provider == StoreProvider.Sqlite)
        {
            return DataRoot.ResolveDefaultConnectionString(config.LoggerFactory?.CreateLogger(typeof(DataRoot).FullName!));
        }

        throw new InvalidOperationException("Persistence.ConnectionString is required when a persistence provider is configured.");
    }

    /// <summary>
    /// Creates the configured LLM provider.
    /// </summary>
    internal ILlmProvider CreateLlmProvider()
    {
        if (customLlmProviderFactory != null)
            return customLlmProviderFactory();

        return CreateLlmProviderFromConfig(config.Llm);
    }

    /// <summary>
    /// Creates an LLM provider from the given config (used for primary and fallback).
    /// </summary>
    internal ILlmProvider CreateLlmProviderFromConfig(LlmConfig llmConfig)
    {
        // REQ-RAG-034: a named connector supplies the endpoint and the provider implementation when
        // configuration did not spell them out. An explicit endpoint always wins, so a proxied or
        // self-hosted deployment of the same service still overrides the catalog.
        var connector = LlmConnectorCatalog.Find(llmConfig.Connector);

        // REQ-RAG-130: a generic connector stands for any service of its wire format, so it has no endpoint of
        // its own; without one from configuration the Anthropic provider would fall back to api.anthropic.com.
        if (connector is { RequiresEndpoint: true } && string.IsNullOrEmpty(llmConfig.Endpoint))
        {
            throw LlmProviderFactory.EndpointRequired(connector, llmConfig.Model);
        }

        if (connector is not null && string.IsNullOrEmpty(llmConfig.Endpoint))
        {
            llmConfig = new LlmConfig
            {
                Source = connector.Source,
                Endpoint = connector.Endpoint,
                ApiKey = llmConfig.ApiKey,
                Model = string.IsNullOrEmpty(llmConfig.Model) ? connector.DefaultModel ?? string.Empty : llmConfig.Model,
                Temperature = llmConfig.Temperature,
                MaxTokens = llmConfig.MaxTokens,
                ApiVersion = llmConfig.ApiVersion,
                ProjectId = llmConfig.ProjectId,
                MaxContextTokens = llmConfig.MaxContextTokens,
                Connector = llmConfig.Connector,
                Headers = llmConfig.Headers,
                SessionHeader = llmConfig.SessionHeader
            };
        }

        // REQ-RAG-109: a service that reads a per-conversation session id names its header in the catalog.
        var sessionHeader = llmConfig.SessionHeader ?? connector?.SessionHeader;

        // A connector named with an explicit endpoint and no source still takes the connector's wire format.
        var source = llmConfig.Source == LlmSource.None && connector is not null ? connector.Source : llmConfig.Source;

        return source switch
        {
            // REQ-RAG-064: the in-process model of TechieRag.Local; no endpoint, no key.
            LlmSource.Local => LocalLlmProviderRegistry.Create(llmConfig.Model, config.LoggerFactory),

            LlmSource.Ollama => new OllamaLlmProvider(
                llmConfig.Endpoint ?? "http://localhost:11434",
                llmConfig.Model,
                config.LoggerFactory?.CreateLogger<OllamaLlmProvider>(),
                llmConfig.MaxContextTokens,
                llmConfig.RequestTimeout)
            {
                Route = connector is not null ? $"{connector.Name}/{llmConfig.Model}" : null
            },

            LlmSource.LmStudio => new LmStudioLlmProvider(
                llmConfig.Endpoint ?? "http://localhost:1234",
                llmConfig.Model,
                config.LoggerFactory?.CreateLogger<LmStudioLlmProvider>(),
                llmConfig.RequestTimeout)
            {
                Route = connector is not null ? $"{connector.Name}/{llmConfig.Model}" : null
            },

            LlmSource.OpenAICompatible => new OpenAICompatibleLlmProvider(
                llmConfig.Endpoint ?? throw new InvalidOperationException("Endpoint is required for OpenAI-compatible LLM provider."),
                llmConfig.ApiKey ?? string.Empty,
                llmConfig.Model,
                llmConfig.Headers,
                sessionHeader,
                config.LoggerFactory?.CreateLogger<OpenAICompatibleLlmProvider>(),
                llmConfig.RequestTimeout)
            {
                // REQ-RAG-131: e.g. Venice's switch for its own system prompt.
                BodyFields = connector?.RequestBodyFields,
                Route = connector is not null ? $"{connector.Name}/{llmConfig.Model}" : null,
                ReasoningControlStyle = connector?.Name.Equals(LlmConnectorCatalog.VeniceName, StringComparison.OrdinalIgnoreCase) == true
                    ? ReasoningControlStyle.Venice
                    : ReasoningControlStyle.Default
            },

            LlmSource.AzureAIFoundry => new AzureAIFoundryLlmProvider(
                llmConfig.Endpoint ?? throw new InvalidOperationException("Endpoint is required for Azure AI Foundry LLM provider."),
                llmConfig.ApiKey ?? throw new InvalidOperationException("ApiKey is required for Azure AI Foundry LLM provider."),
                llmConfig.Model,
                llmConfig.ApiVersion ?? "2024-12-01-preview",
                config.LoggerFactory?.CreateLogger<AzureAIFoundryLlmProvider>(),
                llmConfig.RequestTimeout)
            {
                Route = connector is not null ? $"{connector.Name}/{llmConfig.Model}" : null
            },

            LlmSource.GoogleGemini => new GoogleGeminiLlmProvider(
                llmConfig.ApiKey ?? throw new InvalidOperationException("ApiKey is required for Google Gemini LLM provider."),
                llmConfig.Model,
                llmConfig.Endpoint,
                config.LoggerFactory?.CreateLogger<GoogleGeminiLlmProvider>(),
                llmConfig.RequestTimeout)
            {
                Route = connector is not null ? $"{connector.Name}/{llmConfig.Model}" : null
            },

            LlmSource.Anthropic => new AnthropicLlmProvider(
                llmConfig.ApiKey ?? throw new InvalidOperationException("ApiKey is required for Anthropic LLM provider."),
                llmConfig.Model,
                llmConfig.Endpoint,
                llmConfig.MaxTokens,
                config.LoggerFactory?.CreateLogger<AnthropicLlmProvider>(),
                llmConfig.RequestTimeout)
            {
                Route = connector is not null ? $"{connector.Name}/{llmConfig.Model}" : null
            },

            // REQ-FN-066: a subscription cannot come from configuration alone; it needs the host's
            // sign-in callback. Same exception as LlmProviderFactory.Create gives for the connector.
            LlmSource.Subscription => throw LlmProviderFactory.SubscriptionNeedsSignIn(SubscriptionConnectorFor(connector)),

            _ => throw new InvalidOperationException($"Unsupported LLM source: {source}")
        };
    }

    /// <summary>
    /// The subscription connector a configuration-only <see cref="LlmSource.Subscription"/> refers to:
    /// the named connector when it is a subscription row, otherwise the ChatGPT row, the one vendor with
    /// a builder method today.
    /// </summary>
    private static LlmConnectorDescriptor SubscriptionConnectorFor(LlmConnectorDescriptor? connector) =>
        connector is { Source: LlmSource.Subscription }
            ? connector
            : LlmConnectorCatalog.Require(SubscriptionConnectorRows.ChatGptName);

    /// <summary>
    /// Creates the configured vector store sized to the embedding provider's vector width
    /// (REQ-RAG-106 / BRD-158).
    /// </summary>
    /// <param name="embeddingProvider">The provider whose vectors the store will hold.</param>
    /// <returns>The vector store.</returns>
    /// <remarks>
    /// A provider reporting zero or fewer dimensions has not said what it produces, so the store
    /// keeps its 1024 default rather than being created with an unusable width.
    /// </remarks>
    internal Abstractions.IVectorStore CreateVectorStore(Abstractions.IEmbeddingProvider embeddingProvider)
    {
        ArgumentNullException.ThrowIfNull(embeddingProvider);
        var dimensions = embeddingProvider.Dimensions > 0 ? embeddingProvider.Dimensions : DefaultVectorDimensions;

        return config.VectorStore.Type switch
        {
            VectorStoreType.SqliteVec => new VectorStores.SqliteVecStore(
                config.VectorStore.IsConnectionStringSet
                    ? config.VectorStore.ConnectionString
                    : DataRoot.ResolveDefaultConnectionString(config.LoggerFactory?.CreateLogger(typeof(DataRoot).FullName!)),
                dimensions),
            VectorStoreType.PgVector => CreatePgVectorStore(dimensions),
            VectorStoreType.Qdrant => VectorStores.StorePackages.Require(
                () => VectorStores.StorePackages.QdrantStore, VectorStores.StorePackages.QdrantPackage, "The Qdrant vector store")(
                config.VectorStore.ConnectionString, dimensions, config.VectorStore.ApiKey),
            _ => throw new InvalidOperationException($"Unsupported vector store type: {config.VectorStore.Type}")
        };
    }

    /// <summary>The vector width a store falls back to when the embedder reports none (BGE-M3).</summary>
    private const int DefaultVectorDimensions = 1024;

    /// <summary>Creates the pgvector store through the <c>TechieRag.PgVector</c> package (REQ-RAG-168).</summary>
    /// <param name="dimensions">The vector width.</param>
    /// <returns>The store.</returns>
    private IVectorStore CreatePgVectorStore(int dimensions) =>
        VectorStores.StorePackages.Require(
            () => VectorStores.StorePackages.PgVectorStore, VectorStores.StorePackages.PgVectorPackage, "The pgvector vector store")(
            config.VectorStore.ConnectionString, config.LoggerFactory, dimensions);

    private Abstractions.IEmbeddingProvider CreateEmbeddingProvider()
    {
        if (customEmbeddingProviderFactory != null)
        {
            return customEmbeddingProviderFactory();
        }

        return config.Embedding.Source switch
        {
            EmbeddingSource.Embedded => throw new InvalidOperationException(
                "EmbeddingSource.Embedded requires the TechieRag.Embedded package. " +
                "Install the package and use .UseEmbedded() instead of .UseEmbedding(EmbeddingSource.Embedded, ...)."),
            EmbeddingSource.Ollama => CreateOllamaProvider(),
            EmbeddingSource.LmStudio => CreateLmStudioProvider(),
            EmbeddingSource.Onnx => CreateOnnxProvider(),
            EmbeddingSource.AzureOpenAI => CreateAzureOpenAIProvider(),
            EmbeddingSource.OpenAI => CreateOpenAIProvider(),
            EmbeddingSource.Http => CreateHttpProvider(),
            EmbeddingSource.Cohere => new Embedding.CohereEmbeddingProvider(
                RequireEmbeddingApiKey("Cohere"), config.Embedding.Model, config.Embedding.Dimensions, config.Embedding.Endpoint),
            EmbeddingSource.Voyage => Embedding.OpenAICompatibleEmbeddingProvider.ForVoyage(
                RequireEmbeddingApiKey("Voyage"), config.Embedding.Model, config.Embedding.Dimensions, config.Embedding.Endpoint),
            EmbeddingSource.Mistral => Embedding.OpenAICompatibleEmbeddingProvider.ForMistral(
                RequireEmbeddingApiKey("Mistral"), config.Embedding.Model, config.Embedding.Dimensions, config.Embedding.Endpoint),
            EmbeddingSource.GoogleGemini => new Embedding.GoogleGeminiEmbeddingProvider(
                RequireEmbeddingApiKey("Google Gemini"), config.Embedding.Model, config.Embedding.Dimensions, config.Embedding.Endpoint),
            _ => throw new InvalidOperationException($"Unsupported embedding source: {config.Embedding.Source}")
        };
    }

    /// <summary>
    /// Returns the configured embedding API key, or explains which provider needed one.
    /// </summary>
    /// <param name="providerName">The provider's display name, for the error message.</param>
    /// <returns>The API key.</returns>
    /// <exception cref="InvalidOperationException">Thrown when no API key is configured.</exception>
    private string RequireEmbeddingApiKey(string providerName) =>
        string.IsNullOrEmpty(config.Embedding.ApiKey)
            ? throw new InvalidOperationException($"ApiKey is required for the {providerName} embedding provider.")
            : config.Embedding.ApiKey;

    private Embedding.OllamaEmbeddingProvider CreateOllamaProvider()
    {
        var endpoint = config.Embedding.Endpoint ?? "http://localhost:11434";
        return new Embedding.OllamaEmbeddingProvider(endpoint, config.Embedding.Model);
    }

    private Embedding.LmStudioEmbeddingProvider CreateLmStudioProvider()
    {
        var endpoint = config.Embedding.Endpoint ?? "http://localhost:1234";
        return new Embedding.LmStudioEmbeddingProvider(endpoint, config.Embedding.Model);
    }

    private Embedding.OnnxEmbeddingProvider CreateOnnxProvider()
    {
        if (string.IsNullOrEmpty(config.Embedding.ModelPath))
        {
            throw new InvalidOperationException("ModelPath is required for ONNX embedding provider.");
        }
        return new Embedding.OnnxEmbeddingProvider(config.Embedding.ModelPath, config.Embedding.Model);
    }

    private Embedding.AzureOpenAIEmbeddingProvider CreateAzureOpenAIProvider()
    {
        if (string.IsNullOrEmpty(config.Embedding.Endpoint))
        {
            throw new InvalidOperationException("Endpoint is required for Azure OpenAI embedding provider.");
        }
        if (string.IsNullOrEmpty(config.Embedding.ApiKey))
        {
            throw new InvalidOperationException("ApiKey is required for Azure OpenAI embedding provider.");
        }
        return new Embedding.AzureOpenAIEmbeddingProvider(
            config.Embedding.Endpoint,
            config.Embedding.ApiKey,
            config.Embedding.Model);
    }

    private Embedding.AzureOpenAIEmbeddingProvider CreateOpenAIProvider()
    {
        if (string.IsNullOrEmpty(config.Embedding.ApiKey))
        {
            throw new InvalidOperationException("ApiKey is required for OpenAI embedding provider.");
        }
        var endpoint = config.Embedding.Endpoint ?? "https://api.openai.com";
        return new Embedding.AzureOpenAIEmbeddingProvider(
            endpoint,
            config.Embedding.ApiKey,
            config.Embedding.Model);
    }

    private Embedding.HttpEmbeddingProvider CreateHttpProvider()
    {
        if (string.IsNullOrEmpty(config.Embedding.Endpoint))
        {
            throw new InvalidOperationException("Endpoint is required for HTTP embedding provider.");
        }
        return new Embedding.HttpEmbeddingProvider(
            config.Embedding.Endpoint,
            config.Embedding.ApiFormat,
            config.Embedding.Model,
            config.Embedding.Dimensions,
            config.Embedding.ApiPath,
            config.Embedding.ApiKey,
            timeoutSeconds: 60,
            requestDelayMs: config.Embedding.RequestDelayMs > 0 ? config.Embedding.RequestDelayMs : 200);
    }

    private IEnumerable<Abstractions.IDocumentProcessor> CreateProcessors()
    {
        var processors = new List<Abstractions.IDocumentProcessor>
        {
            new Processors.TextProcessor(),
            new Processors.MarkdownProcessor(),
            new Processors.PdfProcessor(),
            new Processors.DocxProcessor(),
            new Processors.XlsxProcessor(),
            new Processors.PptxProcessor(),
            new Processors.CsvProcessor(),
            new Processors.HtmlProcessor(),
            new Processors.JsonProcessor(),
            new Processors.TomlProcessor(),
            new Processors.CodeProcessor()
        };

        // REQ-RAG-040: audio ingests only when the caller supplied a transcription provider.
        // Inserted before the fallback below, never after it.
        if (speechToText is not null)
        {
            processors.Add(new Processors.AudioTranscriptionProcessor(speechToText));
        }

        // GenericTextProcessor must be last - it's the fallback for unknown text-based files
        processors.Add(new Processors.GenericTextProcessor());

        return processors;
    }

    /// <summary>Gets the tool handler if one was configured.</summary>
    internal IToolHandler? GetToolHandler() => toolHandler;

    /// <summary>Gets whether conversation memory was requested.</summary>
    internal bool UseConversationMemory => useConversationMemory;

    public TechieRagConfig GetConfig() => config;
}
