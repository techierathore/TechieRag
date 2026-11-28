using System.Text;
using System.Text.Json;
using TechieRag.Models;

namespace TechieRag.Llm;

/// <summary>
/// Folds Anthropic Messages API stream events into typed events (REQ-RAG-067 / BRD-110).
/// </summary>
/// <remarks>
/// A <c>tool_use</c> block arrives as <c>content_block_start</c> (id and name), zero or more
/// <c>content_block_delta</c> events of type <c>input_json_delta</c> (argument fragments), then
/// <c>content_block_stop</c>. The call is emitted at the stop, whole. Usage arrives split: input and
/// cache tokens on <c>message_start</c>, output tokens and the stop reason on <c>message_delta</c>.
/// <para>A <c>thinking</c> block streams as <c>thinking_delta</c> fragments, yielded as thinking events, then
/// a <c>signature_delta</c>; a <c>redacted_thinking</c> block arrives whole with its encrypted data. Both are
/// kept, signed, for <see cref="ProviderState"/> (REQ-RAG-139).</para>
/// <para><b>Cut off at the output limit</b> (REQ-RAG-176, Chatur TR-RAG-010): a <c>tool_use</c> block that
/// never stopped, or stopped with arguments that are not whole JSON, is held back. When the stop reason is
/// <c>max_tokens</c> it is the turn's <see cref="IncompleteToolCall"/>, never a tool-call event; for any
/// other stop reason it is emitted as before by <see cref="TakeHeldToolCall"/>.</para>
/// </remarks>
internal sealed class AnthropicStreamState
{
    private readonly StringBuilder toolArguments = new();
    private readonly StringBuilder thinkingText = new();
    private readonly StringBuilder thinkingSignature = new();
    private readonly List<object> thinkingBlocks = [];
    private string? toolId;
    private string? toolName;
    private bool inThinking;
    private ToolCall? heldToolCall;

    /// <summary>Gets the streamed assistant text so far.</summary>
    public StringBuilder OutputText { get; } = new();

    /// <summary>Gets the reported input tokens.</summary>
    public int InputTokens { get; private set; }

    /// <summary>Gets the reported output tokens.</summary>
    public int OutputTokens { get; private set; }

    /// <summary>Gets the reported cache-read tokens.</summary>
    public int CacheReadTokens { get; private set; }

    /// <summary>Gets the reported cache-write tokens.</summary>
    public int CacheWriteTokens { get; private set; }

    /// <summary>Gets the reported stop reason, or null.</summary>
    public string? StopReason { get; private set; }

    /// <summary>Gets how many tool calls were emitted.</summary>
    public int ToolCallCount { get; private set; }

    /// <summary>Gets the thinking blocks of the turn, signed, to send back on the next call; null when there were none.</summary>
    public string? ProviderState => AnthropicThinking.ToProviderState(thinkingBlocks);

    /// <summary>Applies one stream event.</summary>
    /// <param name="eventData">The parsed <c>data:</c> payload.</param>
    /// <returns>A typed event to yield, or null when the payload only updates state.</returns>
    public LlmStreamEvent? Apply(JsonElement eventData)
    {
        if (!eventData.TryGetProperty("type", out var typeElement)) return null;

        switch (typeElement.GetString())
        {
            case "message_start":
                ReadStartUsage(eventData);
                return null;
            case "content_block_start":
                StartBlock(eventData);
                return null;
            case "content_block_delta":
                return ApplyDelta(eventData);
            case "content_block_stop":
                return StopBlock();
            case "message_delta":
                ReadDelta(eventData);
                return null;
            default:
                return null;
        }
    }

    private void ReadStartUsage(JsonElement eventData)
    {
        if (!eventData.TryGetProperty("message", out var message) || !message.TryGetProperty("usage", out var usage)) return;

        InputTokens = ReadInt(usage, "input_tokens");
        CacheReadTokens = ReadInt(usage, "cache_read_input_tokens");
        CacheWriteTokens = ReadInt(usage, "cache_creation_input_tokens");
    }

