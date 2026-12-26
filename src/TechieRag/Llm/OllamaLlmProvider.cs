using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using TechieRag.Abstractions;
using TechieRag.Diagnostics;
using TechieRag.Models;
using TechieRag.Services;

namespace TechieRag.Llm;

/// <summary>
/// LLM provider implementation for Ollama local model server.
/// </summary>
/// <remarks>
/// <para><b>Purpose:</b> Enables LLM interactions using locally-hosted models via Ollama,
/// supporting chat completions, streaming, and tool calling (Ollama v0.4+).</para>
/// <para><b>Code Flow:</b> Created by TechieRagBuilder when LlmSource.Ollama is configured.
/// Communicates with Ollama's HTTP API at /api/chat endpoint.</para>
/// </remarks>
public class OllamaLlmProvider : ILlmProvider, IMultimodalLlmProvider
{
    private readonly HttpClient httpClient;
    private readonly string endpoint;
    private readonly ILogger<OllamaLlmProvider> logger;
    private readonly int? contextTokens;
    private readonly TimeSpan? configuredTimeout;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNameCaseInsensitive = true
    };

    /// <inheritdoc/>
    public string Name => "Ollama";

    /// <inheritdoc/>
    public string ModelName { get; }

    /// <inheritdoc/>
    public string? Route { get; init; }

    /// <inheritdoc/>
    public bool SupportsToolCalling => true;

    /// <inheritdoc/>
    public bool SupportsStreaming => true;

    /// <inheritdoc/>
    /// <remarks>Images are encoded into Ollama's per-message <c>images</c> array of bare base64
    /// strings. Ollama has no way to express an image the server should fetch, so a URL-referenced
    /// image throws rather than being dropped (REQ-RAG-039).</remarks>
    public bool SupportsInput(ChatContentKind kind) =>
        kind is ChatContentKind.Text or ChatContentKind.Image;

    /// <inheritdoc/>
    public event EventHandler<LlmCompletionEventArgs>? OnCompletionCompleted;

    /// <summary>
    /// Creates a new Ollama LLM provider instance.
    /// </summary>
    /// <param name="endpoint">Ollama API endpoint (e.g., http://localhost:11434).</param>
    /// <param name="model">Model name to use (e.g., "llama3.2", "mistral").</param>
    /// <param name="logger">Logger instance.</param>
    /// <param name="contextTokens">Context window sent as <c>options.num_ctx</c>; null leaves Ollama's
    /// own default in place (TR-RAG-003).</param>
    /// <param name="requestTimeout">Optional default timeout for calls from this provider; null uses 120 seconds.</param>
    public OllamaLlmProvider(string endpoint, string model, ILogger<OllamaLlmProvider>? logger = null, int? contextTokens = null, TimeSpan? requestTimeout = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(endpoint);
        ArgumentException.ThrowIfNullOrEmpty(model);

        this.endpoint = endpoint.TrimEnd('/');
        ModelName = model;
        this.logger = logger ?? NullLogger<OllamaLlmProvider>.Instance;
        this.contextTokens = contextTokens;
        configuredTimeout = requestTimeout;
        httpClient = new HttpClient
        {
            BaseAddress = new Uri(this.endpoint),
            // The effective timeout is enforced per-call through a linked cancellation token, so the
            // HttpClient timeout must never truncate a host token that allows more time (TR-RAG-010).
            Timeout = Timeout.InfiniteTimeSpan
        };
    }

    /// <summary>
    /// Creates an Ollama provider with a caller-supplied <see cref="HttpClient"/>.
    /// </summary>
    /// <remarks>Test seam: allows a stubbed <see cref="HttpMessageHandler"/> to intercept requests.</remarks>
    /// <param name="httpClient">Pre-configured HTTP client (BaseAddress must be set).</param>
    /// <param name="model">Model name to use.</param>
    /// <param name="logger">Logger instance.</param>
    /// <param name="contextTokens">Context window sent as <c>options.num_ctx</c>, or null.</param>
    /// <param name="requestTimeout">Optional default timeout for calls from this provider; null uses 120 seconds.</param>
    internal OllamaLlmProvider(HttpClient httpClient, string model, ILogger<OllamaLlmProvider>? logger = null, int? contextTokens = null, TimeSpan? requestTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        this.httpClient = httpClient;
        endpoint = httpClient.BaseAddress?.ToString().TrimEnd('/') ?? "http://localhost:11434";
        ModelName = model;
        this.logger = logger ?? NullLogger<OllamaLlmProvider>.Instance;
        this.contextTokens = contextTokens;
        configuredTimeout = requestTimeout;
    }

    /// <inheritdoc/>
    public async Task<LlmResponse> CompleteAsync(string prompt, LlmCompletionOptions? options = null, CancellationToken cancellationToken = default)
    {
        var messages = new List<ChatMessage>();
        if (!string.IsNullOrEmpty(options?.SystemPrompt))
            messages.Add(ChatMessage.System(options.SystemPrompt));
        messages.Add(ChatMessage.User(prompt));

        return await ChatAsync(messages, options, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<string> CompleteStreamAsync(string prompt, LlmCompletionOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        var messages = new List<ChatMessage>();
        if (!string.IsNullOrEmpty(options?.SystemPrompt))
            messages.Add(ChatMessage.System(options.SystemPrompt));
        messages.Add(ChatMessage.User(prompt));

        await foreach (var token in ChatStreamAsync(messages, options, cancellationToken).ConfigureAwait(false))
        {
            yield return token;
        }
    }

    /// <inheritdoc/>
    public async Task<LlmResponse> ChatAsync(IReadOnlyList<ChatMessage> messages, LlmCompletionOptions? options = null, CancellationToken cancellationToken = default)
    {
        using var timeoutCts = LlmTimeoutHelper.CreateLinkedTokenSource(options, configuredTimeout, cancellationToken);
        var callToken = timeoutCts?.Token ?? cancellationToken;

        var sw = Stopwatch.StartNew();
        var request = BuildRequest(messages, options, stream: false);
        var json = JsonSerializer.Serialize(request, JsonOptions);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var response = await httpClient.PostAsync("/api/chat", content, callToken).ConfigureAwait(false);
        await LlmHttpGuard.EnsureSuccessAsync(response, callToken).ConfigureAwait(false);

        var responseJson = await response.Content.ReadAsStringAsync(callToken).ConfigureAwait(false);
        var ollamaResponse = JsonSerializer.Deserialize<OllamaChatResponse>(responseJson, JsonOptions)
            ?? throw new InvalidOperationException("Failed to parse Ollama response");

        sw.Stop();

        var inputTokens = ollamaResponse.PromptEvalCount ?? 0;
        var outputTokens = ollamaResponse.EvalCount ?? 0;
        var toolCalls = ParseToolCalls(ollamaResponse.Message?.ToolCalls);
        var (thinking, answer) = ThinkBlockSplitter.Split(ollamaResponse.Message?.Content, ollamaResponse.Message?.Thinking);

        var usage = new TokenUsage
        {
            InputTokens = inputTokens,
            OutputTokens = outputTokens,
            IsEstimated = ollamaResponse.PromptEvalCount is null && ollamaResponse.EvalCount is null,
            Route = Route,
            CallerTag = options?.CallerTag,
            ModelName = options?.Model ?? ModelName,
            ProviderName = Name
        };
        TokenUsageTracker.PriceFromBuiltInTable(usage);

        var llmResponse = new LlmResponse
        {
            Content = answer,
            Thinking = thinking,
            ToolCalls = toolCalls,
            Usage = usage,
            FinishReason = MapFinishReason(ollamaResponse.DoneReason, toolCalls is { Count: > 0 }),
            ModelName = ModelName
        };

        RaiseCompletionEvent(usage, sw.Elapsed, false, llmResponse.HasToolCalls);
        return llmResponse;
    }

    /// <inheritdoc/>
    /// <remarks>The text-only projection of <see cref="ChatStreamEventsAsync"/> (REQ-RAG-067).</remarks>
    public IAsyncEnumerable<string> ChatStreamAsync(IReadOnlyList<ChatMessage> messages, LlmCompletionOptions? options = null, CancellationToken cancellationToken = default) =>
        ChatStreamEventsAsync(messages, options, cancellationToken).ToTextStreamAsync(cancellationToken);

    /// <inheritdoc/>
    /// <remarks>Ollama sends each tool call whole inside one chunk; they are collected and emitted
    /// after the text (REQ-RAG-067 / BRD-110). The <c>thinking</c> field, and a <c>&lt;think&gt;</c> block
    /// opening the answer text, stream as thinking events (REQ-RAG-141).</remarks>
    public async IAsyncEnumerable<LlmStreamEvent> ChatStreamEventsAsync(IReadOnlyList<ChatMessage> messages, LlmCompletionOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var timeoutCts = LlmTimeoutHelper.CreateLinkedTokenSource(options, configuredTimeout, cancellationToken);
        var callToken = timeoutCts?.Token ?? cancellationToken;

        var sw = Stopwatch.StartNew();
        var request = BuildRequest(messages, options, stream: true);
        var json = JsonSerializer.Serialize(request, JsonOptions);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var requestMessage = new HttpRequestMessage(HttpMethod.Post, "/api/chat") { Content = content };
        var response = await httpClient.SendAsync(requestMessage, HttpCompletionOption.ResponseHeadersRead, callToken).ConfigureAwait(false);
        await LlmHttpGuard.EnsureSuccessAsync(response, callToken).ConfigureAwait(false);

        var stream = await response.Content.ReadAsStreamAsync(callToken).ConfigureAwait(false);
        using var reader = new StreamReader(stream);

        int totalInputTokens = 0;
        int totalOutputTokens = 0;
        var outputText = new StringBuilder();
        var toolCalls = new List<ToolCall>();
        var thinkBlock = new ThinkBlockSplitter();
        string? doneReason = null;

        // ReadLineAsync returning null is end of stream; EndOfStream would block synchronously (CA2024).
        while (await reader.ReadLineAsync(callToken).ConfigureAwait(false) is { } line)
        {
            if (string.IsNullOrEmpty(line)) continue;

            var chunk = JsonSerializer.Deserialize<OllamaChatResponse>(line, JsonOptions);
            if (chunk is null) continue;

            toolCalls.AddRange(ParseToolCalls(chunk.Message?.ToolCalls) ?? []);

            if (!string.IsNullOrEmpty(chunk.Message?.Thinking))
            {
                yield return LlmStreamEvent.FromThinking(chunk.Message.Thinking);
            }

            if (!string.IsNullOrEmpty(chunk.Message?.Content))
            {
                foreach (var part in thinkBlock.Push(chunk.Message.Content))
                {
                    yield return ToEvent(part, outputText);
                }
            }

            if (chunk.Done == true)
            {
                totalInputTokens = chunk.PromptEvalCount ?? totalInputTokens;
                totalOutputTokens = chunk.EvalCount ?? totalOutputTokens;
                doneReason = chunk.DoneReason;
                break;
            }
        }

        foreach (var part in thinkBlock.Flush())
        {
            yield return ToEvent(part, outputText);
        }

        foreach (var toolCall in toolCalls)
        {
            yield return LlmStreamEvent.FromToolCall(toolCall);
        }

        var context = new StreamReadContext(Name, options?.Model ?? ModelName, messages, EstimateTokenCount, (_, _) => { }, Route, options?.CallerTag);
        var usage = context.BuildUsage(totalInputTokens, totalOutputTokens, 0, outputText.ToString());
        sw.Stop();
        RaiseCompletionEvent(usage, sw.Elapsed, true, toolCalls.Count > 0);

        yield return LlmStreamEvent.FromCompleted(usage, MapFinishReason(doneReason, toolCalls.Count > 0), ModelName);
    }

    /// <inheritdoc/>
    public async Task<T> CompleteAsync<T>(string prompt, LlmCompletionOptions? options = null, CancellationToken cancellationToken = default) where T : class
    {
        options ??= new LlmCompletionOptions();
        var jsonPrompt = $"{prompt}\n\nRespond with valid JSON only. The response must conform to this structure: {typeof(T).Name}";

        var response = await CompleteAsync(jsonPrompt, new LlmCompletionOptions
        {
            Temperature = options.Temperature,
            MaxTokens = options.MaxTokens,
            SystemPrompt = options.SystemPrompt ?? "You are a helpful assistant that responds only with valid JSON.",
            JsonMode = true
        }, cancellationToken).ConfigureAwait(false);

        var content = response.Content?.Trim() ?? throw new InvalidOperationException("LLM returned empty response");

        // Strip markdown code fences if present
        if (content.StartsWith("```"))
        {
            var firstNewline = content.IndexOf('\n');
            if (firstNewline > 0) content = content[(firstNewline + 1)..];
            if (content.EndsWith("```")) content = content[..^3];
            content = content.Trim();
        }

        return JsonSerializer.Deserialize<T>(content, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidOperationException($"Failed to deserialize response to {typeof(T).Name}");
    }

    /// <inheritdoc/>
    public int EstimateTokenCount(string text)
    {
        if (string.IsNullOrEmpty(text)) return 0;
        return (int)Math.Ceiling(text.Length / 4.0);
    }

    /// <summary>A settled piece of answer text as its event; only answer text counts toward the output estimate.</summary>
    private static LlmStreamEvent ToEvent((bool IsThinking, string Text) part, StringBuilder outputText)
    {
        if (part.IsThinking) return LlmStreamEvent.FromThinking(part.Text);

        outputText.Append(part.Text);
        return LlmStreamEvent.FromText(part.Text);
    }

    /// <summary>
    /// The <c>think</c> setting a call asks for (REQ-RAG-141): true when the app sets a reasoning budget or
    /// effort, false when it disables reasoning, and null (left out) otherwise, so the model's default holds.
    /// </summary>
    private static bool? ThinkSetting(LlmCompletionOptions? options)
    {
        if (options is null) return null;
        if (options.DisableReasoning) return false;
        return options.MaxReasoningTokens is > 0 || !string.IsNullOrWhiteSpace(options.ReasoningEffort) ? true : null;
    }

    private object BuildRequest(IReadOnlyList<ChatMessage> messages, LlmCompletionOptions? options, bool stream)
    {
        var ollamaMessages = messages.Select(m =>
        {
            var msg = new Dictionary<string, object?>
            {
                ["role"] = m.Role,
                ["content"] = BuildTextContent(m),
                ["tool_call_id"] = m.ToolCallId
            };

            // Ollama keeps images beside the text rather than interleaved with it (REQ-RAG-039).
            var images = CollectImages(m);
            if (images.Count > 0) msg["images"] = images;

            return msg;
        }).ToList();

        var request = new Dictionary<string, object>
        {
            ["model"] = options?.Model ?? ModelName,
            ["messages"] = ollamaMessages,
            ["stream"] = stream
        };

        var ollamaOptions = new Dictionary<string, object>();
        if (options?.Temperature is not null) ollamaOptions["temperature"] = options.Temperature.Value;
        if (options?.MaxTokens is not null) ollamaOptions["num_predict"] = options.MaxTokens.Value;
        if (options?.TopP is not null) ollamaOptions["top_p"] = options.TopP.Value;
        if (options?.Seed is not null) ollamaOptions["seed"] = options.Seed.Value;

        // TR-RAG-003: without num_ctx Ollama uses its own small default and silently drops the
        // front of a long prompt.
        if (contextTokens is not null) ollamaOptions["num_ctx"] = contextTokens.Value;

        if (ollamaOptions.Count > 0)
            request["options"] = ollamaOptions;

        if (options?.JsonMode == true)
            request["format"] = "json";

        if (ThinkSetting(options) is { } think)
            request["think"] = think;

        if (options?.Tools is { Count: > 0 })
        {
            request["tools"] = options.Tools.Select(t => new
            {
                type = "function",
                function = new
                {
                    name = t.Name,
                    description = t.Description,
                    parameters = JsonSerializer.Deserialize<JsonElement>(t.ParametersSchema)
                }
            }).ToList();
        }

        return request;
    }

    /// <summary>Flattens a message's text, whether it arrived as Content or as parts (REQ-RAG-039).</summary>
    private static string BuildTextContent(ChatMessage message)
    {
        if (message.Parts is not { Count: > 0 })
        {
            return message.Content ?? string.Empty;
        }

        var texts = message.Parts
            .Where(part => part.Kind == ChatContentKind.Text && !string.IsNullOrEmpty(part.Text))
            .Select(part => part.Text!);

        return string.Join("\n", texts);
    }

    /// <summary>Collects a message's images as the bare base64 strings Ollama expects (REQ-RAG-039).</summary>
    /// <exception cref="NotSupportedException">An image is referenced by URL, which Ollama cannot fetch.</exception>
    private static List<string> CollectImages(ChatMessage message)
    {
        var images = new List<string>();
        if (message.Parts is not { Count: > 0 }) return images;

        foreach (var part in message.Parts)
        {
            if (part.Kind != ChatContentKind.Image || part.Image is null) continue;

            if (!part.Image.IsInline)
            {
                // Silently dropping it would send a question about a picture with no picture, and the
                // model would answer confidently about nothing. Failing loudly is the only honest option.
                throw new NotSupportedException(
                    "Ollama cannot fetch an image by URL; it accepts inline bytes only. Download the image and use ChatImage.FromBytes.");
            }

            images.Add(part.Image.Base64Data!);
        }

        return images;
    }

    /// <summary>
    /// Maps Ollama's <c>done_reason</c> onto the OpenAI-style vocabulary the other providers report,
    /// so a generation cut off at the token limit reads as <c>length</c>, not <c>stop</c> (TR-RAG-002).
    /// </summary>
    /// <param name="doneReason">Ollama's <c>done_reason</c>, absent on servers older than 0.1.33.</param>
    /// <param name="hasToolCalls">Whether the reply carried tool calls.</param>
    /// <returns><c>tool_calls</c>, <c>length</c>, or <c>stop</c>.</returns>
    private static string MapFinishReason(string? doneReason, bool hasToolCalls)
    {
        if (hasToolCalls) return "tool_calls";
        return string.Equals(doneReason, "length", StringComparison.OrdinalIgnoreCase) ? "length" : "stop";
    }

    private static List<ToolCall>? ParseToolCalls(List<OllamaToolCall>? ollamaToolCalls)
    {
        if (ollamaToolCalls is not { Count: > 0 }) return null;

        return ollamaToolCalls.Select(tc => new ToolCall
        {
            Id = Guid.NewGuid().ToString(),
            Name = tc.Function?.Name ?? string.Empty,
            ArgumentsJson = tc.Function?.Arguments is not null
                ? JsonSerializer.Serialize(tc.Function.Arguments)
                : "{}"
        }).ToList();
    }

    private void RaiseCompletionEvent(TokenUsage usage, TimeSpan duration, bool isStreaming, bool involvedToolCalls)
    {
        TechieRagTelemetry.RecordLlmCompletion(
            Name, ModelName, usage.InputTokens, usage.OutputTokens, duration, isStreaming);

        OnCompletionCompleted?.Invoke(this, new LlmCompletionEventArgs
        {
            InputTokens = usage.InputTokens,
            OutputTokens = usage.OutputTokens,
            ReasoningTokens = usage.ReasoningTokens,
            IsEstimated = usage.IsEstimated,
            Duration = duration,
            ModelName = usage.ModelName,
            Usage = usage,
            ProviderName = Name,
            Route = Route,
            CallerTag = usage.CallerTag,
            IsStreaming = isStreaming,
            InvolvedToolCalls = involvedToolCalls
        });
    }

    private class OllamaChatResponse
    {
        [JsonPropertyName("message")]
        public OllamaMessage? Message { get; set; }

        [JsonPropertyName("done")]
        public bool? Done { get; set; }

        [JsonPropertyName("done_reason")]
        public string? DoneReason { get; set; }

        [JsonPropertyName("prompt_eval_count")]
        public int? PromptEvalCount { get; set; }

        [JsonPropertyName("eval_count")]
        public int? EvalCount { get; set; }
    }

    private class OllamaMessage
    {
        [JsonPropertyName("role")]
        public string Role { get; set; } = string.Empty;

        [JsonPropertyName("content")]
        public string? Content { get; set; }

        /// <summary>The model's thinking, sent apart from the answer when <c>think</c> is on (REQ-RAG-141).</summary>
        [JsonPropertyName("thinking")]
        public string? Thinking { get; set; }

        [JsonPropertyName("tool_calls")]
        public List<OllamaToolCall>? ToolCalls { get; set; }
    }

    private class OllamaToolCall
    {
        [JsonPropertyName("function")]
        public OllamaToolCallFunction? Function { get; set; }
    }

    private class OllamaToolCallFunction
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("arguments")]
        public JsonElement? Arguments { get; set; }
    }
}
