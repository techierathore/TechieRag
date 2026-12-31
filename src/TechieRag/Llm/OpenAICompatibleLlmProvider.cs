using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using TechieRag.Abstractions;
using TechieRag.Diagnostics;
using TechieRag.Models;
using TechieRag.Services;

namespace TechieRag.Llm;

/// <summary>
/// LLM provider implementation for OpenAI-compatible REST APIs.
/// </summary>
/// <remarks>
/// <para><b>Purpose:</b> Works with OpenAI, vLLM, LocalAI, Together.ai, Groq,
/// and other OpenAI-compatible APIs.</para>
/// <para><b>Code Flow:</b> Created by TechieRagBuilder when LlmSource.OpenAICompatible is configured.
/// Uses standard OpenAI chat completions API format.</para>
/// </remarks>
public class OpenAICompatibleLlmProvider : ILlmProvider, IMultimodalLlmProvider
{
    /// <summary>The User-Agent every request names itself with, the model listing's included.</summary>
    internal static readonly string DefaultUserAgent =
        $"TechieRag/{typeof(OpenAICompatibleLlmProvider).Assembly.GetName().Version?.ToString(3)}";

    private readonly HttpClient httpClient;
    private readonly string completionsPath;
    private readonly string? sessionHeader;
    private readonly string defaultSessionId = Guid.NewGuid().ToString("N");
    private readonly TimeSpan? configuredTimeout;
    private readonly ILogger<OpenAICompatibleLlmProvider> logger;
    /// <summary>The models whose service refused <c>response_format: json_object</c> (REQ-RAG-008).</summary>
    private readonly ConcurrentDictionary<string, bool> jsonObjectRefusals = new(StringComparer.Ordinal);

    /// <inheritdoc/>
    public string Name => "OpenAI-Compatible";

    /// <inheritdoc/>
    public string ModelName { get; }

    /// <inheritdoc/>
    public string? Route { get; init; }

    /// <summary>How reasoning controls are mapped onto the request body.</summary>
    internal ReasoningControlStyle ReasoningControlStyle { get; init; }

    /// <inheritdoc/>
    public bool SupportsToolCalling => true;

    /// <inheritdoc/>
    public bool SupportsStreaming => true;

    /// <inheritdoc/>
    /// <remarks>Images are encoded as <c>image_url</c> content parts, inline as a data URI or by URL (REQ-RAG-039).</remarks>
    public bool SupportsInput(ChatContentKind kind) =>
        kind is ChatContentKind.Text or ChatContentKind.Image;

    /// <inheritdoc/>
    public event EventHandler<LlmCompletionEventArgs>? OnCompletionCompleted;

    /// <summary>
    /// Creates a new OpenAI-compatible LLM provider instance.
    /// </summary>
    /// <param name="endpoint">API endpoint (e.g., "https://api.openai.com/v1").</param>
    /// <param name="apiKey">API key for authentication.</param>
    /// <param name="model">Model name (e.g., "gpt-4o").</param>
    /// <param name="logger">Logger instance.</param>
    public OpenAICompatibleLlmProvider(string endpoint, string apiKey, string model, ILogger<OpenAICompatibleLlmProvider>? logger = null)
        : this(endpoint, apiKey, model, headers: null, sessionHeader: null, logger)
    {
    }

