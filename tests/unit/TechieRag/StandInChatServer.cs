using System.Net;
using System.Text;
using System.Text.Json;

namespace TechieRag.Tests.Unit;

/// <summary>
/// A stand-in OpenAI-compatible chat server: it keeps every request body, answers with a fixed reply and
/// token usage, and can refuse <c>response_format: json_object</c> the way LM Studio does.
/// </summary>
internal sealed class StandInChatServer(string content = "OK", bool refusesJsonObject = false) : HttpMessageHandler
{
    /// <summary>When set, answers a request instead of the usual reply; null falls through.</summary>
    public Func<JsonElement, (HttpStatusCode Status, string Body)?>? Answer { get; init; }

    /// <summary>The request bodies received, in order.</summary>
    public List<JsonElement> Bodies { get; } = [];

    /// <summary>A client whose requests this server answers.</summary>
    /// <returns>The client.</returns>
    public HttpClient CreateClient() => new(this) { BaseAddress = new Uri("https://stand-in.test") };

    /// <inheritdoc/>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken)).RootElement;
        Bodies.Add(body);

        if (Answer?.Invoke(body) is { } answer)
        {
            return Reply(answer.Status, answer.Body);
        }

        if (refusesJsonObject
            && body.TryGetProperty("response_format", out var format)
            && format.GetProperty("type").GetString() == "json_object")
        {
            return Reply(HttpStatusCode.BadRequest, """{"error":"'response_format.type' must be 'json_schema' or 'text'"}""");
        }

        var usage = """{"prompt_tokens":1000000,"completion_tokens":100000}""";
        if (body.GetProperty("stream").GetBoolean())
        {
            var chunk = $$"""{"choices":[{"index":0,"delta":{"content":{{JsonSerializer.Serialize(content)}}},"finish_reason":"stop"}],"usage":{{usage}} }""";
            return Reply(HttpStatusCode.OK, $"data: {chunk}\n\ndata: [DONE]\n\n");
        }

        var message = JsonSerializer.Serialize(new { role = "assistant", content });
        return Reply(HttpStatusCode.OK,
            $$"""{"choices":[{"index":0,"finish_reason":"stop","message":{{message}} }],"usage":{{usage}} }""");
    }

    private static HttpResponseMessage Reply(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}
