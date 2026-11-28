using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using TechieRag.Models;

namespace TechieRag.Llm;

/// <summary>
/// Reads an OpenAI Responses-API server-sent-event stream into typed events (REQ-RAG-069, contract of
/// REQ-RAG-067 / BRD-110).
/// </summary>
/// <remarks>
/// <para><b>Not <see cref="OpenAIStreamReader"/>:</b> that reader parses chat-completions chunks
/// (<c>choices[].delta</c>, tool calls in <c>index</c>-keyed fragments). The Responses API streams named
/// events instead — <c>response.output_text.delta</c> for text, <c>response.output_item.done</c> carrying a
/// whole <c>function_call</c>, and <c>response.completed</c> with usage — so the wire format does not match
/// and the shared piece is <see cref="StreamReadContext"/>, which both use for usage and telemetry.</para>
/// <para><b>Order kept:</b> text deltas as they arrive, then each tool call, then exactly one completed event.</para>
/// <para><b>Thinking:</b> the service never sends its raw reasoning in readable form; when the request asks
/// for a summary, <c>response.reasoning_summary_text.delta</c> fragments stream as thinking events, with a
/// blank line between summary parts (REQ-RAG-143).</para>
/// <para><b>Cut off:</b> a function call opened (<c>response.output_item.added</c>) but not done when the
/// response ends <c>response.incomplete</c> is the completed event's
/// <see cref="LlmStreamEvent.IncompleteToolCall"/> (REQ-RAG-176).</para>
/// </remarks>
internal static class OpenAIResponsesStreamReader
{
    /// <summary>Reads the stream and yields text deltas, tool calls and a completed event.</summary>
    /// <param name="reader">Reader over the response body.</param>
    /// <param name="context">Provider identity, token estimation and the completion callback.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The typed events of one call.</returns>
    /// <exception cref="InvalidOperationException">The service reported the response failed.</exception>
    public static async IAsyncEnumerable<LlmStreamEvent> ReadAsync(
        StreamReader reader,
        StreamReadContext context,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var state = new ResponseState();

        while (!state.Finished && await reader.ReadLineAsync(cancellationToken).ConfigureAwait(false) is { } line)
        {
            if (!line.StartsWith("data:", StringComparison.Ordinal)) continue;

            var data = line["data:".Length..].Trim();
            if (data.Length == 0 || data == "[DONE]") continue;

            var (delta, isThinking) = state.Apply(data);
            if (string.IsNullOrEmpty(delta)) continue;

            yield return isThinking ? LlmStreamEvent.FromThinking(delta) : LlmStreamEvent.FromText(delta);
        }

        foreach (var call in state.ToolCalls)
        {
            yield return LlmStreamEvent.FromToolCall(call);
        }

        var usage = context.BuildUsage(state.InputTokens, state.OutputTokens, state.CachedTokens, state.OutputText.ToString(), reasoningTokens: state.ReasoningTokens);
        context.OnCompleted(usage, state.ToolCalls.Count > 0);
        yield return LlmStreamEvent.FromCompleted(usage, state.FinishReason, context.ModelName, providerState: null, state.IncompleteToolCall);
    }

    /// <summary>What has been read of one response so far.</summary>
    private sealed class ResponseState
    {
        public List<ToolCall> ToolCalls { get; } = [];
        public StringBuilder OutputText { get; } = new();
        public int InputTokens { get; private set; }
        public int OutputTokens { get; private set; }
        public int CachedTokens { get; private set; }
        public int ReasoningTokens { get; private set; }
        public bool Finished { get; private set; }
        public bool Incomplete { get; private set; }

        private (string Id, string Name, StringBuilder Arguments)? openCall;

        public string FinishReason => ToolCalls.Count > 0 ? "tool_calls" : Incomplete ? "length" : "stop";