    /// <summary>
    /// Creates an OpenAI-compatible provider that sends extra headers and a per-conversation session id
    /// (REQ-RAG-109).
    /// </summary>
    /// <param name="endpoint">API endpoint (e.g., "https://opencode.ai/zen/go/v1").</param>
    /// <param name="apiKey">API key for authentication.</param>
    /// <param name="model">Model name.</param>
    /// <param name="headers">Headers sent on every request; one named here replaces the library's own value.</param>
    /// <param name="sessionHeader">The header that carries <see cref="LlmCompletionOptions.SessionId"/>,
    /// e.g. <c>x-opencode-session</c>; null sends none.</param>
    /// <param name="logger">Logger instance; never receives a header value.</param>
    /// <param name="requestTimeout">Optional default timeout for calls from this provider; null uses 120 seconds.</param>
    public OpenAICompatibleLlmProvider(
        string endpoint,
        string apiKey,
        string model,
        IReadOnlyDictionary<string, string>? headers,
        string? sessionHeader,
        ILogger<OpenAICompatibleLlmProvider>? logger = null,
        TimeSpan? requestTimeout = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(endpoint);
        ArgumentException.ThrowIfNullOrEmpty(model);

        ModelName = model;
        this.sessionHeader = string.IsNullOrWhiteSpace(sessionHeader) ? null : sessionHeader;
        this.configuredTimeout = requestTimeout;
        this.logger = logger ?? NullLogger<OpenAICompatibleLlmProvider>.Instance;

        // The request URI is composed as "{endpoint}/chat/completions", by keeping the whole endpoint
        // as the base address and using a RELATIVE path. The earlier form split "/v1" off the
        // endpoint and posted to the absolute path "/v1/chat/completions"; because an absolute path
        // replaces the base address's path entirely, that silently discarded any base path and sent
        // https://api.groq.com/openai/v1 to https://api.groq.com/v1/chat/completions. Endpoints with
        // no base path (api.openai.com/v1, api.perplexity.ai) resolve identically either way, so
        // this changes no existing behaviour — it only stops dropping base paths (REQ-RAG-034).
        var baseUri = endpoint.TrimEnd('/');
        completionsPath = "chat/completions";

        httpClient = new HttpClient
        {
            BaseAddress = new Uri(baseUri + "/"),
            // The effective timeout is enforced per-call through a linked cancellation token, so the
            // HttpClient timeout must never truncate a host token that allows more time (TR-RAG-010).
            Timeout = Timeout.InfiniteTimeSpan
        };

        if (!string.IsNullOrEmpty(apiKey))
        {
            httpClient.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", apiKey);
        }

        // Services such as OpenCode Go ask each client to name itself rather than send an HTTP library's name.
        httpClient.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", DefaultUserAgent);
        ApplyHeaders(httpClient, headers);
    }

    /// <summary>
    /// Creates an OpenAI-compatible provider with a caller-supplied <see cref="HttpClient"/>.
    /// </summary>
    /// <remarks>Test seam: allows a stubbed <see cref="HttpMessageHandler"/> to intercept requests.</remarks>
    /// <param name="httpClient">Pre-configured HTTP client (BaseAddress must be set).</param>
    /// <param name="model">Model name.</param>
    /// <param name="logger">Logger instance.</param>
    /// <param name="headers">Headers sent on every request.</param>
    /// <param name="sessionHeader">The header that carries the session id, or null for none.</param>
    /// <param name="requestTimeout">Optional default timeout for calls from this provider; null uses 120 seconds.</param>
    internal OpenAICompatibleLlmProvider(
        HttpClient httpClient,
        string model,
        ILogger<OpenAICompatibleLlmProvider>? logger = null,
        IReadOnlyDictionary<string, string>? headers = null,
        string? sessionHeader = null,
        TimeSpan? requestTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        this.httpClient = httpClient;
        ModelName = model;
        completionsPath = "/v1/chat/completions";
        this.sessionHeader = string.IsNullOrWhiteSpace(sessionHeader) ? null : sessionHeader;
        this.configuredTimeout = requestTimeout;
        this.logger = logger ?? NullLogger<OpenAICompatibleLlmProvider>.Instance;
        ApplyHeaders(httpClient, headers);
    }

    /// <summary>
    /// The absolute URI chat completions are posted to, composed from the base address and the
    /// relative completions path exactly as the request path is.
    /// </summary>
    /// <remarks>Test seam for REQ-RAG-034: lets endpoint composition be asserted without a network call.</remarks>
    internal Uri EffectiveCompletionsUri => new(httpClient.BaseAddress!, completionsPath);

    /// <summary>
    /// Gets the top-level fields added to every request body, from the connector's
    /// <see cref="LlmConnectorDescriptor.RequestBodyFields"/> (REQ-RAG-131); a field the provider sets itself wins.
    /// </summary>
    internal IReadOnlyDictionary<string, object>? BodyFields { get; init; }

    /// <summary>The header the session id travels in, or null for none.</summary>
    /// <remarks>Test seam for REQ-RAG-109: lets connector wiring be asserted without a network call.</remarks>
    internal string? SessionHeaderName => sessionHeader;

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
        var json = JsonSerializer.Serialize(request);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        using var requestMessage = CreateRequest(content, options);
        var response = await httpClient.SendAsync(requestMessage, callToken).ConfigureAwait(false);
        await LlmHttpGuard.EnsureSuccessAsync(response, callToken).ConfigureAwait(false);

