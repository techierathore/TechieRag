namespace TechieRag.Media;

/// <summary>Settings for <see cref="MediaGenerator"/>.</summary>
public sealed class MediaGeneratorOptions
{
    /// <summary>
    /// Gets the model root; <see langword="null"/> uses <see cref="TechieRag.Models.ModelRoot.Current"/>.
    /// Files land in <c>&lt;root&gt;/media/&lt;model&gt;</c>.
    /// </summary>
    public string? ModelRoot { get; init; }

    /// <summary>
    /// Gets the Hugging Face access token. When set, downloads are signed in; it is sent only to
    /// huggingface.co, never stored and never logged. <see langword="null"/> downloads without signing in.
    /// </summary>
    public string? HuggingFaceToken { get; init; }

    /// <summary>Gets how many files download at the same time.</summary>
    public int ParallelDownloads { get; init; } = 4;
}
