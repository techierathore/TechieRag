using System.Runtime.CompilerServices;
using TechieRag.Models;

namespace TechieRag.Abstractions;

/// <summary>
/// Abstraction for Large Language Model (LLM) interaction services.
/// </summary>
/// <remarks>
/// <para><b>Purpose:</b> Provides a unified interface for text generation, chat completions,
/// streaming responses, and tool calling across different LLM providers.</para>
/// <para><b>Implementations:</b> OllamaLlmProvider, LmStudioLlmProvider,
/// OpenAICompatibleLlmProvider, AzureAIFoundryLlmProvider, GoogleGeminiLlmProvider,
/// AnthropicLlmProvider, ChatGptSubscriptionLlmProvider (REQ-RAG-069) in this package, and
/// LocalLlmProvider in <c>TechieRag.Local</c>. RetryHandler and FallbackLlmHandler wrap one or more
/// of them.</para>
/// </remarks>
public interface ILlmProvider
{
    /// <summary>Gets the display name of this LLM provider.</summary>
    string Name { get; }

    /// <summary>Gets the name of the LLM model being used.</summary>
    string ModelName { get; }

    /// <summary>Gets the route the provider was created for, for example <c>venice/qwen-3-6-plus</c>.</summary>
    /// <remarks>Null when the provider was created directly and no route is known.</remarks>
    string? Route => null;

    /// <summary>Gets whether this provider supports tool/function calling.</summary>
    bool SupportsToolCalling { get; }

    /// <summary>Gets whether this provider supports streaming responses.</summary>
    bool SupportsStreaming { get; }

    /// <summary>Generates a text completion for a single prompt.</summary>
    Task<LlmResponse> CompleteAsync(
        string prompt,
        LlmCompletionOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>Generates a streaming text completion for a single prompt.</summary>
    IAsyncEnumerable<string> CompleteStreamAsync(
        string prompt,
        LlmCompletionOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>Sends a multi-turn chat conversation and returns the assistant response.</summary>
    Task<LlmResponse> ChatAsync(
        IReadOnlyList<ChatMessage> messages,
        LlmCompletionOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>Sends a multi-turn chat conversation and streams the response.</summary>
    IAsyncEnumerable<string> ChatStreamAsync(
        IReadOnlyList<ChatMessage> messages,
        LlmCompletionOptions? options = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Sends a multi-turn chat conversation and streams typed events: text deltas as they arrive,
    /// each decided tool call, then one completed event with usage and finish reason
    /// (REQ-RAG-067 / BRD-110).
    /// </summary>
    /// <param name="messages">The conversation so far.</param>
    /// <param name="options">Completion options; <see cref="LlmCompletionOptions.Tools"/> are honoured.</param>
    /// <param name="cancellationToken">Token to cancel the stream.</param>
    /// <returns>The events of one model call, <see cref="LlmStreamEventKind.Completed"/> last.</returns>
    /// <remarks>
    /// <para>Additive with a default implementation (ADR-005), so a provider written before this
    /// method existed keeps compiling. The default calls <see cref="ChatAsync"/> when tools are
    /// supplied or streaming is unsupported (text arrives as one delta, then the tool calls), and
    /// otherwise projects <see cref="ChatStreamAsync"/> into text deltas with estimated usage.</para>
    /// <para>All eight built-in providers override it with a real streaming implementation, and
    /// their <see cref="ChatStreamAsync"/> is the text-only projection of it. A custom provider that
    /// does the same must override this method too, or the two defaults call each other.</para>
    /// </remarks>
    IAsyncEnumerable<LlmStreamEvent> ChatStreamEventsAsync(
        IReadOnlyList<ChatMessage> messages,
        LlmCompletionOptions? options = null,
        CancellationToken cancellationToken = default) =>
        Llm.LlmStreamEventFallback.StreamAsync(this, messages, options, cancellationToken);

    /// <summary>Generates a typed/structured response by requesting JSON output from the LLM.</summary>
    Task<T> CompleteAsync<T>(
        string prompt,
        LlmCompletionOptions? options = null,
        CancellationToken cancellationToken = default) where T : class;

    /// <summary>Estimates the token count for a given text.</summary>
    int EstimateTokenCount(string text);

    /// <summary>Event raised after each LLM completion, providing token usage metrics.</summary>
    event EventHandler<LlmCompletionEventArgs>? OnCompletionCompleted;
}

/// <summary>Event arguments for LLM completion telemetry.</summary>
public class LlmCompletionEventArgs : EventArgs
{
    /// <summary>Gets the usage record the call returns, when the provider passes it on.</summary>
    /// <remarks>A tracker that records this instance prices the call's own
    /// <see cref="LlmResponse.Usage"/>, the host's configured prices included (REQ-RAG-164).</remarks>
    public TokenUsage? Usage { get; init; }

    /// <summary>Gets the number of input/prompt tokens.</summary>
    public required int InputTokens { get; init; }

    /// <summary>Gets the number of output/completion tokens.</summary>
    /// <remarks>This includes reasoning tokens; see <see cref="ReasoningTokens"/>.</remarks>
    public required int OutputTokens { get; init; }

    /// <summary>Gets the total tokens (input + output).</summary>
    public int TotalTokens => InputTokens + OutputTokens;

    /// <summary>Gets the number of reasoning tokens reported by the provider.</summary>
    /// <remarks>Included in <see cref="OutputTokens"/>, not additional to it.</remarks>
    public int ReasoningTokens { get; init; }

    /// <summary>Gets whether any token count was estimated because the provider sent none.</summary>
    public bool IsEstimated { get; init; }

    /// <summary>Gets the duration of the LLM operation.</summary>
    public required TimeSpan Duration { get; init; }

    /// <summary>Gets the model name used.</summary>
    public required string ModelName { get; init; }

    /// <summary>Gets the provider name used.</summary>
    public required string ProviderName { get; init; }

    /// <summary>Gets the route the call was made on, when the provider exposes one.</summary>
    public string? Route { get; init; }

    /// <summary>Gets the caller-supplied tag from <see cref="LlmCompletionOptions.CallerTag"/>.</summary>
    public string? CallerTag { get; init; }

    /// <summary>Gets whether this was a streaming request.</summary>
    public bool IsStreaming { get; init; }

    /// <summary>Gets whether tool calls were involved.</summary>
    public bool InvolvedToolCalls { get; init; }
}
