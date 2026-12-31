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
/// LLM provider implementation for Google Gemini API.
/// </summary>
/// <remarks>
/// <para><b>Purpose:</b> Enables LLM interactions using Google's Gemini models
/// via the Generative Language API.</para>
/// <para><b>API Differences:</b> Gemini uses "parts" instead of "content" in messages,
/// role names differ ("model" instead of "assistant"), and tool definitions use
/// a different schema format ("functionDeclarations").</para>
/// </remarks>
public class GoogleGeminiLlmProvider : ILlmProvider, IMultimodalLlmProvider
{
    private readonly HttpClient httpClient;
    private readonly string apiKey;
    private readonly string baseUrl;
    private readonly ILogger<GoogleGeminiLlmProvider> logger;
    private readonly TimeSpan? configuredTimeout;

    /// <inheritdoc/>
    public string Name => "Google Gemini";

    /// <inheritdoc/>
    public string ModelName { get; }

    /// <inheritdoc/>
    public string? Route { get; init; }

    /// <inheritdoc/>
    public bool SupportsToolCalling => true;

    /// <inheritdoc/>
    public bool SupportsStreaming => true;

    /// <inheritdoc/>
    /// <remarks>Images are encoded as <c>inlineData</c> parts, or as <c>fileData</c> when referenced by URL (REQ-RAG-039).</remarks>
    public bool SupportsInput(ChatContentKind kind) =>
        kind is ChatContentKind.Text or ChatContentKind.Image;

    /// <inheritdoc/>
    public event EventHandler<LlmCompletionEventArgs>? OnCompletionCompleted;

    /// <summary>
    /// Creates a new Google Gemini LLM provider instance.
    /// </summary>
    /// <param name="apiKey">Google AI API key.</param>
    /// <param name="model">Model name (e.g., "gemini-2.0-flash").</param>
    /// <param name="endpoint">API endpoint (defaults to Google's generative language API).</param>
    /// <param name="logger">Logger instance.</param>
    /// <param name="requestTimeout">Optional default timeout for calls from this provider; null uses 120 seconds.</param>
    public GoogleGeminiLlmProvider(string apiKey, string model = "gemini-2.0-flash", string? endpoint = null, ILogger<GoogleGeminiLlmProvider>? logger = null, TimeSpan? requestTimeout = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(apiKey);
        ArgumentException.ThrowIfNullOrEmpty(model);

        this.apiKey = apiKey;
        ModelName = model;
        baseUrl = (endpoint ?? "https://generativelanguage.googleapis.com").TrimEnd('/');
        this.logger = logger ?? NullLogger<GoogleGeminiLlmProvider>.Instance;
        configuredTimeout = requestTimeout;
        httpClient = new HttpClient
        {
            // The effective timeout is enforced per-call through a linked cancellation token, so the
            // HttpClient timeout must never truncate a host token that allows more time (TR-RAG-010).
            Timeout = Timeout.InfiniteTimeSpan
        };
    }

