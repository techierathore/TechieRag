namespace TechieRag.Local.Runtime;

/// <summary>
/// TechieRag.Local's second engine: llama.cpp, for one GGUF file, carried in the package as <c>libtechierag_llama</c>
/// (REQ-RAG-058 / BRD-97, amended 2026-12-29; DECISIONS.md 2026-12-29).
/// </summary>
/// <remarks>
/// <para><b>Chosen from the model, never by the app.</b> <see cref="LocalRuntimeSelector.For"/> returns this runtime for a
/// model named by a <c>.gguf</c> file; ONNX models keep <see cref="OnnxGenAiRuntime"/>. Everything observable stays in
/// <see cref="LocalLlmProvider"/> above the seam, so both engines behave alike.</para>
/// <para><b>Graphics processor.</b> Every layer is offered to the graphics processor (<c>-1</c>): Metal on Apple silicon;
/// a build without a GPU back end keeps them on the processor, so the same call works everywhere.</para>
/// <para><b>LoRA.</b> The adapters a model was given with <see cref="LocalModel.WithAdapter"/> are loaded on the base model
/// and applied to its context at their scale (REQ-RAG-193 / BRD-283).</para>
/// </remarks>
internal sealed class LlamaCppRuntime : ILocalLlmRuntime
{
    private readonly IReadOnlyList<(Func<string> Path, float Scale)> adapters;

    /// <summary>Creates the runtime for a model and its adapters.</summary>
    /// <param name="ggufFileName">The model's GGUF file name inside its folder.</param>
    /// <param name="adapters">Each adapter's path (resolved when the model loads, after its download) and scale.</param>
    public LlamaCppRuntime(string ggufFileName, IReadOnlyList<(Func<string> Path, float Scale)>? adapters = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(ggufFileName);
        GgufFileName = ggufFileName;
        this.adapters = adapters ?? [];
    }

    /// <inheritdoc/>
    public string Name => "llama.cpp";

    /// <inheritdoc/>
    public LocalModelFormat Format => LocalModelFormat.Gguf;

    /// <summary>Gets the model's GGUF file name inside its folder.</summary>
    public string GgufFileName { get; }

    /// <summary>Gets whether the GGUF engine's library loaded on this machine.</summary>
    public static bool IsAvailable => LlamaNative.UnavailableReason is null;

    /// <inheritdoc/>
    public ILocalTokenizer LoadTokenizer(string modelDirectory) =>
        LlamaCppModel.LoadVocabulary(PathOf(modelDirectory));

    /// <inheritdoc/>
    public ILocalLlmModel Load(string modelDirectory, int contextSize, int? threads) =>
        LlamaCppModel.Load(PathOf(modelDirectory), contextSize, threads, adapters.Select(a => (a.Path(), a.Scale)).ToList());

    private string PathOf(string modelDirectory)
    {
        if (LlamaNative.UnavailableReason is { } reason)
        {
            throw new PlatformNotSupportedException(reason);
        }

        return Path.Combine(modelDirectory, GgufFileName);
    }
}
