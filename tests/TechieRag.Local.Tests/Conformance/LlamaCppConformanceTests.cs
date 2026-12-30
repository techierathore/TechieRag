using TechieRag.Local.Runtime;
using TechieRag.Local.Tests.Live;
using TechieRag.Local.Tests.TestDoubles;
using Xunit;

namespace TechieRag.Local.Tests.Conformance;

/// <summary>
/// REQ-RAG-058 / BRD-97 (amended 2026-12-29): the same provider contract, on the second engine. Every conformance test
/// runs through <see cref="LocalLlmProvider"/> on llama.cpp with a real GGUF model (Qwen2.5 0.5B Instruct, Q4_K_M) from
/// the test model folder: answers and usage, stream order, the context check before inference, the token limit,
/// cancellation, typed answers through the JSON grammar, the model's own tokenizer, and the engine never showing.
/// Skipped, with the reason, when the engine or the model is not here (<see cref="LiveGguf"/>).
/// </summary>
[Collection(LiveLocalLlmCollection.Name)]
[GgufRuntime]
public sealed class LlamaCppConformanceTests : LocalLlmConformanceTests
{
    private static readonly LocalModel Model = LiveGguf.Model(LiveGguf.Chat);

    private readonly CountingLocalLlmRuntime runtime = new(new LlamaCppRuntime(LiveGguf.Chat.File, []));

    private protected override LocalLlmProvider CreateProvider(Action<LocalLlmOptions>? configure = null)
    {
        var options = new LocalLlmOptions { Model = Model };
        configure?.Invoke(options);
        return new LocalLlmProvider(options, null, runtime, MemoryGate.ForThisDevice, LocalModelStore.Shared, LocalModel.IsPhonePlatform);
    }

    private protected override void PrepareJsonAnswer(string json)
    {
    }

    private protected override void PrepareLongAnswer()
    {
    }

    private protected override int ExpectedTokenCount(string text)
    {
        using var tokenizer = runtime.LoadTokenizer(Model.Resolution!.Directory);
        return tokenizer.CountTokens(text);
    }

    private protected override void AssertNoInference() => Assert.Equal(0, runtime.GenerateCount);
}

/// <summary>Marks a conformance class that runs on llama.cpp with a GGUF model; it skips as <see cref="LiveGguf"/> says.</summary>
[AttributeUsage(AttributeTargets.Class, AllowMultiple = false, Inherited = false)]
public sealed class GgufRuntimeAttribute : Attribute
{
}