    private void StartBlock(JsonElement eventData)
    {
        if (!eventData.TryGetProperty("content_block", out var block)) return;
        if (!block.TryGetProperty("type", out var blockType)) return;

        switch (blockType.GetString())
        {
            case "thinking":
                inThinking = true;
                thinkingText.Clear();
                thinkingSignature.Clear();
                return;
            case "redacted_thinking":
                thinkingBlocks.Add(block.Clone());
                return;
            case "tool_use":
                break;
            default:
                return;
        }

        toolId = block.TryGetProperty("id", out var id) ? id.GetString() : null;
        toolName = block.TryGetProperty("name", out var name) ? name.GetString() : null;
        toolArguments.Clear();
    }

    private LlmStreamEvent? ApplyDelta(JsonElement eventData)
    {
        if (!eventData.TryGetProperty("delta", out var delta)) return null;

        if (delta.TryGetProperty("partial_json", out var partial))
        {
            toolArguments.Append(partial.GetString());
            return null;
        }

        if (delta.TryGetProperty("signature", out var signature))
        {
            thinkingSignature.Append(signature.GetString());
            return null;
        }

        if (delta.TryGetProperty("thinking", out var thinking))
        {
            var fragment = thinking.GetString();
            if (string.IsNullOrEmpty(fragment)) return null;

            thinkingText.Append(fragment);
            return LlmStreamEvent.FromThinking(fragment);
        }

        if (!delta.TryGetProperty("text", out var text)) return null;

        var value = text.GetString();
        if (string.IsNullOrEmpty(value)) return null;

        OutputText.Append(value);
        return LlmStreamEvent.FromText(value);
    }

    private LlmStreamEvent? StopBlock()
    {
        if (inThinking)
        {
            inThinking = false;
            thinkingBlocks.Add(AnthropicThinking.Block(thinkingText.ToString(), thinkingSignature.ToString()));
            return null;
        }

        if (toolName is null) return null;

        var toolCall = PendingToolCall();
        toolId = null;
        toolName = null;
        toolArguments.Clear();
        if (!OutputLimit.IsWholeJson(toolCall.ArgumentsJson))
        {
            heldToolCall = toolCall;
            return null;
        }

        ToolCallCount++;
        return LlmStreamEvent.FromToolCall(toolCall);
    }

    /// <summary>Gets the tool call the output limit cut off, once the stream has ended: a call still open,
    /// or a held one, when the stop reason is <c>max_tokens</c>; otherwise null.</summary>
    public ToolCall? IncompleteToolCall => OutputLimit.IsReached(StopReason) ? heldToolCall ?? OpenToolCall() : null;

    /// <summary>Once the stream has ended with a stop reason other than the output limit, returns the
    /// held call as a tool-call event, as it always was emitted; otherwise null.</summary>
    /// <returns>The event, or null.</returns>
    public LlmStreamEvent? TakeHeldToolCall()
    {
        if (heldToolCall is null || OutputLimit.IsReached(StopReason)) return null;

        var toolCall = heldToolCall;
        heldToolCall = null;
        ToolCallCount++;
        return LlmStreamEvent.FromToolCall(toolCall);
    }

    private ToolCall? OpenToolCall() => toolName is null ? null : PendingToolCall();

    private ToolCall PendingToolCall() => new()
    {
        Id = toolId ?? Guid.NewGuid().ToString(),
        Name = toolName ?? string.Empty,
        ArgumentsJson = toolArguments.Length > 0 ? toolArguments.ToString() : "{}"
    };

    private void ReadDelta(JsonElement eventData)
    {
        if (eventData.TryGetProperty("delta", out var delta)
            && delta.TryGetProperty("stop_reason", out var stopReason)
            && stopReason.ValueKind == JsonValueKind.String)
        {
            StopReason = stopReason.GetString();
        }

        if (eventData.TryGetProperty("usage", out var usage))
        {
            OutputTokens = ReadInt(usage, "output_tokens");
        }
    }

    private static int ReadInt(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number ? value.GetInt32() : 0;
}