        var responseJson = await response.Content.ReadAsStringAsync(callToken).ConfigureAwait(false);
        var result = JsonSerializer.Deserialize<OpenAIChatResponse>(responseJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidOperationException("Failed to parse response");

        sw.Stop();

        var choice = result.Choices?.FirstOrDefault();
        var inputTokens = result.Usage?.PromptTokens ?? 0;
        var outputTokens = result.Usage?.CompletionTokens ?? 0;
        var reasoningTokens = result.Usage?.ReasoningTokens ?? 0;
        var cacheReadTokens = result.Usage?.CachedTokens ?? 0;
        var isEstimated = result.Usage is null;
        var toolCalls = ParseToolCalls(choice?.Message?.ToolCalls);

        var (thinking, answer) = ThinkBlockSplitter.Split(choice?.Message?.Content, choice?.Message?.ReasoningContent ?? choice?.Message?.Reasoning);

        var llmResponse = new LlmResponse
        {
            Content = answer,
            Thinking = thinking,
            ToolCalls = toolCalls,
            Usage = new TokenUsage
            {
                InputTokens = inputTokens,
                OutputTokens = outputTokens,
                ReasoningTokens = reasoningTokens,
                IsEstimated = isEstimated,
                Route = Route,
                CallerTag = options?.CallerTag,
                CacheReadTokens = cacheReadTokens,
                ModelName = options?.Model ?? ModelName,
                ProviderName = Name
            },
            FinishReason = choice?.FinishReason ?? "stop",
            ModelName = result.Model ?? ModelName
        };

        TokenUsageTracker.PriceFromBuiltInTable(llmResponse.Usage);
        RaiseCompletionEvent(llmResponse.Usage, sw.Elapsed, false, llmResponse.HasToolCalls);
        return llmResponse;
    }

    /// <inheritdoc/>
    /// <remarks>The text-only projection of <see cref="ChatStreamEventsAsync"/> (REQ-RAG-067).</remarks>
    public IAsyncEnumerable<string> ChatStreamAsync(IReadOnlyList<ChatMessage> messages, LlmCompletionOptions? options = null, CancellationToken cancellationToken = default) =>
        ChatStreamEventsAsync(messages, options, cancellationToken).ToTextStreamAsync(cancellationToken);

    /// <inheritdoc/>
    public async IAsyncEnumerable<LlmStreamEvent> ChatStreamEventsAsync(IReadOnlyList<ChatMessage> messages, LlmCompletionOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var timeoutCts = LlmTimeoutHelper.CreateLinkedTokenSource(options, configuredTimeout, cancellationToken);
        var callToken = timeoutCts?.Token ?? cancellationToken;

        var sw = Stopwatch.StartNew();
        var request = BuildRequest(messages, options, stream: true);
        var json = JsonSerializer.Serialize(request);
        var content = new StringContent(json, Encoding.UTF8, "application/json");

        using var requestMessage = CreateRequest(content, options);
        var response = await httpClient.SendAsync(requestMessage, HttpCompletionOption.ResponseHeadersRead, callToken).ConfigureAwait(false);
        await LlmHttpGuard.EnsureSuccessAsync(response, callToken).ConfigureAwait(false);

        var stream = await response.Content.ReadAsStreamAsync(callToken).ConfigureAwait(false);
        using var reader = new StreamReader(stream);

        var context = new StreamReadContext(Name, options?.Model ?? ModelName, messages, EstimateTokenCount, (usage, involvedToolCalls) =>
            RaiseCompletionEvent(usage, sw.Elapsed, true, involvedToolCalls), Route, options?.CallerTag);

        await foreach (var streamEvent in OpenAIStreamReader.ReadAsync(reader, context, callToken).ConfigureAwait(false))
        {
            yield return streamEvent;
        }
    }

