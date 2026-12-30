using TechieRag.Local.Runtime;
using TechieRag.Local.Tests.TestDoubles;
using TechieRag.Models;
using Xunit;

namespace TechieRag.Local.Tests.Live;

/// <summary>
/// REQ-RAG-058 / REQ-RAG-193 (BRD-97 amended, BRD-283): the GGUF engine with real files from the test model folder:
/// the memory check refuses before llama.cpp loads anything, and a LoRA adapter changes the answer to the same prompt
/// with the same settings. Skipped, with the reason, when the engine or the files are not here (<see cref="LiveGguf"/>).
/// </summary>
[Collection(LiveLocalLlmCollection.Name)]
public sealed class LiveGgufTests
{
    /// <summary>
    /// With less free memory than the model needs, LoadAsync throws LocalModelMemoryException naming both figures, and
    /// the engine was never asked to load (no generation, no model).
    /// </summary>
    [LiveGgufFact(DisplayName = "REQ-RAG-058 GgufMemoryCheckedBeforeLoading")]
    public async Task GgufMemoryCheckedBeforeLoading()
    {
        var runtime = new CountingLocalLlmRuntime(new LlamaCppRuntime(LiveGguf.Chat.File, []));
        var options = new LocalLlmOptions { Model = LiveGguf.Model(LiveGguf.Chat) };
        using var provider = new LocalLlmProvider(options, null, runtime, new MemoryGate(() => 64L * 1024 * 1024), LocalModelStore.Shared, LocalModel.IsPhonePlatform);

        var refused = await Assert.ThrowsAsync<LocalModelMemoryException>(() => provider.LoadAsync());

        Assert.True(refused.RequiredBytes > refused.AvailableBytes);
        Assert.Equal((0, 0), (runtime.LoadCount, runtime.GenerateCount));
    }

    /// <summary>
    /// The LoRA adapter made for the base model loads on it and changes the answer: the same prompt, greedy decoding,
    /// the same token limit, gives a different text with the adapter than without it.
    /// </summary>
    [LiveGgufFact(DisplayName = "REQ-RAG-193 AdapterChangesTheAnswer", NeedsLora = true)]
    public async Task AdapterChangesTheAnswer()
    {
        var baseModel = LiveGguf.Model(LiveGguf.LoraBase);
        var withAdapter = baseModel.WithAdapter(LiveGguf.LoraAdapter.Repository, LiveGguf.LoraAdapter.File, LiveGguf.LoraAdapter.Revision);
        var settings = new LlmCompletionOptions { Temperature = 0f, MaxTokens = 32 };

        async Task<string> AnswerAsync(LocalModel model)
        {
            using var provider = new LocalLlmProvider(new LocalLlmOptions { Model = model, Temperature = 0f });
            return (await provider.CompleteAsync("Once upon a time", settings)).Content ?? string.Empty;
        }

        var plain = await AnswerAsync(baseModel);
        var adapted = await AnswerAsync(withAdapter);

        Assert.False(string.IsNullOrWhiteSpace(plain));
        Assert.False(string.IsNullOrWhiteSpace(adapted));
        Assert.NotEqual(plain, adapted);
    }
}
