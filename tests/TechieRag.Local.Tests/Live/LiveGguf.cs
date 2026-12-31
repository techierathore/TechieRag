using TechieRag.Local.Runtime;
using Xunit;

namespace TechieRag.Local.Tests.Live;

/// <summary>
/// REQ-RAG-058 / REQ-RAG-192 / REQ-RAG-193: the GGUF models the live tests run on llama.cpp, and why they skip. The
/// models sit in the repository's own test model folder, tests/.artifacts/gguf-models/ (named here so the artifact
/// sweep keeps it; it also holds a .tf-keep). They are put there once by the proof program
/// (samples/TechieRag.GgufProof, modes download and bench), through the library, with their terms shown.
/// </summary>
internal static class LiveGguf
{
    /// <summary>The test model folder, relative to the repository root.</summary>
    public const string ModelFolder = "tests/.artifacts/gguf-models/";

    /// <summary>The chat model: Qwen2.5 0.5B Instruct, Q4_K_M (Apache-2.0), at a pinned commit.</summary>
    public static readonly (string Repository, string File, string Revision) Chat =
        ("Qwen/Qwen2.5-0.5B-Instruct-GGUF", "qwen2.5-0.5b-instruct-q4_k_m.gguf", "9217f5db79a29953eb74d5343926648285ec7e67");

    /// <summary>The LoRA base: stories15M_MOE, F16 (MIT), at a pinned commit.</summary>
    public static readonly (string Repository, string File, string Revision) LoraBase =
        ("ggml-org/stories15M_MOE", "stories15M_MOE-F16.gguf", "b6dd737497465570b5f5e962dbc9d9454ed1e0eb");

    /// <summary>The LoRA adapter made for <see cref="LoraBase"/>: moe_shakespeare15M (MIT), same commit.</summary>
    public static readonly (string Repository, string File, string Revision) LoraAdapter =
        ("ggml-org/stories15M_MOE", "moe_shakespeare15M.gguf", "b6dd737497465570b5f5e962dbc9d9454ed1e0eb");

    private static readonly Lazy<string?> Root = new(FindRoot);

    /// <summary>Gets the full path of the test model folder, or null when the repository has none.</summary>
    public static string? ModelRoot => Root.Value;

    /// <summary>Names a model in the test model folder.</summary>
    /// <param name="model">The repository, file and revision.</param>
    /// <returns>The model.</returns>
    public static LocalModel Model((string Repository, string File, string Revision) model) =>
        LocalModel.FromHuggingFace(model.Repository, model.File, model.Revision, ModelRoot ?? Path.GetTempPath());

    /// <summary>Why a live GGUF test cannot run here, or null when it can.</summary>
    /// <param name="models">The models the test needs on disk.</param>
    /// <returns>The reason, or null.</returns>
    public static string? SkipReason(params (string Repository, string File, string Revision)[] models)
    {
        if (LlamaNative.UnavailableReason is { } unavailable)
        {
            return "Live GGUF test. " + unavailable;
        }

        if (ModelRoot is null)
        {
            return $"Live GGUF test. The test model folder {ModelFolder} does not exist; run samples/TechieRag.GgufProof (download, bench) once.";
        }

        foreach (var model in models)
        {
            var folder = Directory.Exists(ModelRoot)
                ? Directory.GetDirectories(ModelRoot, $"hf--*--{model.File.ToLowerInvariant()}--{model.Revision[..12]}").FirstOrDefault()
                : null;
            if (folder is null || !File.Exists(Path.Combine(folder, ".techierag-verified")))
            {
                return $"Live GGUF test. {model.Repository}/{model.File} is not downloaded and verified under {ModelFolder}; run samples/TechieRag.GgufProof (download, bench) once.";
            }
        }

        return null;
    }

    private static string? FindRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var candidate = Path.Combine(directory.FullName, ModelFolder);
            if (Directory.Exists(candidate))
            {
                return Path.GetFullPath(candidate);
            }

            directory = directory.Parent;
        }

        return null;
    }
}

/// <summary>A fact that runs only when the llama.cpp engine loads and the named GGUF models are in the test folder.</summary>
public sealed class LiveGgufFactAttribute : FactAttribute
{
    /// <summary>Sets the skip reason for the chat model.</summary>
    public LiveGgufFactAttribute()
    {
        Skip = LiveGguf.SkipReason(LiveGguf.Chat);
    }

    /// <summary>Sets whether the LoRA base and adapter are needed instead of the chat model.</summary>
    public bool NeedsLora
    {
        get => false;
        init => Skip = value ? LiveGguf.SkipReason(LiveGguf.LoraBase, LiveGguf.LoraAdapter) : LiveGguf.SkipReason(LiveGguf.Chat);
    }
}