    /// <summary>
    /// Creates a Google Gemini provider with a caller-supplied <see cref="HttpClient"/>.
    /// </summary>
    /// <remarks>Test seam: allows a stubbed <see cref="HttpMessageHandler"/> to intercept requests.</remarks>
    /// <param name="httpClient">Pre-configured HTTP client.</param>
    /// <param name="apiKey">Google AI API key.</param>
    /// <param name="model">Model name.</param>
    /// <param name="logger">Logger instance.</param>
    /// <param name="requestTimeout">Optional default timeout for calls from this provider; null uses 120 seconds.</param>
    internal GoogleGeminiLlmProvider(HttpClient httpClient, string apiKey, string model, ILogger<GoogleGeminiLlmProvider>? logger = null, TimeSpan? requestTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        this.httpClient = httpClient;
        this.apiKey = apiKey;
        ModelName = model;
        baseUrl = httpClient.BaseAddress?.ToString().TrimEnd('/') ?? "https://generativelanguage.googleapis.com";
        this.logger = logger ?? NullLogger<GoogleGeminiLlmProvider>.Instance;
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
        var url = $"{baseUrl}/v1beta/models/{options?.Model ?? ModelName}:generateContent?key={apiKey}";
        var request = BuildGeminiRequest(messages, options);
        var json = JsonSerializer.Serialize(request);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var response = await httpClient.PostAsync(url, content, callToken).ConfigureAwait(false);
        await LlmHttpGuard.EnsureSuccessAsync(response, callToken).ConfigureAwait(false);

        var responseJson = await response.Content.ReadAsStringAsync(callToken).ConfigureAwait(false);
        var result = JsonSerializer.Deserialize<GeminiResponse>(responseJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidOperationException("Failed to parse Gemini response");

        sw.Stop();

        var candidate = result.Candidates?.FirstOrDefault();
        var textContent = ExtractText(candidate);
        var thinking = ExtractText(candidate, thought: true);
        var toolCalls = ExtractToolCalls(candidate);
        var inputTokens = result.UsageMetadata?.PromptTokenCount ?? 0;
        var reasoningTokens = result.UsageMetadata?.ThoughtsTokenCount ?? 0;
        var outputTokens = (result.UsageMetadata?.CandidatesTokenCount ?? 0) + reasoningTokens;
        var cacheReadTokens = result.UsageMetadata?.CachedContentTokenCount ?? 0;

        var usage = new TokenUsage
        {
            InputTokens = inputTokens,
            OutputTokens = outputTokens,
            ReasoningTokens = reasoningTokens,
            IsEstimated = result.UsageMetadata is null,
            Route = Route,
            CallerTag = options?.CallerTag,
            CacheReadTokens = cacheReadTokens,
            ModelName = options?.Model ?? ModelName,
            ProviderName = Name
        };
        TokenUsageTracker.PriceFromBuiltInTable(usage);

        var llmResponse = new LlmResponse
        {
            Content = textContent,
            Thinking = thinking,
            ToolCalls = toolCalls,
            Usage = usage,
            FinishReason = toolCalls is { Count: > 0 } ? "tool_calls" : "stop",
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
    /// <remarks>Gemini sends each <c>functionCall</c> part whole; they are collected and emitted after
    /// the text (REQ-RAG-067 / BRD-110). Parts marked <c>thought</c> stream as thinking events (REQ-RAG-140).</remarks>
    public async IAsyncEnumerable<LlmStreamEvent> ChatStreamEventsAsync(IReadOnlyList<ChatMessage> messages, LlmCompletionOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var timeoutCts = LlmTimeoutHelper.CreateLinkedTokenSource(options, configuredTimeout, cancellationToken);
        var callToken = timeoutCts?.Token ?? cancellationToken;

        var sw = Stopwatch.StartNew();
        var url = $"{baseUrl}/v1beta/models/{options?.Model ?? ModelName}:streamGenerateContent?key={apiKey}&alt=sse";
        var request = BuildGeminiRequest(messages, options);
        var json = JsonSerializer.Serialize(request);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        var requestMessage = new HttpRequestMessage(HttpMethod.Post, url) { Content = content };
        var response = await httpClient.SendAsync(requestMessage, HttpCompletionOption.ResponseHeadersRead, callToken).ConfigureAwait(false);
        await LlmHttpGuard.EnsureSuccessAsync(response, callToken).ConfigureAwait(false);

        var stream = await response.Content.ReadAsStreamAsync(callToken).ConfigureAwait(false);
        using var reader = new StreamReader(stream);

        int totalInputTokens = 0;
        int totalOutputTokens = 0;
        int reasoningTokens = 0;
        int cacheReadTokens = 0;
        var outputText = new StringBuilder();
        var toolCalls = new List<ToolCall>();

        // ReadLineAsync returning null is end of stream; EndOfStream would block synchronously (CA2024).
        while (await reader.ReadLineAsync(callToken).ConfigureAwait(false) is { } line)
        {
            if (string.IsNullOrEmpty(line) || !line.StartsWith("data: ")) continue;

            var data = line["data: ".Length..];
            var chunk = JsonSerializer.Deserialize<GeminiResponse>(data, new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            if (chunk is null) continue;

            if (chunk.UsageMetadata is not null)
            {
                totalInputTokens = chunk.UsageMetadata.PromptTokenCount;
                reasoningTokens = chunk.UsageMetadata.ThoughtsTokenCount;
                totalOutputTokens = chunk.UsageMetadata.CandidatesTokenCount + reasoningTokens;
                cacheReadTokens = chunk.UsageMetadata.CachedContentTokenCount;
            }

            var candidate = chunk.Candidates?.FirstOrDefault();
            toolCalls.AddRange(ExtractToolCalls(candidate) ?? []);

            var thought = ExtractText(candidate, thought: true);
            if (!string.IsNullOrEmpty(thought))
            {
                yield return LlmStreamEvent.FromThinking(thought);
            }

            var text = ExtractText(candidate);
            if (!string.IsNullOrEmpty(text))
            {
                outputText.Append(text);
                yield return LlmStreamEvent.FromText(text);
            }
        }

        foreach (var toolCall in toolCalls)
        {
            yield return LlmStreamEvent.FromToolCall(toolCall);
        }

        var context = new StreamReadContext(Name, options?.Model ?? ModelName, messages, EstimateTokenCount, (_, _) => { }, Route, options?.CallerTag);
        var usage = context.BuildUsage(totalInputTokens, totalOutputTokens, cacheReadTokens, outputText.ToString(), reasoningTokens: reasoningTokens);
        sw.Stop();
        RaiseCompletionEvent(usage, sw.Elapsed, true, toolCalls.Count > 0, cacheReadTokens);

        yield return LlmStreamEvent.FromCompleted(usage, toolCalls.Count > 0 ? "tool_calls" : "stop", ModelName);
    }

    /// <inheritdoc/>
    public async Task<T> CompleteAsync<T>(string prompt, LlmCompletionOptions? options = null, CancellationToken cancellationToken = default) where T : class
    {
        var jsonPrompt = $"{prompt}\n\nRespond with valid JSON only.";
        var response = await CompleteAsync(jsonPrompt, new LlmCompletionOptions
        {
            Temperature = options?.Temperature,
            MaxTokens = options?.MaxTokens,
            SystemPrompt = options?.SystemPrompt ?? "You are a helpful assistant that responds only with valid JSON."
        }, cancellationToken).ConfigureAwait(false);

        var content = response.Content?.Trim() ?? throw new InvalidOperationException("LLM returned empty response");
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

    private object BuildGeminiRequest(IReadOnlyList<ChatMessage> messages, LlmCompletionOptions? options)
    {
        var request = new Dictionary<string, object>();

        // Extract system instruction
        var systemMsg = messages.FirstOrDefault(m => m.Role == "system");
        if (systemMsg is not null)
        {
            request["systemInstruction"] = new { parts = new[] { new { text = systemMsg.Content ?? string.Empty } } };
        }

        // Map messages (skip system messages)
        var contents = messages
            .Where(m => m.Role != "system")
            .Select(m => new Dictionary<string, object>
            {
                ["role"] = m.Role == "assistant" ? "model" : m.Role,
                ["parts"] = BuildParts(m)
            }).ToList();

        request["contents"] = contents;

        // Generation config
        var genConfig = new Dictionary<string, object>();
        if (options?.Temperature is not null) genConfig["temperature"] = options.Temperature.Value;
        if (options?.MaxTokens is not null) genConfig["maxOutputTokens"] = options.MaxTokens.Value;
        if (options?.TopP is not null) genConfig["topP"] = options.TopP.Value;
        if (BuildThinkingConfig(options) is { } thinkingConfig) genConfig["thinkingConfig"] = thinkingConfig;

        if (genConfig.Count > 0)
            request["generationConfig"] = genConfig;

        // REQ-RAG-043: Gemini's cache is a resource the caller creates out of band and then names.
        // The breakpoint flags on PromptCacheOptions have no analogue here, so they are not sent.
        if (!string.IsNullOrEmpty(options?.PromptCache?.ProviderCacheId))
            request["cachedContent"] = options.PromptCache.ProviderCacheId;

        // Tool definitions
        if (options?.Tools is { Count: > 0 })
        {
            request["tools"] = new[]
            {
                new
                {
                    functionDeclarations = options.Tools.Select(t => new
                    {
                        name = t.Name,
                        description = t.Description,
                        parameters = JsonSerializer.Deserialize<JsonElement>(t.ParametersSchema)
                    }).ToList()
                }
            };
        }

        return request;
    }

    /// <summary>
    /// The <c>thinkingConfig</c> a call asks for (REQ-RAG-140): thought parts are returned only when the app
    /// sets a reasoning budget or effort; <see cref="LlmCompletionOptions.DisableReasoning"/> sends a zero
    /// budget. Null leaves the model's own default.
    /// </summary>
    private static Dictionary<string, object>? BuildThinkingConfig(LlmCompletionOptions? options)
    {
        if (options is null) return null;
        if (options.DisableReasoning) return new Dictionary<string, object> { ["thinkingBudget"] = 0 };

        int? budget = options.MaxReasoningTokens is > 0
            ? options.MaxReasoningTokens
            : options.ReasoningEffort?.ToLowerInvariant() switch
            {
                "low" or "minimal" => 1024,
                "medium" => 8192,
                "high" => 24576,
                _ => null
            };

        return budget is null
            ? null
            : new Dictionary<string, object> { ["includeThoughts"] = true, ["thinkingBudget"] = budget.Value };
    }

    /// <summary>Builds Gemini parts for one message, images included (REQ-RAG-039).</summary>
    private static List<object> BuildParts(ChatMessage message)
    {
        var parts = new List<object>();

        if (message.Parts is { Count: > 0 })
        {
            foreach (var part in message.Parts)
            {
                if (part.Kind == ChatContentKind.Image && part.Image is not null)
                {
                    parts.Add(part.Image.IsInline
                        ? new Dictionary<string, object>
                        {
                            ["inlineData"] = new Dictionary<string, object>
                            {
                                ["mimeType"] = part.Image.MediaType,
                                ["data"] = part.Image.Base64Data!
                            }
                        }
                        : new Dictionary<string, object>
                        {
                            ["fileData"] = new Dictionary<string, object>
                            {
                                ["mimeType"] = part.Image.MediaType,
                                ["fileUri"] = part.Image.Url!.ToString()
                            }
                        });
                }
                else if (part.Text is not null)
                {
                    parts.Add(new Dictionary<string, object> { ["text"] = part.Text });
                }
            }
        }

        // Gemini rejects an empty parts array, and the legacy shape always sent one text part even
        // for an empty message. Keeping that floor preserves the existing behaviour exactly.
        if (parts.Count == 0)
        {
            parts.Add(new Dictionary<string, object> { ["text"] = message.Content ?? string.Empty });
        }

        return parts;
    }

    /// <summary>The answer text of a candidate, or with <paramref name="thought"/> its thought text (REQ-RAG-140).</summary>
    private static string? ExtractText(GeminiCandidate? candidate, bool thought = false)
    {
        if (candidate?.Content?.Parts is null) return null;

        var textParts = candidate.Content.Parts
            .Where(p => !string.IsNullOrEmpty(p.Text) && p.Thought == thought)
            .Select(p => p.Text);

        var text = string.Join("", textParts);
        return string.IsNullOrEmpty(text) ? null : text;
    }

    private static List<ToolCall>? ExtractToolCalls(GeminiCandidate? candidate)
    {
        if (candidate?.Content?.Parts is null) return null;

        var functionCalls = candidate.Content.Parts
            .Where(p => p.FunctionCall is not null)
            .Select(p => new ToolCall
            {
                Id = Guid.NewGuid().ToString(),
                Name = p.FunctionCall!.Name ?? string.Empty,
                ArgumentsJson = p.FunctionCall.Args is not null
                    ? JsonSerializer.Serialize(p.FunctionCall.Args)
                    : "{}"
            }).ToList();

        return functionCalls.Count > 0 ? functionCalls : null;
    }

    private void RaiseCompletionEvent(TokenUsage usage, TimeSpan duration, bool isStreaming, bool involvedToolCalls, int cacheReadTokens = 0)
    {
        TechieRagTelemetry.RecordLlmCompletion(
            Name, ModelName, usage.InputTokens, usage.OutputTokens, duration, isStreaming, cacheReadTokens);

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

    private class GeminiResponse
    {
        [JsonPropertyName("candidates")]
        public List<GeminiCandidate>? Candidates { get; set; }

        [JsonPropertyName("usageMetadata")]
        public GeminiUsageMetadata? UsageMetadata { get; set; }
    }

    private class GeminiCandidate
    {
        [JsonPropertyName("content")]
        public GeminiContent? Content { get; set; }
    }

    private class GeminiContent
    {
        [JsonPropertyName("parts")]
        public List<GeminiPart>? Parts { get; set; }

        [JsonPropertyName("role")]
        public string? Role { get; set; }
    }

    private class GeminiPart
    {
        [JsonPropertyName("text")]
        public string? Text { get; set; }

        /// <summary>Whether this part is the model's thinking rather than its answer (REQ-RAG-140).</summary>
        [JsonPropertyName("thought")]
        public bool Thought { get; set; }

        [JsonPropertyName("functionCall")]
        public GeminiFunctionCall? FunctionCall { get; set; }
    }

    private class GeminiFunctionCall
    {
        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("args")]
        public JsonElement? Args { get; set; }
    }

    private class GeminiUsageMetadata
    {
        [JsonPropertyName("promptTokenCount")]
        public int PromptTokenCount { get; set; }

        [JsonPropertyName("candidatesTokenCount")]
        public int CandidatesTokenCount { get; set; }

        [JsonPropertyName("totalTokenCount")]
        public int TotalTokenCount { get; set; }

        /// <summary>Prompt tokens served from a cachedContent resource (REQ-RAG-043).</summary>
        [JsonPropertyName("cachedContentTokenCount")]
        public int CachedContentTokenCount { get; set; }

        /// <summary>Thinking tokens, reported apart from <see cref="CandidatesTokenCount"/> (REQ-RAG-140).</summary>
        [JsonPropertyName("thoughtsTokenCount")]
        public int ThoughtsTokenCount { get; set; }
    }
}
