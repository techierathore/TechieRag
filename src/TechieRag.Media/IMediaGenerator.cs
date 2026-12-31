namespace TechieRag.Media;

/// <summary>
/// One media model, ready to make what it makes (REQ-RAG-185). A generator stands for one model, describes itself
/// and has one call. A new kind of work is a new <see cref="MediaInput"/> type; it never adds a member here.
/// </summary>
/// <remarks>
/// Get a generator from <see cref="MediaGeneratorFactory.CreateForModel(string, MediaGeneratorOptions?)"/>; an app
/// adds its own with <see cref="MediaGeneratorFactory.Register"/>.
/// </remarks>
public interface IMediaGenerator
{
    /// <summary>
    /// Gets what the model is: its route, the input types it takes, what it gives out, its limits, its platform, its
    /// files and its engine.
    /// </summary>
    MediaGeneratorDescription Description { get; }

    /// <summary>Makes one file from one input.</summary>
    /// <param name="input">What to make; its type says which kind of work it is.</param>
    /// <param name="progress">Receives download and engine reports; may be <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the download, or the generation at the engine's next step.</param>
    /// <returns>The file and how long the generation took.</returns>
    /// <exception cref="ArgumentException">The model does not take this input, or the input is over a limit. Thrown
    /// before anything is downloaded.</exception>
    /// <exception cref="PlatformNotSupportedException">The model does not run on this platform.</exception>
    /// <exception cref="MediaGenerationException">The engine failed.</exception>
    /// <exception cref="OperationCanceledException">The generation was cancelled.</exception>
    Task<MediaResult> GenerateAsync(MediaInput input, IProgress<MediaProgress>? progress = null, CancellationToken cancellationToken = default);
}
