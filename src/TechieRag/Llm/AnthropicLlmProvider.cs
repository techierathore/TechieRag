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
/// LLM provider implementation for Anthropic Claude API.
/// </summary>
/// <remarks>
/// <para><b>Purpose:</b> Enables LLM interactions using Anthropic's Claude models
/// via the Messages API, supporting chat, streaming, and tool use.</para>
/// <para><b>API Differences:</b> Anthropic uses a different API format than OpenAI:
/// system message is a top-level field, not in the messages array.
/// Tool use returns content blocks with type "tool_use" instead of "tool_calls".</para>
/// </remarks>
public class AnthropicLlmProvider : ILlmProvider, IMultimodalLlmProvider
{
    /// <summary>The <c>anthropic-version</c> header every request sends.</summary>
    internal const string ApiVersion = "2023-06-01";

    private readonly HttpClient httpClient;
    private readonly Uri messagesUri;
    private readonly int defaultMaxTokens;
    private readonly ILogger<AnthropicLlmProvider> logger;
    private readonly TimeSpan? configuredTimeout;

    /// <inheritdoc/>
    public string Name => "Anthropic";

    /// <inheritdoc/>
    public string ModelName { get; }

    /// <inheritdoc/>
    public string? Route { get; init; }

    /// <inheritdoc/>
    public bool SupportsToolCalling => true;

    /// <inheritdoc/>
    public bool SupportsStreaming => true;

    /// <inheritdoc/>
    /// <remarks>Images are encoded as native <c>image</c> content blocks, inline or by URL (REQ-RAG-039).</remarks>
    public bool SupportsInput(ChatContentKind kind) =>
        kind is ChatContentKind.Text or ChatContentKind.Image;

    /// <inheritdoc/>
    public event EventHandler<LlmCompletionEventArgs>? OnCompletionCompleted;

    /// <summary>
    /// Creates a new Anthropic LLM provider instance.
    /// </summary>
    /// <param name="apiKey">Anthropic API key.</param>
    /// <param name="model">Model name (e.g., "claude-sonnet-4-5-20250929").</param>
    /// <param name="endpoint">API endpoint (defaults to https://api.anthropic.com). Its path is kept, so an
    /// Anthropic-compatible service such as <c>https://api.z.ai/api/anthropic</c> is reached at
    /// <c>{endpoint}/v1/messages</c>; an endpoint that already ends in <c>/v1</c> is not given a second one (REQ-RAG-133).</param>
    /// <param name="maxTokens">Default max output tokens.</param>
    /// <param name="logger">Logger instance.</param>
    /// <param name="requestTimeout">Optional default timeout for calls from this provider; null uses 120 seconds.</param>
    public AnthropicLlmProvider(string apiKey, string model = "claude-sonnet-4-5-20250929", string? endpoint = null, int maxTokens = 2048, ILogger<AnthropicLlmProvider>? logger = null, TimeSpan? requestTimeout = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(apiKey);
        ArgumentException.ThrowIfNullOrEmpty(model);

        ModelName = model;
        defaultMaxTokens = maxTokens;
        this.logger = logger ?? NullLogger<AnthropicLlmProvider>.Instance;
        configuredTimeout = requestTimeout;

        var versionedBase = VersionedBase(endpoint ?? "https://api.anthropic.com");
        messagesUri = new Uri(versionedBase, "messages");
        httpClient = new HttpClient
        {
            BaseAddress = versionedBase,
            // The effective timeout is enforced per-call through a linked cancellation token, so the
            // HttpClient timeout must never truncate a host token that allows more time (TR-RAG-010).
            Timeout = Timeout.InfiniteTimeSpan
        };
        httpClient.DefaultRequestHeaders.Add("x-api-key", apiKey);
        httpClient.DefaultRequestHeaders.Add("anthropic-version", ApiVersion);
    }

