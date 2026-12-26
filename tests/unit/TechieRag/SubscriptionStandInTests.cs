using TechieRag.Llm;
using TechieRag.Models;
using TechieRag.Web;
using Xunit;

namespace TechieRag.Tests.Unit;

/// <summary>
/// A host's own test of the ChatGPT sign-in against a stand-in on this machine, through public members
/// only (REQ-RAG-069 / BRD-112, Chatur TR-RAG-012).
/// </summary>
public sealed class SubscriptionStandInTests
{
    /// <summary>
    /// With <c>UseLoopbackStandIn</c> the callback receives the stand-in's URL and code and the builder's
    /// provider answers after authorisation.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-069 HostTestSignsInAgainstLoopbackStandIn")]
    public async Task HostTestSignsInAgainstLoopbackStandIn()
    {
        using var server = new LoopbackStandInServer();
        SubscriptionSignInPrompt? prompt = null;
        var database = Path.Combine(AppContext.BaseDirectory, $"standin-{Guid.NewGuid():N}.db");
        var rag = new TechieRagBuilder()
            .UseSqliteVec(database)
            .UseOllama("http://127.0.0.1:1", "unused-embedding")
            .UseChatGptSubscriptionLlm((shown, _) => { prompt = shown; return Task.CompletedTask; }, Options(server.Address, true))
            .Build();
        var provider = rag.GetLlmProvider()!;

        var response = await provider.ChatAsync([ChatMessage.User("Say hello.")]);

        Assert.Equal(new Uri(server.Address, "codex/device"), prompt!.VerificationUri);
        Assert.Equal("HOST-1234", prompt.UserCode);
        Assert.Equal("Hello from the stand-in.", response.Content);
    }

    /// <summary>Without the option the guarded handler still refuses a loopback issuer.</summary>
    [Fact(DisplayName = "REQ-RAG-069 LoopbackIsRefusedByDefault")]
    public async Task LoopbackIsRefusedByDefault()
    {
        using var server = new LoopbackStandInServer();
        using var provider = new ChatGptSubscriptionLlmProvider((_, _) => Task.CompletedTask, Options(server.Address, false));

        var failure = await Record.ExceptionAsync(() => provider.SignInAsync());

        Assert.True(failure is WebFetchException || failure?.InnerException is WebFetchException, failure?.ToString());
    }

    /// <summary>The option never opens a way off this machine: either endpoint elsewhere is refused.</summary>
    [Theory(DisplayName = "REQ-RAG-069 StandInNeedsBothEndpointsLoopback")]
    [InlineData("https://auth.openai.com", "http://127.0.0.1:1")]
    [InlineData("http://127.0.0.1:1", "https://chatgpt.com/backend-api/codex")]
    [InlineData("http://192.168.1.10:8080", "http://192.168.1.10:8080")]
    public void StandInNeedsBothEndpointsLoopback(string issuer, string backend)
    {
        var options = new ChatGptSubscriptionOptions { UseLoopbackStandIn = true, Issuer = new Uri(issuer), BackendEndpoint = new Uri(backend) };

        Assert.Throws<ArgumentException>(() => new ChatGptSubscriptionLlmProvider((_, _) => Task.CompletedTask, options));
    }

    /// <summary>
    /// Only this machine by address or by the name localhost: <c>loopback</c> and every other name is
    /// refused, because a name is resolved by DNS and can lead elsewhere.
    /// </summary>
    [Theory(DisplayName = "REQ-RAG-069 StandInRefusesEveryOtherName")]
    [InlineData("http://loopback:1")]
    [InlineData("http://LOOPBACK:1")]
    [InlineData("http://localhost.:1")]
    [InlineData("http://localhost.example.com:1")]
    [InlineData("http://standin:1")]
    [InlineData("http://0.0.0.0:1")]
    [InlineData("http://[::ffff:192.168.1.10]:1")]
    public void StandInRefusesEveryOtherName(string address)
    {
        var options = Options(new Uri(address), true);

        Assert.Throws<ArgumentException>(() => new ChatGptSubscriptionLlmProvider((_, _) => Task.CompletedTask, options));
    }

