using System.Net;
using TechieRag.Llm;
using TechieRag.Models;
using Xunit;

namespace TechieRag.Tests.Unit;

/// <summary>Structured output on an OpenAI-compatible service (REQ-RAG-008, AstroLyfe TR-RAG-002).</summary>
public class StructuredOutputTests
{
    private const string PersonJson = """{"Name":"Asha","Age":41,"Tags":["a"]}""";

    private const string Schema = """{"type":"object","properties":{"Name":{"type":"string"}},"required":["Name"]}""";

    private sealed class Person
    {
        public string Name { get; set; } = string.Empty;

        public int Age { get; set; }

        public List<string> Tags { get; set; } = [];
    }

    /// <summary>A server that refuses json_object still gets T back, through a json_schema built from T.</summary>
    [Fact(DisplayName = "REQ-RAG-008 TypedAnswerWhereJsonObjectIsRefused")]
    public async Task TypedAnswerWhereJsonObjectIsRefused()
    {
        var server = new StandInChatServer(PersonJson, refusesJsonObject: true);
        var provider = new OpenAICompatibleLlmProvider(server.CreateClient(), "local-model");

        var person = await provider.CompleteAsync<Person>("Who?");

        Assert.Equal(("Asha", 41), (person.Name, person.Age));
        var format = server.Bodies[^1].GetProperty("response_format");
        Assert.Equal("json_schema", format.GetProperty("type").GetString());
        var properties = format.GetProperty("json_schema").GetProperty("schema").GetProperty("properties");
        Assert.Equal("integer", properties.GetProperty("Age").GetProperty("type").GetString());
        Assert.Equal("array", properties.GetProperty("Tags").GetProperty("type").GetString());
    }

    /// <summary>After one refusal the provider sends the schema at once; the refused request is not repeated.</summary>
    [Fact(DisplayName = "REQ-RAG-008 RefusalIsRemembered")]
    public async Task RefusalIsRemembered()
    {
        var server = new StandInChatServer(PersonJson, refusesJsonObject: true);
        var provider = new OpenAICompatibleLlmProvider(server.CreateClient(), "local-model");

        await provider.CompleteAsync<Person>("Who?");
        await provider.CompleteAsync<Person>("Who?");

        Assert.Equal(3, server.Bodies.Count);
    }

    /// <summary>A service that accepts json_object is asked exactly as before.</summary>
    [Fact(DisplayName = "REQ-RAG-008 JsonObjectStaysWhereAccepted")]
    public async Task JsonObjectStaysWhereAccepted()
    {
        var server = new StandInChatServer(PersonJson);
        var provider = new OpenAICompatibleLlmProvider(server.CreateClient(), "gpt-4o");

        await provider.CompleteAsync<Person>("Who?");

        Assert.Equal("json_object", Assert.Single(server.Bodies).GetProperty("response_format").GetProperty("type").GetString());
    }

    /// <summary>A schema the caller gives is sent as json_schema, by chat and by CompleteAsync&lt;T&gt;.</summary>
    [Fact(DisplayName = "REQ-RAG-008 CallerSchemaIsSent")]
    public async Task CallerSchemaIsSent()
    {
        var server = new StandInChatServer(PersonJson, refusesJsonObject: true);
        var provider = new OpenAICompatibleLlmProvider(server.CreateClient(), "local-model");
        var options = new LlmCompletionOptions { JsonSchema = Schema, JsonMode = true };

        await provider.ChatAsync([ChatMessage.User("Who?")], options);
        await provider.CompleteAsync<Person>("Who?", new LlmCompletionOptions { JsonSchema = Schema });

        Assert.Equal(2, server.Bodies.Count);
        Assert.All(server.Bodies, body =>
        {
            var format = body.GetProperty("response_format");
            Assert.Equal("json_schema", format.GetProperty("type").GetString());
            var sent = format.GetProperty("json_schema").GetProperty("schema");
            Assert.False(sent.GetProperty("properties").TryGetProperty("Age", out _));
        });
    }

    /// <summary>A response_format the connector's body fields carry is never overwritten.</summary>
    [Fact(DisplayName = "REQ-RAG-008 CallerResponseFormatStands")]
    public async Task CallerResponseFormatStands()
    {
        var server = new StandInChatServer(PersonJson);
        var provider = new OpenAICompatibleLlmProvider(server.CreateClient(), "local-model")
        {
            BodyFields = new Dictionary<string, object> { ["response_format"] = new { type = "text" } }
        };

        await provider.CompleteAsync<Person>("Who?");
        await provider.ChatAsync([ChatMessage.User("Who?")], new LlmCompletionOptions { JsonSchema = Schema });

        Assert.All(server.Bodies, body => Assert.Equal("text", body.GetProperty("response_format").GetProperty("type").GetString()));
    }