    /// <summary>
    /// Creates an Anthropic provider with a caller-supplied <see cref="HttpClient"/>.
    /// </summary>
    /// <remarks>Test seam: allows a stubbed <see cref="HttpMessageHandler"/> to intercept requests.</remarks>
    /// <param name="httpClient">Pre-configured HTTP client (BaseAddress must be set).</param>
    /// <param name="model">Model name.</param>
    /// <param name="maxTokens">Default max output tokens.</param>
    /// <param name="logger">Logger instance.</param>
    /// <param name="requestTimeout">Optional default timeout for calls from this provider; null uses 120 seconds.</param>
    internal AnthropicLlmProvider(HttpClient httpClient, string model, int maxTokens = 2048, ILogger<AnthropicLlmProvider>? logger = null, TimeSpan? requestTimeout = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        this.httpClient = httpClient;
        messagesUri = httpClient.BaseAddress is null
            ? new Uri("/v1/messages", UriKind.Relative)
            : new Uri(VersionedBase(httpClient.BaseAddress.ToString()), "messages");
        ModelName = model;
        defaultMaxTokens = maxTokens;
        this.logger = logger ?? NullLogger<AnthropicLlmProvider>.Instance;
        configuredTimeout = requestTimeout;
    }

    /// <summary>The absolute URI messages are posted to.</summary>
    /// <remarks>Test seam for REQ-RAG-133: lets endpoint composition be asserted without a network call.</remarks>
    internal Uri EffectiveMessagesUri => messagesUri;

