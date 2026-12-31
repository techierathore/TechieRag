using TechieRag.Llm;
using TechieRag.Models;
using TechieRag.Services;
using Xunit;

namespace TechieRag.Tests.Unit;

/// <summary>A call's own usage carries its price, or says it is not known (REQ-RAG-164, TrStudio TR-RAG-007).</summary>
public class CallUsagePriceTests
{
    private const string Unpriced = "some-unpriced-model";

    private static OpenAICompatibleLlmProvider Provider(string model) =>
        new(new StandInChatServer().CreateClient(), model);

    /// <summary>ChatAsync and CompleteAsync on a model with no price read "price not known", not $0.</summary>
    [Fact(DisplayName = "REQ-RAG-164 CallOnUnpricedModelSaysPriceNotKnown")]
    public async Task CallOnUnpricedModelSaysPriceNotKnown()
    {
        var provider = Provider(Unpriced);

        var chat = await provider.ChatAsync([ChatMessage.User("Hi")]);
        var completion = await provider.CompleteAsync("Hi");

        Assert.False(chat.Usage.IsPriceKnown);
        Assert.False(completion.Usage.IsPriceKnown);
    }

    /// <summary>The stream's completed usage says the same.</summary>
    [Fact(DisplayName = "REQ-RAG-164 StreamedUsageOnUnpricedModelSaysPriceNotKnown")]
    public async Task StreamedUsageOnUnpricedModelSaysPriceNotKnown()
    {
        var usages = new List<TokenUsage>();
        await foreach (var streamEvent in Provider(Unpriced).ChatStreamEventsAsync([ChatMessage.User("Hi")]))
        {
            if (streamEvent.Usage is not null)
            {
                usages.Add(streamEvent.Usage);
            }
        }

        Assert.False(Assert.Single(usages).IsPriceKnown);
    }

    /// <summary>A current Claude model's own usage carries the list price with no tracker at all.</summary>
    [Fact(DisplayName = "REQ-RAG-164 CallOnClaudeModelCarriesListPrice")]
    public async Task CallOnClaudeModelCarriesListPrice()
    {
        var response = await Provider("claude-sonnet-5-5").CompleteAsync("Hi");

        Assert.True(response.Usage.IsPriceKnown);
        Assert.Equal(3m, response.Usage.EstimatedCostUsd);
    }

    /// <summary>A per-call model override is priced, or not, as the model that was asked.</summary>
    [Fact(DisplayName = "REQ-RAG-164 ModelOverrideIsPricedAsItself")]
    public async Task ModelOverrideIsPricedAsItself()
    {
        var response = await Provider("claude-sonnet-5-5").CompleteAsync("Hi", new LlmCompletionOptions { Model = Unpriced });

        Assert.False(response.Usage.IsPriceKnown);
    }

    /// <summary>A price the host configured reaches the call's own usage, over the built-in one.</summary>
    [Fact(DisplayName = "REQ-RAG-164 ConfiguredPriceReachesTheCallUsage")]
    public async Task ConfiguredPriceReachesTheCallUsage()
    {
        var rag = new TechieRagBuilder()
            .UseCustomLlmProvider(() => Provider("claude-sonnet-5-5"))
            .WithModelPricing("claude-sonnet-5-5", 1m, 1m)
            .WithUsageTracking()
            .Build();

        var response = await rag.GetLlmProvider()!.CompleteAsync("Hi");

        Assert.Equal(1.1m, response.Usage.EstimatedCostUsd);
        Assert.Equal(1.1m, rag.GetTokenTracker().GetEstimatedCost());
    }

    /// <summary>A usage with tokens and no cost, from any provider, never reads as priced at $0.</summary>
    [Fact(DisplayName = "REQ-RAG-164 UnpricedUsageNeverReadsAsFree")]
    public void UnpricedUsageNeverReadsAsFree()
    {
        var usage = new TokenUsage { InputTokens = 10, ModelName = Unpriced };

        Assert.False(usage.IsPriceKnown);
        Assert.True(new TokenUsage().IsPriceKnown);
    }

    /// <summary>A tracker's own price still prices a usage the library priced from its built-in table.</summary>
    [Fact(DisplayName = "REQ-RAG-164 TrackerPriceOverridesBuiltInPrice")]
    public async Task TrackerPriceOverridesBuiltInPrice()
    {
        var response = await Provider("claude-sonnet-5-5").CompleteAsync("Hi");
        var tracker = new TokenUsageTracker();
        tracker.SetModelPricing("claude-sonnet-5-5", 1m, 1m);

        tracker.RecordUsage(response.Usage);

        Assert.Equal(1.1m, response.Usage.EstimatedCostUsd);
    }

    /// <summary>A cost the host writes onto an unpriced call is a known price: totalled, not counted unpriced.</summary>
    [Fact(DisplayName = "REQ-RAG-164 HostCostOnUnpricedCallIsKnown")]
    public async Task HostCostOnUnpricedCallIsKnown()
    {
        var response = await Provider(Unpriced).CompleteAsync("Hi");
        var tracker = new TokenUsageTracker();
        var notKnown = 0;
        tracker.OnPriceNotKnown += (_, _) => notKnown++;

        response.Usage.EstimatedCostUsd = 0.5m;
        tracker.RecordUsage(response.Usage);

        Assert.True(response.Usage.IsPriceKnown);
        Assert.Equal((0.5m, 0, 0), (tracker.GetEstimatedCost(), tracker.GetSessionUsage().UnpricedOperationCount, notKnown));
    }

    /// <summary>A cost the host writes over the built-in price is kept by the tracker.</summary>
    [Fact(DisplayName = "REQ-RAG-164 HostCostOverBuiltInPriceStands")]
    public async Task HostCostOverBuiltInPriceStands()
    {
        var response = await Provider("claude-sonnet-5-5").CompleteAsync("Hi");

        response.Usage.EstimatedCostUsd = 0.25m;
        new TokenUsageTracker().RecordUsage(response.Usage);

        Assert.Equal(0.25m, response.Usage.EstimatedCostUsd);
    }
}