    /// <summary>A 422 for another field that echoes the request body is not a refusal of json_object.</summary>
    [Fact(DisplayName = "REQ-RAG-008 EchoedBodyForAnotherFieldIsNotARefusal")]
    public async Task EchoedBodyForAnotherFieldIsNotARefusal()
    {
        var server = new StandInChatServer(PersonJson)
        {
            Answer = body => (HttpStatusCode.UnprocessableEntity,
                $$"""{"detail":[{"type":"less_than_equal","loc":["body","max_tokens"],"msg":"Input should be less than or equal to 4096","input":99999}],"body":{{body.GetRawText()}} }""")
        };
        var provider = new OpenAICompatibleLlmProvider(server.CreateClient(), "local-model");

        await Assert.ThrowsAsync<LlmHttpException>(() => provider.CompleteAsync<Person>("Who?"));
        await Assert.ThrowsAsync<LlmHttpException>(() => provider.CompleteAsync<Person>("Who?"));

        Assert.Equal(2, server.Bodies.Count);
        Assert.All(server.Bodies, body => Assert.Equal("json_object", body.GetProperty("response_format").GetProperty("type").GetString()));
    }

    /// <summary>A validation error located on response_format.type is a refusal, and the schema is sent.</summary>
    [Fact(DisplayName = "REQ-RAG-008 ValidationErrorOnResponseFormatTypeIsARefusal")]
    public async Task ValidationErrorOnResponseFormatTypeIsARefusal()
    {
        var server = new StandInChatServer(PersonJson)
        {
            Answer = body => body.GetProperty("response_format").GetProperty("type").GetString() == "json_object"
                ? (HttpStatusCode.UnprocessableEntity,
                    """{"detail":[{"loc":["body","response_format","type"],"msg":"Input should be 'text' or 'json_schema'"}]}""")
                : null
        };
        var provider = new OpenAICompatibleLlmProvider(server.CreateClient(), "local-model");

        var person = await provider.CompleteAsync<Person>("Who?");

        Assert.Equal("Asha", person.Name);
    }

    /// <summary>One model's refusal of json_object does not change what another model is sent.</summary>
    [Fact(DisplayName = "REQ-RAG-008 RefusalIsRememberedPerModel")]
    public async Task RefusalIsRememberedPerModel()
    {
        var server = new StandInChatServer(PersonJson)
        {
            Answer = body =>
            {
                var model = body.GetProperty("model").GetString();
                var format = body.GetProperty("response_format").GetProperty("type").GetString();
                var refused = model == "schema-only" ? "json_object" : "json_schema";
                return format == refused
                    ? (HttpStatusCode.BadRequest, $$"""{"error":"'response_format.type' {{format}} is not supported"}""")
                    : null;
            }
        };
        var provider = new OpenAICompatibleLlmProvider(server.CreateClient(), "schema-only");

        await provider.CompleteAsync<Person>("Who?");
        var person = await provider.CompleteAsync<Person>("Who?", new LlmCompletionOptions { Model = "object-only" });

        Assert.Equal("Asha", person.Name);
        Assert.Equal("json_object", server.Bodies[^1].GetProperty("response_format").GetProperty("type").GetString());
    }

    /// <summary>A JsonSchema that is not JSON is refused before sending, by a message that names it.</summary>
    [Fact(DisplayName = "REQ-RAG-008 MalformedSchemaIsNamed")]
    public async Task MalformedSchemaIsNamed()
    {
        var server = new StandInChatServer(PersonJson);
        var provider = new OpenAICompatibleLlmProvider(server.CreateClient(), "local-model");
        var options = new LlmCompletionOptions { JsonSchema = "{not json" };

        var chat = await Assert.ThrowsAsync<ArgumentException>(() => provider.ChatAsync([ChatMessage.User("Who?")], options));
        var stream = await Assert.ThrowsAsync<ArgumentException>(async () =>
        {
            await foreach (var _ in provider.ChatStreamEventsAsync([ChatMessage.User("Who?")], options))
            {
            }
        });

        Assert.All([chat, stream], ex => Assert.Contains("JsonSchema", ex.Message));
        Assert.Empty(server.Bodies);
    }
}
