using TechieRag.Models;
using Xunit;

namespace TechieRag.Tests.Llm;

/// <summary>
/// A tool call the output limit cuts off is reported, never dropped without a word and never run with half
/// its arguments (REQ-RAG-176 / Chatur TR-RAG-010).
/// </summary>
/// <remarks>
/// Each stream is the vendor's own shape for a turn stopped at <c>max_tokens</c> or <c>length</c> part-way
/// through a <c>write_file</c> call's arguments, fed through a stub handler.
/// </remarks>
public class CutOffToolCallTests
{
    private static readonly IReadOnlyList<ChatMessage> Conversation = [ChatMessage.User("Write the guide.")];

    private static readonly LlmCompletionOptions ToolOptions = new()
    {
        Tools =
        [
            new ToolDefinition
            {
                Name = "write_file",
                Description = "Writes a file.",
                ParametersSchema = """{"type":"object","properties":{"path":{"type":"string"},"text":{"type":"string"}}}"""
            }
        ]
    };

    /// <summary>
    /// Anthropic closes the tool_use block and then reports <c>max_tokens</c>: no tool-call event, and the
    /// completed event says the output limit was hit and carries the cut-off call with what was written.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-176 AnthropicCutOffCallIsReported")]
    public async Task AnthropicCutOffCallIsReported()
    {
        var events = await CollectAsync("Anthropic", AnthropicStream(closeBlock: true));

        AssertReported(events, "toolu_9");
    }

    /// <summary>The same when the stream ends without closing the tool_use block.</summary>
    [Fact(DisplayName = "REQ-RAG-176 AnthropicOpenCallIsReported")]
    public async Task AnthropicOpenCallIsReported()
    {
        var events = await CollectAsync("Anthropic", AnthropicStream(closeBlock: false));

        AssertReported(events, "toolu_9");
    }

    /// <summary>
    /// An OpenAI-style service (OpenAI, LM Studio, Azure AI Foundry share the reader) stops with
    /// <c>length</c> part-way through the arguments: reported the same way.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-176 OpenAICutOffCallIsReported")]
    public async Task OpenAICutOffCallIsReported()
    {
        var events = await CollectAsync("OpenAICompatible", OpenAIStream);

        AssertReported(events, "call_9");
    }

    /// <summary>A whole call ended normally carries no incomplete call and does not report the limit.</summary>
    [Fact(DisplayName = "REQ-RAG-176 WholeCallIsNotReportedCutOff")]
    public async Task WholeCallIsNotReportedCutOff()
    {
        var events = await CollectAsync("Anthropic", TypedStreamingTests.StreamFor("Anthropic"));

        var completed = events[^1];
        Assert.False(completed.OutputLimitReached);
        Assert.Null(completed.IncompleteToolCall);
        Assert.Single(events, e => e.Kind == LlmStreamEventKind.ToolCall);
    }

    /// <summary>A plain response's finish reason tells the caller the limit was hit, for both spellings.</summary>
    [Fact(DisplayName = "REQ-RAG-176 ResponseSaysOutputLimitReached")]
    public void ResponseSaysOutputLimitReached()
    {
        Assert.True(new LlmResponse { Usage = new TokenUsage(), FinishReason = "max_tokens" }.OutputLimitReached);
        Assert.True(new LlmResponse { Usage = new TokenUsage(), FinishReason = "length" }.OutputLimitReached);
        Assert.False(new LlmResponse { Usage = new TokenUsage(), FinishReason = "tool_calls" }.OutputLimitReached);
    }

    private static void AssertReported(List<LlmStreamEvent> events, string id)
    {
        Assert.DoesNotContain(events, e => e.Kind == LlmStreamEventKind.ToolCall);
        var completed = events[^1];
        Assert.Equal(LlmStreamEventKind.Completed, completed.Kind);
        Assert.True(completed.OutputLimitReached);
        Assert.NotNull(completed.IncompleteToolCall);
        Assert.Equal("write_file", completed.IncompleteToolCall!.Name);
        Assert.Equal(id, completed.IncompleteToolCall.Id);
        Assert.StartsWith("{\"path\":\"docs/guide.md\",\"text\":\"# Guide", completed.IncompleteToolCall.ArgumentsJson);
    }

    private static async Task<List<LlmStreamEvent>> CollectAsync(string provider, string stream)
    {
        var llm = TypedStreamingTests.Create(provider, new CapturingHandler(stream));
        var events = new List<LlmStreamEvent>();
        await foreach (var streamEvent in llm.ChatStreamEventsAsync(Conversation, ToolOptions)) events.Add(streamEvent);
        return events;
    }

    private static string AnthropicStream(bool closeBlock) => """
        event: message_start
        data: {"type":"message_start","message":{"id":"msg_9","model":"claude-sonnet-5-5","usage":{"input_tokens":40,"output_tokens":1}}}

        event: content_block_start
        data: {"type":"content_block_start","index":0,"content_block":{"type":"tool_use","id":"toolu_9","name":"write_file","input":{}}}

        event: content_block_delta
        data: {"type":"content_block_delta","index":0,"delta":{"type":"input_json_delta","partial_json":"{\"path\":\"docs/guide.md\","}}

        event: content_block_delta
        data: {"type":"content_block_delta","index":0,"delta":{"type":"input_json_delta","partial_json":"\"text\":\"# Guide\\n\\nThe first scr"}}

        STOP_BLOCK
        event: message_delta
        data: {"type":"message_delta","delta":{"stop_reason":"max_tokens"},"usage":{"output_tokens":8192}}

        event: message_stop
        data: {"type":"message_stop"}

        """.Replace("STOP_BLOCK", closeBlock ? "event: content_block_stop\ndata: {\"type\":\"content_block_stop\",\"index\":0}\n" : string.Empty, StringComparison.Ordinal);

    private const string OpenAIStream = """
        data: {"choices":[{"delta":{"role":"assistant","tool_calls":[{"index":0,"id":"call_9","type":"function","function":{"name":"write_file","arguments":""}}]}}]}

        data: {"choices":[{"delta":{"tool_calls":[{"index":0,"function":{"arguments":"{\"path\":\"docs/guide.md\","}}]}}]}

        data: {"choices":[{"delta":{"tool_calls":[{"index":0,"function":{"arguments":"\"text\":\"# Guide\\n\\nThe first scr"}}]}}]}

        data: {"choices":[{"delta":{},"finish_reason":"length"}]}

        data: {"choices":[],"usage":{"prompt_tokens":40,"completion_tokens":4096,"total_tokens":4136}}

        data: [DONE]

        """;
}