    /// <summary>Every spelling of this machine's own address, and localhost, is accepted.</summary>
    [Theory(DisplayName = "REQ-RAG-069 StandInAcceptsLoopbackAddresses")]
    [InlineData("http://127.0.0.1:1")]
    [InlineData("http://127.5.6.7:1")]
    [InlineData("http://[::1]:1")]
    [InlineData("http://[::ffff:127.0.0.2]:1")]
    [InlineData("http://localhost:1")]
    public void StandInAcceptsLoopbackAddresses(string address)
    {
        using var provider = new ChatGptSubscriptionLlmProvider((_, _) => Task.CompletedTask, Options(new Uri(address), true));

        Assert.Equal("gpt-6-luna", provider.ModelName);
    }

    /// <summary>A stand-in named localhost is reached.</summary>
    [Fact(DisplayName = "REQ-RAG-069 StandInByLocalhostAnswers")]
    public async Task StandInByLocalhostAnswers()
    {
        using var server = new LoopbackStandInServer("localhost");
        using var provider = new ChatGptSubscriptionLlmProvider((_, _) => Task.CompletedTask, Options(server.Address, true));

        var response = await provider.ChatAsync([ChatMessage.User("hi")]);

        Assert.Equal("Hello from the stand-in.", response.Content);
    }

    /// <summary>
    /// A host that turns the option on but keeps its real session store never sends the real access or
    /// refresh token to the stand-in, and the real session stays in the store.
    /// </summary>
    [Theory(DisplayName = "REQ-RAG-069 RealSessionIsNeverSentToStandIn")]
    [InlineData(1)]
    [InlineData(-1)]
    public async Task RealSessionIsNeverSentToStandIn(int hoursToExpiry)
    {
        using var server = new LoopbackStandInServer();
        var store = new InMemorySubscriptionSessionStore();
        await store.SaveAsync(RealSession(hoursToExpiry));
        var options = Options(server.Address, true);
        options.SessionStore = store;
        using var provider = new ChatGptSubscriptionLlmProvider((_, _) => Task.CompletedTask, options);

        await provider.ChatAsync([ChatMessage.User("hi")]);
        await provider.SignOutAsync();

        Assert.DoesNotContain(server.Received, request => request.Contains("real-", StringComparison.Ordinal));
        Assert.Equal("real-access", (await store.LoadAsync(LlmConnectorCatalog.ChatGptSubscriptionName))?.AccessToken);
    }

    /// <summary>A store that ignores the connector name still cannot hand the real session to the stand-in.</summary>
    [Theory(DisplayName = "REQ-RAG-069 SingleSlotStoreSessionIsNeverSentToStandIn")]
    [InlineData(1)]
    [InlineData(-1)]
    public async Task SingleSlotStoreSessionIsNeverSentToStandIn(int hoursToExpiry)
    {
        using var server = new LoopbackStandInServer();
        var options = Options(server.Address, true);
        options.SessionStore = new SingleSlotSessionStore { Session = RealSession(hoursToExpiry) };
        using var provider = new ChatGptSubscriptionLlmProvider((_, _) => Task.CompletedTask, options);

        await provider.ChatAsync([ChatMessage.User("hi")]);

        Assert.DoesNotContain(server.Received, request => request.Contains("real-", StringComparison.Ordinal));
    }

    /// <summary>Changing the addresses after the provider is built does not move its requests.</summary>
    [Fact(DisplayName = "REQ-RAG-069 AddressesAreFixedAtConstruction")]
    public async Task AddressesAreFixedAtConstruction()
    {
        using var server = new LoopbackStandInServer();
        using var other = new LoopbackStandInServer();
        var options = Options(server.Address, true);
        using var provider = new ChatGptSubscriptionLlmProvider((_, _) => Task.CompletedTask, options);

        options.Issuer = other.Address;
        options.BackendEndpoint = new Uri(other.Address, "backend-api/codex");
        await provider.ChatAsync([ChatMessage.User("hi")]);

        Assert.Empty(other.Received);
        Assert.NotEmpty(server.Received);
    }

    private static SubscriptionSession RealSession(int hoursToExpiry) => new()
    {
        ConnectorName = LlmConnectorCatalog.ChatGptSubscriptionName,
        AccessToken = "real-access",
        RefreshToken = "real-refresh",
        ExpiresAt = DateTimeOffset.UtcNow.AddHours(hoursToExpiry)
    };

    private static ChatGptSubscriptionOptions Options(Uri address, bool isStandIn) => new()
    {
        Issuer = address,
        BackendEndpoint = new Uri(address, "backend-api/codex"),
        UseLoopbackStandIn = isStandIn
    };
}
