namespace TechieRag.Local.Runtime;

/// <summary>A LoRA adapter in GGUF format loaded on a GGUF base model, and its scale (REQ-RAG-193 / BRD-283).</summary>
/// <param name="Model">The adapter, named on Hugging Face like a model: its own terms, download and SHA-256 check.</param>
/// <param name="Scale">How strongly it applies; 1 is as trained.</param>
internal sealed record LocalModelAdapter(LocalModel Model, float Scale)
{
    /// <summary>Gets the adapter file's path in the model root, once its name is resolved to a commit.</summary>
    /// <exception cref="InvalidOperationException">The adapter has not been resolved yet.</exception>
    public string FilePath
    {
        get
        {
            var variant = Model.FindVariant(LocalModelFormat.Gguf)
                ?? throw new InvalidOperationException($"The LoRA adapter '{Model.Id}' has not been resolved on Hugging Face yet.");
            return Path.Combine(Model.GetDirectory(variant), variant.Files[0].FileName);
        }
    }
}