    /// <summary>
    /// The endpoint's <c>v1/</c> base, keeping any path the endpoint has (REQ-RAG-133). The request paths are
    /// relative to it; the earlier absolute <c>/v1/messages</c> replaced the endpoint's path, so
    /// <c>https://api.z.ai/api/anthropic</c> was sent to <c>https://api.z.ai/v1/messages</c>.
    /// </summary>
    /// <param name="endpoint">The service's base URL, with or without a trailing <c>/v1</c>.</param>
    /// <returns>The base URI ending in <c>/v1/</c>.</returns>
    internal static Uri VersionedBase(string endpoint)
    {
        var trimmed = endpoint.TrimEnd('/');
        return new Uri(trimmed.EndsWith("/v1", StringComparison.OrdinalIgnoreCase) ? trimmed + "/" : trimmed + "/v1/");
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
        var request = BuildAnthropicRequest(messages, options);
        using var response = await SendAsync(request, streaming: false, callToken).ConfigureAwait(false);

        var responseJson = await response.Content.ReadAsStringAsync(callToken).ConfigureAwait(false);
        var result = JsonSerializer.Deserialize<AnthropicResponse>(responseJson, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidOperationException("Failed to parse Anthropic response");

        sw.Stop();

        var textContent = ExtractText(result.Content);
        var toolCalls = ExtractToolCalls(result.Content);
        var (thinking, providerState) = ExtractThinking(result.Content);
        var inputTokens = result.Usage?.InputTokens ?? 0;
        var outputTokens = result.Usage?.OutputTokens ?? 0;
        var cacheReadTokens = result.Usage?.CacheReadInputTokens ?? 0;
        var cacheWriteTokens = result.Usage?.CacheCreationInputTokens ?? 0;

        var llmResponse = new LlmResponse
        {
            Content = textContent,
            Thinking = thinking,
            ProviderState = providerState,
            ToolCalls = toolCalls,
            Usage = new TokenUsage
            {
                InputTokens = inputTokens,
                OutputTokens = outputTokens,
                CacheReadTokens = cacheReadTokens,
                CacheWriteTokens = cacheWriteTokens,
                IsEstimated = result.Usage is null,
                Route = Route,
                CallerTag = options?.CallerTag,
                ModelName = options?.Model ?? ModelName,
                ProviderName = Name
            },
            FinishReason = result.StopReason == "tool_use" ? "tool_calls" : result.StopReason ?? "stop",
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
    /// <remarks>Anthropic streams a <c>tool_use</c> block's input as <c>input_json_delta</c> fragments;
    /// they are assembled and the call is emitted when its block stops (REQ-RAG-067 / BRD-110).</remarks>
    public async IAsyncEnumerable<LlmStreamEvent> ChatStreamEventsAsync(IReadOnlyList<ChatMessage> messages, LlmCompletionOptions? options = null, [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        using var timeoutCts = LlmTimeoutHelper.CreateLinkedTokenSource(options, configuredTimeout, cancellationToken);
        var callToken = timeoutCts?.Token ?? cancellationToken;

        var sw = Stopwatch.StartNew();
        var request = BuildAnthropicRequest(messages, options);
        request["stream"] = true;
        using var response = await SendAsync(request, streaming: true, callToken).ConfigureAwait(false);

        var stream = await response.Content.ReadAsStreamAsync(callToken).ConfigureAwait(false);
        using var reader = new StreamReader(stream);

        var state = new AnthropicStreamState();

        // ReadLineAsync returning null is end of stream; EndOfStream would block synchronously (CA2024).
        while (await reader.ReadLineAsync(callToken).ConfigureAwait(false) is { } line)
        {
            if (string.IsNullOrEmpty(line)) continue;

            if (line.StartsWith("event: "))
            {
                if (line["event: ".Length..] == "message_stop") break;
                continue;
            }

            if (!line.StartsWith("data: ")) continue;

            var streamEvent = state.Apply(JsonSerializer.Deserialize<JsonElement>(line["data: ".Length..]));
            if (streamEvent is not null)
            {
                yield return streamEvent;
            }
        }

        if (state.TakeHeldToolCall() is { } heldToolCall)
        {
            yield return heldToolCall;
        }

        var context = new StreamReadContext(Name, options?.Model ?? ModelName, messages, EstimateTokenCount, (_, _) => { }, Route, options?.CallerTag);
        var usage = context.BuildUsage(state.InputTokens, state.OutputTokens, state.CacheReadTokens, state.OutputText.ToString(), state.CacheWriteTokens);
        sw.Stop();
        RaiseCompletionEvent(usage, sw.Elapsed, true, state.ToolCallCount > 0);

        var finishReason = state.StopReason == "tool_use" ? "tool_calls" : state.StopReason ?? (state.ToolCallCount > 0 ? "tool_calls" : "stop");
        yield return LlmStreamEvent.FromCompleted(usage, finishReason, ModelName, state.ProviderState, state.IncompleteToolCall);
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

    /// <summary>
    /// Posts a request and returns the successful response. When the service refuses a sampling option the request
    /// carried (HTTP 400 naming <c>temperature</c>, <c>top_p</c> or <c>top_k</c>), the call is sent once more without
    /// them and the model is remembered, so later calls leave them out from the start (REQ-RAG-158, Sevak TR-RAG-063).
    /// </summary>
    /// <param name="request">The request body; the sampling options are removed from it on a retry.</param>
    /// <param name="streaming">Whether to read the response as a stream (headers first).</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The successful response; the caller disposes it.</returns>
    /// <exception cref="LlmHttpException">The service refused the call, including the retry.</exception>
    private async Task<HttpResponseMessage> SendAsync(Dictionary<string, object> request, bool streaming, CancellationToken cancellationToken)
    {
        var response = await SendOnceAsync(request, streaming, cancellationToken).ConfigureAwait(false);
        try
        {
            await LlmHttpGuard.EnsureSuccessAsync(response, cancellationToken).ConfigureAwait(false);
            return response;
        }
        catch (LlmHttpException exception) when (AnthropicSamplingSupport.IsSamplingRefusal(exception, request))
        {
            response.Dispose();
            var model = (string)request["model"];
            logger.LogWarning("Model {Model} refused a sampling option ({ProviderMessage}); sending the call again without temperature, top_p and top_k", model, exception.ProviderMessage);
            AnthropicSamplingSupport.Learn(model);
            AnthropicSamplingSupport.RemoveSampling(request);
        }
        catch
        {
            response.Dispose();
            throw;
        }

        var retry = await SendOnceAsync(request, streaming, cancellationToken).ConfigureAwait(false);
        try
        {
            await LlmHttpGuard.EnsureSuccessAsync(retry, cancellationToken).ConfigureAwait(false);
            return retry;
        }
        catch
        {
            retry.Dispose();
            throw;
        }
    }

    /// <summary>Serialises and posts one request.</summary>
    /// <param name="request">The request body.</param>
    /// <param name="streaming">Whether to return as soon as the headers arrive.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The response, successful or not.</returns>
    private async Task<HttpResponseMessage> SendOnceAsync(Dictionary<string, object> request, bool streaming, CancellationToken cancellationToken)
    {
        var json = JsonSerializer.Serialize(request);
        using var requestMessage = new HttpRequestMessage(HttpMethod.Post, messagesUri)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        var completion = streaming ? HttpCompletionOption.ResponseHeadersRead : HttpCompletionOption.ResponseContentRead;
        return await httpClient.SendAsync(requestMessage, completion, cancellationToken).ConfigureAwait(false);
    }

    private Dictionary<string, object> BuildAnthropicRequest(IReadOnlyList<ChatMessage> messages, LlmCompletionOptions? options)
    {
        var request = new Dictionary<string, object>
        {
            ["model"] = options?.Model ?? ModelName,
            ["max_tokens"] = options?.MaxTokens ?? defaultMaxTokens
        };

        var cache = options?.PromptCache;

        // Anthropic: system message is a top-level field
        var systemMsg = messages.FirstOrDefault(m => m.Role == "system");
        if (systemMsg is not null)
        {
            // The plain-string form has nowhere to hang cache_control, so caching the system prompt
            // forces the block-array form (REQ-RAG-043). Uncached callers keep the simpler shape.
            if (cache?.CacheSystemPrompt == true)
            {
                var systemBlock = new Dictionary<string, object>
                {
                    ["type"] = "text",
                    ["text"] = systemMsg.Content ?? string.Empty,
                    ["cache_control"] = BuildCacheControl(cache)
                };
                request["system"] = new List<object> { systemBlock };
            }
            else
            {
                request["system"] = systemMsg.Content ?? string.Empty;
            }
        }

        // Map non-system messages
        var apiMessages = messages
            .Where(m => m.Role != "system")
            .Select(m =>
            {
                if (m.Role == "tool")
                {
                    return new Dictionary<string, object>
                    {
                        ["role"] = "user",
                        ["content"] = new[]
                        {
                            new Dictionary<string, object>
                            {
                                ["type"] = "tool_result",
                                ["tool_use_id"] = m.ToolCallId ?? string.Empty,
                                ["content"] = m.Content ?? string.Empty
                            }
                        }
                    };
                }

                IReadOnlyList<JsonElement> thinkingBlocks = m.Role == "assistant" ? AnthropicThinking.FromProviderState(m.ProviderState) : [];
                if (m.ToolCalls is { Count: > 0 } || thinkingBlocks.Count > 0)
                {
                    // The turn's signed thinking blocks go back first and unchanged: with thinking on, the
                    // service refuses a tool-use turn that lost them (REQ-RAG-139).
                    var contentBlocks = new List<object>(thinkingBlocks.Cast<object>());
                    if (!string.IsNullOrEmpty(m.Content))
                    {
                        contentBlocks.Add(new Dictionary<string, object> { ["type"] = "text", ["text"] = m.Content });
                    }
                    foreach (var tc in m.ToolCalls ?? [])
                    {
                        contentBlocks.Add(new Dictionary<string, object>
                        {
                            ["type"] = "tool_use",
                            ["id"] = tc.Id,
                            ["name"] = tc.Name,
                            ["input"] = JsonSerializer.Deserialize<JsonElement>(tc.ArgumentsJson)
                        });
                    }
                    ApplyCacheBoundary(contentBlocks, m, cache);
                    return new Dictionary<string, object> { ["role"] = "assistant", ["content"] = contentBlocks };
                }

                // Multimodal (REQ-RAG-039) and cache breakpoints (REQ-RAG-043) both need the block-array
                // form. Everything else stays on the plain string, which is what the vast majority of
                // messages are and what the API documents as the common case.
                var needsBlocks = m.Parts is { Count: > 0 } || (cache is not null && m.CacheBoundary);
                if (needsBlocks)
                {
                    var blocks = BuildContentBlocks(m);
                    ApplyCacheBoundary(blocks, m, cache);
                    return new Dictionary<string, object> { ["role"] = m.Role, ["content"] = blocks };
                }

                return new Dictionary<string, object>
                {
                    ["role"] = m.Role,
                    ["content"] = m.Content ?? string.Empty
                };
            }).ToList();

        request["messages"] = apiMessages;

        // Thinking (REQ-RAG-139): the budget counts inside max_tokens, which must stay above it, and the
        // service refuses a changed temperature or top_p while thinking is on.
        if (AnthropicThinking.Budget(options) is { } budget)
        {
            request["thinking"] = new Dictionary<string, object> { ["type"] = "enabled", ["budget_tokens"] = budget };
            var maxTokens = (int)request["max_tokens"];
            if (maxTokens <= budget) request["max_tokens"] = budget + maxTokens;
        }
        else if (AnthropicSamplingSupport.TakesSampling((string)request["model"]))
        {
            // Claude Fable, Opus 4.7+ and generation 5 refuse sampling options with a 400, so they are sent only to
            // a model that takes them; one option set then works for every provider (REQ-RAG-158, Sevak TR-RAG-063).
            if (options?.Temperature is not null) request["temperature"] = options.Temperature.Value;
            if (options?.TopP is not null) request["top_p"] = options.TopP.Value;
        }

        if (options?.StopSequences is not null) request["stop_sequences"] = options.StopSequences;

        // Tool definitions
        if (options?.Tools is { Count: > 0 })
        {
            var toolDefinitions = options.Tools.Select(t => new Dictionary<string, object>
            {
                ["name"] = t.Name,
                ["description"] = t.Description,
                ["input_schema"] = JsonSerializer.Deserialize<JsonElement>(t.ParametersSchema)
            }).ToList();

            // Anthropic caches the prefix up to a breakpoint, so the marker goes on the LAST tool:
            // that covers the whole tool block and the system prompt ahead of it in one entry
            // (REQ-RAG-043). Marking the first tool would cache almost nothing.
            if (cache?.CacheToolDefinitions == true && toolDefinitions.Count > 0)
            {
                toolDefinitions[^1]["cache_control"] = BuildCacheControl(cache);
            }

            request["tools"] = toolDefinitions;

            if (options.ToolChoice is not null)
            {
                request["tool_choice"] = options.ToolChoice switch
                {
                    "auto" => new Dictionary<string, object> { ["type"] = "auto" },
                    "none" => new Dictionary<string, object> { ["type"] = "none" },
                    "required" => new Dictionary<string, object> { ["type"] = "any" },
                    _ => new Dictionary<string, object> { ["type"] = "tool", ["name"] = options.ToolChoice }
                };
            }
        }

        return request;
    }

    /// <summary>Builds Anthropic content blocks for one message, images included (REQ-RAG-039).</summary>
    private static List<object> BuildContentBlocks(ChatMessage message)
    {
        var blocks = new List<object>();

        if (message.Parts is { Count: > 0 })
        {
            foreach (var part in message.Parts)
            {
                if (part.Kind == ChatContentKind.Image && part.Image is not null)
                {
                    blocks.Add(new Dictionary<string, object>
                    {
                        ["type"] = "image",
                        ["source"] = part.Image.IsInline
                            ? new Dictionary<string, object>
                            {
                                ["type"] = "base64",
                                ["media_type"] = part.Image.MediaType,
                                ["data"] = part.Image.Base64Data!
                            }
                            : new Dictionary<string, object>
                            {
                                ["type"] = "url",
                                ["url"] = part.Image.Url!.ToString()
                            }
                    });
                }
                else if (!string.IsNullOrEmpty(part.Text))
                {
                    blocks.Add(new Dictionary<string, object> { ["type"] = "text", ["text"] = part.Text });
                }
            }
        }
        else if (!string.IsNullOrEmpty(message.Content))
        {
            blocks.Add(new Dictionary<string, object> { ["type"] = "text", ["text"] = message.Content });
        }

        // The API rejects an empty content array. A message with neither text nor parts is a caller
        // bug, but failing it here with an empty text block beats a 400 with no line number.
        if (blocks.Count == 0)
        {
            blocks.Add(new Dictionary<string, object> { ["type"] = "text", ["text"] = string.Empty });
        }

        return blocks;
    }

    /// <summary>Marks the end of the cacheable prefix on the last block of a message (REQ-RAG-043).</summary>
    private static void ApplyCacheBoundary(List<object> blocks, ChatMessage message, PromptCacheOptions? cache)
    {
        if (cache is null || !message.CacheBoundary || blocks.Count == 0) return;

        if (blocks[^1] is Dictionary<string, object> lastBlock)
        {
            lastBlock["cache_control"] = BuildCacheControl(cache);
        }
    }

    /// <summary>Builds the Anthropic <c>cache_control</c> value for the requested lifetime (REQ-RAG-043).</summary>
    private static Dictionary<string, object> BuildCacheControl(PromptCacheOptions cache)
    {
        var control = new Dictionary<string, object> { ["type"] = "ephemeral" };

        // Anthropic offers two tiers, not a free-form duration. Anything an hour or longer takes the
        // 1h tier; everything shorter takes the default 5m tier, which is left unstated so that a
        // caller asking for the default does not depend on the extended-TTL beta being enabled.
        if (cache.Ttl is { } ttl && ttl >= TimeSpan.FromHours(1))
        {
            control["ttl"] = "1h";
        }

        return control;
    }

    private static string? ExtractText(List<AnthropicContentBlock>? contentBlocks)
    {
        if (contentBlocks is null) return null;
        var texts = contentBlocks.Where(b => b.Type == "text").Select(b => b.Text);
        var joined = string.Join("", texts);
        return string.IsNullOrEmpty(joined) ? null : joined;
    }

    /// <summary>The thinking text of a whole reply and its signed blocks for the next call (REQ-RAG-139).</summary>
    /// <remarks>A <c>redacted_thinking</c> block has no readable text; it is kept for the next call only.</remarks>
    private static (string? Thinking, string? ProviderState) ExtractThinking(List<AnthropicContentBlock>? contentBlocks)
    {
        if (contentBlocks is null) return (null, null);

        var blocks = new List<object>();
        var text = new StringBuilder();
        foreach (var block in contentBlocks)
        {
            if (block.Type == "thinking")
            {
                text.Append(block.Thinking);
                blocks.Add(AnthropicThinking.Block(block.Thinking ?? string.Empty, block.Signature ?? string.Empty));
            }
            else if (block.Type == "redacted_thinking")
            {
                blocks.Add(new Dictionary<string, object> { ["type"] = "redacted_thinking", ["data"] = block.Data ?? string.Empty });
            }
        }

        return (text.Length > 0 ? text.ToString() : null, AnthropicThinking.ToProviderState(blocks));
    }

    private static List<ToolCall>? ExtractToolCalls(List<AnthropicContentBlock>? contentBlocks)
    {
        if (contentBlocks is null) return null;

        var toolUses = contentBlocks
            .Where(b => b.Type == "tool_use")
            .Select(b => new ToolCall
            {
                Id = b.Id ?? Guid.NewGuid().ToString(),
                Name = b.Name ?? string.Empty,
                ArgumentsJson = b.Input is not null ? JsonSerializer.Serialize(b.Input) : "{}"
            }).ToList();

        return toolUses.Count > 0 ? toolUses : null;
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

    private class AnthropicResponse
    {
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        [JsonPropertyName("type")]
        public string? Type { get; set; }

        [JsonPropertyName("role")]
        public string? Role { get; set; }

        [JsonPropertyName("model")]
        public string? Model { get; set; }

        [JsonPropertyName("content")]
        public List<AnthropicContentBlock>? Content { get; set; }

        [JsonPropertyName("stop_reason")]
        public string? StopReason { get; set; }

        [JsonPropertyName("usage")]
        public AnthropicUsage? Usage { get; set; }
    }

    private class AnthropicContentBlock
    {
        [JsonPropertyName("type")]
        public string? Type { get; set; }

        [JsonPropertyName("text")]
        public string? Text { get; set; }

        [JsonPropertyName("id")]
        public string? Id { get; set; }

        [JsonPropertyName("name")]
        public string? Name { get; set; }

        [JsonPropertyName("input")]
        public JsonElement? Input { get; set; }

        /// <summary>The text of a <c>thinking</c> block (REQ-RAG-139).</summary>
        [JsonPropertyName("thinking")]
        public string? Thinking { get; set; }

        /// <summary>The signature of a <c>thinking</c> block.</summary>
        [JsonPropertyName("signature")]
        public string? Signature { get; set; }

        /// <summary>The encrypted data of a <c>redacted_thinking</c> block.</summary>
        [JsonPropertyName("data")]
        public string? Data { get; set; }
    }

    private class AnthropicUsage
    {
        [JsonPropertyName("input_tokens")]
        public int InputTokens { get; set; }

        [JsonPropertyName("output_tokens")]
        public int OutputTokens { get; set; }

        /// <summary>Prompt tokens written into the cache on this call (REQ-RAG-043).</summary>
        [JsonPropertyName("cache_creation_input_tokens")]
        public int CacheCreationInputTokens { get; set; }

        /// <summary>Prompt tokens served from the cache on this call (REQ-RAG-043).</summary>
        [JsonPropertyName("cache_read_input_tokens")]
        public int CacheReadInputTokens { get; set; }
    }
}