    /// <inheritdoc/>
    public async Task<T> CompleteAsync<T>(string prompt, LlmCompletionOptions? options = null, CancellationToken cancellationToken = default) where T : class
    {
        var jsonPrompt = $"{prompt}\n\nRespond with valid JSON only.";
        var request = options?.Clone() ?? new LlmCompletionOptions();
        request.SystemPrompt ??= "You are a helpful assistant that responds only with valid JSON.";
        request.JsonMode = true;
        request.Tools = null;
        request.ToolChoice = null;
        var model = request.Model ?? ModelName;
        if (jsonObjectRefusals.ContainsKey(model))
        {
            request.JsonSchema ??= JsonSchemaBuilder.Build(typeof(T));
        }

        LlmResponse response;
        try
        {
            response = await CompleteAsync(jsonPrompt, request, cancellationToken).ConfigureAwait(false);
        }
        catch (LlmHttpException ex) when (request.JsonSchema is null && IsJsonObjectRefusal(ex))
        {
            // LM Studio takes json_schema or text only (REQ-RAG-008, AstroLyfe TR-RAG-002).
            jsonObjectRefusals[model] = true;
            request.JsonSchema = JsonSchemaBuilder.Build(typeof(T));
            response = await CompleteAsync(jsonPrompt, request, cancellationToken).ConfigureAwait(false);
        }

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

    /// <summary>Whether the service refused <c>response_format: json_object</c>, which is all the library had sent.</summary>
    /// <remarks>Some servers echo the request in the error for any field, so the echoed
    /// <c>"type": "json_object"</c> pair is set aside before looking for the words of a refusal.</remarks>
    private bool IsJsonObjectRefusal(LlmHttpException exception)
    {
        if (exception.StatusCode is not (System.Net.HttpStatusCode.BadRequest or System.Net.HttpStatusCode.UnprocessableEntity)
            || BodyFields?.ContainsKey("response_format") == true
            || exception.ResponseBody is null)
        {
            return false;
        }

        return JsonObjectRefusalWords.IsMatch(EchoedJsonObjectType.Replace(exception.ResponseBody, string.Empty));
    }

    /// <summary>The <c>type: json_object</c> pair of an echoed request, as JSON, escaped JSON or an object's repr.</summary>
    private static readonly Regex EchoedJsonObjectType = new(
        """type\\*["']?\s*[:=]\s*\\*["']json_object\\*["']""", RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));

    /// <summary>json_object by name, or the response_format type as text or as a validation error's location.</summary>
    private static readonly Regex JsonObjectRefusalWords = new(
        """json_object|response_format(\.| )type|response_format\\*["'],\s*\\*["']type""",
        RegexOptions.IgnoreCase, TimeSpan.FromSeconds(1));

    private static JsonElement ParseSchema(string schema)
    {
        try
        {
            return JsonSerializer.Deserialize<JsonElement>(schema);
        }
        catch (JsonException ex)
        {
            throw new ArgumentException($"{nameof(LlmCompletionOptions)}.{nameof(LlmCompletionOptions.JsonSchema)} is not valid JSON.", nameof(schema), ex);
        }
    }