        /// <summary>Gets the function call still being written when the response ended incomplete
        /// (REQ-RAG-176, Chatur TR-RAG-010); null otherwise.</summary>
        public ToolCall? IncompleteToolCall => Incomplete && openCall is { } call
            ? new ToolCall { Id = call.Id, Name = call.Name, ArgumentsJson = call.Arguments.Length > 0 ? call.Arguments.ToString() : "{}" }
            : null;

        /// <summary>Applies one event and returns its text delta, if it has one, and whether it is thinking.</summary>
        public (string? Delta, bool IsThinking) Apply(string data)
        {
            using var document = JsonDocument.Parse(data);
            var root = document.RootElement;
            var type = root.TryGetProperty("type", out var typeValue) ? typeValue.GetString() : null;

            switch (type)
            {
                case "response.output_text.delta":
                    var delta = root.TryGetProperty("delta", out var text) ? text.GetString() : null;
                    OutputText.Append(delta);
                    return (delta, false);
                case "response.reasoning_summary_text.delta":
                    return (ReadString(root, "delta"), true);
                case "response.reasoning_summary_part.added":
                    return (root.TryGetProperty("summary_index", out var index) && index.TryGetInt32(out var number) && number > 0 ? "\n\n" : null, true);
                case "response.output_item.added":
                    OpenToolCall(root);
                    return (null, false);
                case "response.function_call_arguments.delta":
                    openCall?.Arguments.Append(ReadString(root, "delta"));
                    return (null, false);
                case "response.output_item.done":
                    AddToolCall(root);
                    return (null, false);
                case "response.completed":
                case "response.incomplete":
                    Incomplete = type == "response.incomplete";
                    ReadUsage(root);
                    Finished = true;
                    return (null, false);
                case "response.failed":
                case "error":
                    throw new InvalidOperationException($"The subscription model call failed: {ReadError(root)}.");
                default:
                    return (null, false);
            }
        }

        private void OpenToolCall(JsonElement root)
        {
            if (!root.TryGetProperty("item", out var item) || ReadString(item, "type") != "function_call") return;

            openCall = (ReadString(item, "call_id") ?? ReadString(item, "id") ?? Guid.NewGuid().ToString(), ReadString(item, "name") ?? string.Empty, new StringBuilder());
        }

        private void AddToolCall(JsonElement root)
        {
            if (!root.TryGetProperty("item", out var item) || ReadString(item, "type") != "function_call") return;

            openCall = null;

            ToolCalls.Add(new ToolCall
            {
                Id = ReadString(item, "call_id") ?? ReadString(item, "id") ?? Guid.NewGuid().ToString(),
                Name = ReadString(item, "name") ?? string.Empty,
                ArgumentsJson = ReadString(item, "arguments") is { Length: > 0 } arguments ? arguments : "{}"
            });
        }

        private void ReadUsage(JsonElement root)
        {
            if (!root.TryGetProperty("response", out var response) || !response.TryGetProperty("usage", out var usage)) return;
            if (usage.ValueKind != JsonValueKind.Object) return;

            InputTokens = ReadInt(usage, "input_tokens");
            OutputTokens = ReadInt(usage, "output_tokens");
            if (usage.TryGetProperty("input_tokens_details", out var details) && details.ValueKind == JsonValueKind.Object)
            {
                CachedTokens = ReadInt(details, "cached_tokens");
            }

            if (usage.TryGetProperty("output_tokens_details", out var outputDetails) && outputDetails.ValueKind == JsonValueKind.Object)
            {
                ReasoningTokens = ReadInt(outputDetails, "reasoning_tokens");
            }
        }

        private static string ReadError(JsonElement root)
        {
            var error = root.TryGetProperty("response", out var response) && response.TryGetProperty("error", out var nested)
                ? nested
                : root.TryGetProperty("error", out var direct) ? direct : root;

            return ReadString(error, "code") ?? ReadString(error, "message") ?? "unknown error";
        }

        private static string? ReadString(JsonElement element, string name) =>
            element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;

        private static int ReadInt(JsonElement element, string name) =>
            element.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) ? number : 0;
    }
}
