using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using TechieRag.Models;

namespace TechieRag.Llm;

/// <summary>
/// Reads an OpenAI chat-completions server-sent-event stream into typed events (REQ-RAG-067 / BRD-110).
/// </summary>
/// <remarks>
/// Shared by the three providers that speak the dialect: <see cref="OpenAICompatibleLlmProvider"/>,
/// <see cref="LmStudioLlmProvider"/> and <see cref="AzureAIFoundryLlmProvider"/>. The service streams a
/// tool call as fragments keyed by <c>index</c>: the first carries the id and name, later ones append to
/// the arguments string. The fragments are assembled here and each call is emitted once, whole, after
/// the text. A server that sends a call in one chunk (older LM Studio builds) assembles trivially.
/// Reasoning fragments (<c>reasoning_content</c> or <c>reasoning</c>) and a <c>&lt;think&gt;</c> block that
/// opens the answer text are yielded as thinking events, never as answer text (REQ-RAG-137 / REQ-RAG-138).
/// When the finish reason is <c>length</c>, a call whose arguments are not whole JSON is the completed
/// event's <see cref="LlmStreamEvent.IncompleteToolCall"/>, not a tool-call event (REQ-RAG-176).
/// </remarks>
internal static class OpenAIStreamReader
{
    private static readonly JsonSerializerOptions ReadOptions = new() { PropertyNameCaseInsensitive = true };

    /// <summary>Reads the stream and yields text deltas, assembled tool calls and a completed event.</summary>
    /// <param name="reader">Reader over the response body.</param>
    /// <param name="context">Provider identity, token estimation and the completion callback.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The typed events of one call.</returns>
    public static async IAsyncEnumerable<LlmStreamEvent> ReadAsync(
        StreamReader reader,
        StreamReadContext context,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var toolCalls = new SortedDictionary<int, ToolCallFragments>();
        var outputText = new StringBuilder();
        var thinkBlock = new ThinkBlockSplitter();
        var usage = (Input: 0, Output: 0, Reasoning: 0, Cached: 0);
        string? finishReason = null;

        // ReadLineAsync returning null is end of stream; EndOfStream would block synchronously (CA2024).
        while (await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            if (string.IsNullOrEmpty(line) || !line.StartsWith("data: ", StringComparison.Ordinal)) continue;

            var data = line["data: ".Length..];
            if (data == "[DONE]") break;

            var chunk = JsonSerializer.Deserialize<OpenAIStreamChunk>(data, ReadOptions);
            if (chunk?.Usage is not null)
            {
                usage = (chunk.Usage.PromptTokens, chunk.Usage.CompletionTokens, chunk.Usage.ReasoningTokens, chunk.Usage.CachedTokens);
            }

            var choice = chunk?.Choices?.FirstOrDefault();
            finishReason = choice?.FinishReason ?? finishReason;
            AppendToolCallFragments(toolCalls, choice?.Delta?.ToolCalls);

            var reasoning = choice?.Delta?.ReasoningContent ?? choice?.Delta?.Reasoning;
            if (!string.IsNullOrEmpty(reasoning))
            {
                yield return LlmStreamEvent.FromThinking(reasoning);
            }

            var delta = choice?.Delta?.Content;
            if (!string.IsNullOrEmpty(delta))
            {
                foreach (var part in thinkBlock.Push(delta))
                {
                    yield return ToEvent(part, outputText);
                }
            }
        }

        foreach (var part in thinkBlock.Flush())
        {
            yield return ToEvent(part, outputText);
        }

        // A call the output limit cut off is reported on the completed event, never run (REQ-RAG-176).
        var cutOff = OutputLimit.IsReached(finishReason);
        ToolCall? incomplete = null;
        var emitted = 0;
        foreach (var call in toolCalls.Values.Select(fragments => fragments.ToToolCall()))
        {
            if (cutOff && !OutputLimit.IsWholeJson(call.ArgumentsJson))
            {
                incomplete = call;
                continue;
            }

            emitted++;
            yield return LlmStreamEvent.FromToolCall(call);
        }

        var tokenUsage = context.BuildUsage(usage.Input, usage.Output, usage.Cached, outputText.ToString(), reasoningTokens: usage.Reasoning);
        context.OnCompleted(tokenUsage, emitted > 0);

        var reason = finishReason ?? (emitted > 0 ? "tool_calls" : "stop");
        yield return LlmStreamEvent.FromCompleted(tokenUsage, reason, context.ModelName, providerState: null, incomplete);
    }

    private static LlmStreamEvent ToEvent((bool IsThinking, string Text) part, StringBuilder outputText)
    {
        if (part.IsThinking) return LlmStreamEvent.FromThinking(part.Text);

        outputText.Append(part.Text);
        return LlmStreamEvent.FromText(part.Text);
    }

    private static void AppendToolCallFragments(SortedDictionary<int, ToolCallFragments> toolCalls, List<OpenAIToolCall>? deltas)
    {
        if (deltas is not { Count: > 0 }) return;

        for (var position = 0; position < deltas.Count; position++)
        {
            var delta = deltas[position];
            var index = delta.Index ?? position;
            if (!toolCalls.TryGetValue(index, out var fragments))
            {
                fragments = new ToolCallFragments();
                toolCalls[index] = fragments;
            }

            fragments.Append(delta);
        }
    }

    /// <summary>One tool call being assembled from its streamed fragments.</summary>
    private sealed class ToolCallFragments
    {
        private readonly StringBuilder arguments = new();
        private string? id;
        private string? name;

        public void Append(OpenAIToolCall delta)
        {
            if (!string.IsNullOrEmpty(delta.Id)) id = delta.Id;
            if (!string.IsNullOrEmpty(delta.Function?.Name)) name = delta.Function.Name;
            if (delta.Function?.Arguments is { } part) arguments.Append(part);
        }

        public ToolCall ToToolCall() => new()
        {
            Id = id ?? Guid.NewGuid().ToString(),
            Name = name ?? string.Empty,
            ArgumentsJson = arguments.Length > 0 ? arguments.ToString() : "{}"
        };
    }
}