    private HttpRequestMessage CreateRequest(HttpContent content, LlmCompletionOptions? options)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, completionsPath) { Content = content };
        if (sessionHeader is not null)
        {
            var sessionId = string.IsNullOrWhiteSpace(options?.SessionId) ? defaultSessionId : options.SessionId;
            request.Headers.TryAddWithoutValidation(sessionHeader, sessionId);
        }

        return request;
    }

    private static void ApplyHeaders(HttpClient client, IReadOnlyDictionary<string, string>? headers)
    {
        if (headers is null) return;

        foreach (var header in headers)
        {
            if (string.IsNullOrWhiteSpace(header.Key)) continue;

            client.DefaultRequestHeaders.Remove(header.Key);
            client.DefaultRequestHeaders.TryAddWithoutValidation(header.Key, header.Value);
        }
    }

    private object BuildRequest(IReadOnlyList<ChatMessage> messages, LlmCompletionOptions? options, bool stream)
    {
        var apiMessages = messages.Select(m =>
        {
            var msg = new Dictionary<string, object> { ["role"] = m.Role };
            if (m.Content is not null || m.Parts is { Count: > 0 })
            {
                msg["content"] = OpenAIMessageMapper.BuildContent(m);
            }
            if (m.ToolCallId is not null) msg["tool_call_id"] = m.ToolCallId;
            if (m.ToolCalls is { Count: > 0 })
            {
                msg["tool_calls"] = m.ToolCalls.Select(tc => new
                {
                    id = tc.Id,
                    type = "function",
                    function = new { name = tc.Name, arguments = tc.ArgumentsJson }
                }).ToList();
            }
            return msg;
        }).ToList();

        var request = new Dictionary<string, object>
        {
            ["model"] = options?.Model ?? ModelName,
            ["messages"] = apiMessages,
            ["stream"] = stream
        };

        if (stream)
        {
            // Ask the server to append a final usage chunk to the stream (TR-RAG-002)
            request["stream_options"] = new Dictionary<string, object> { ["include_usage"] = true };
        }

        // REQ-RAG-043: prefix caching on these services is automatic; only the routing key is
        // expressible on the wire. See PromptCacheOptions for what is intentionally not sent.
        OpenAIMessageMapper.ApplyPromptCache(request, options?.PromptCache);

        if (options?.Temperature is not null) request["temperature"] = options.Temperature.Value;
        if (options?.MaxTokens is not null) request["max_tokens"] = options.MaxTokens.Value;
        if (options?.TopP is not null) request["top_p"] = options.TopP.Value;
        if (options?.FrequencyPenalty is not null) request["frequency_penalty"] = options.FrequencyPenalty.Value;
        if (options?.PresencePenalty is not null) request["presence_penalty"] = options.PresencePenalty.Value;
        if (options?.StopSequences is not null) request["stop"] = options.StopSequences;
        if (options?.Seed is not null) request["seed"] = options.Seed.Value;

        // Merge connector body fields first so provider-specific reasoning controls can deep-merge
        // nested structures such as Venice's venice_parameters (REQ-RAG-135).
        if (BodyFields is not null)
        {
            foreach (var field in BodyFields)
            {
                request.TryAdd(field.Key, field.Value);
            }
        }

        ApplyReasoningControls(request, options);

        // A response_format the caller put in the connector's body fields is never overwritten.
        if (!string.IsNullOrWhiteSpace(options?.JsonSchema))
        {
            if (!request.ContainsKey("response_format"))
            {
                request["response_format"] = new
                {
                    type = "json_schema",
                    json_schema = new { name = "response", schema = ParseSchema(options.JsonSchema) }
                };
            }
        }
        else if (options?.JsonMode == true)
        {
            request.TryAdd("response_format", new { type = "json_object" });
        }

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

            if (options.ToolChoice is not null)
                request["tool_choice"] = options.ToolChoice;
        }

        return request;
    }

    private static List<ToolCall>? ParseToolCalls(List<OpenAIToolCall>? apiToolCalls)
    {
        if (apiToolCalls is not { Count: > 0 }) return null;

        return apiToolCalls.Select(tc => new ToolCall
        {
            Id = tc.Id ?? Guid.NewGuid().ToString(),
            Name = tc.Function?.Name ?? string.Empty,
            ArgumentsJson = tc.Function?.Arguments ?? "{}"
        }).ToList();
    }

    private void ApplyReasoningControls(Dictionary<string, object> request, LlmCompletionOptions? options)
    {
        if (options is null) return;

        if (ReasoningControlStyle == ReasoningControlStyle.Venice)
        {
            // Venice nests its reasoning switches under venice_parameters. Preserve the existing
            // parameters (e.g. include_venice_system_prompt) and merge the reasoning controls.
            if (!request.TryGetValue("venice_parameters", out var existing) ||
                existing is not Dictionary<string, object> veniceParameters)
            {
                veniceParameters = new Dictionary<string, object>();
            }

            if (options.DisableReasoning)
            {
                veniceParameters["disable_thinking"] = true;
                veniceParameters["strip_thinking_response"] = true;
            }

            if (options.MaxReasoningTokens is > 0)
            {
                veniceParameters["max_thinking_tokens"] = options.MaxReasoningTokens.Value;
            }

            if (veniceParameters.Count > 0)
            {
                request["venice_parameters"] = veniceParameters;
            }

            return;
        }

        // Standard OpenAI-style reasoning controls.
        if (options.DisableReasoning)
        {
            // OpenAI does not have an explicit "off" switch; map disable to the lowest effort.
            request["reasoning_effort"] = "low";
        }
        else if (!string.IsNullOrWhiteSpace(options.ReasoningEffort))
        {
            request["reasoning_effort"] = options.ReasoningEffort;
        }

        if (options.MaxReasoningTokens is > 0)
        {
            request["max_reasoning_tokens"] = options.MaxReasoningTokens.Value;
        }
    }

    private void RaiseCompletionEvent(TokenUsage usage, TimeSpan duration, bool isStreaming, bool involvedToolCalls)
    {
        TechieRagTelemetry.RecordLlmCompletion(
            Name, ModelName, usage.InputTokens, usage.OutputTokens, duration, isStreaming,
            usage.CacheReadTokens, usage.CacheWriteTokens);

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
}
