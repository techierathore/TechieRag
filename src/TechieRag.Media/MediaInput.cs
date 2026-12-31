namespace TechieRag.Media;

/// <summary>
/// What every kind of media work has: a line of text, the file to write and a seed (REQ-RAG-186). Each kind of work
/// is a type of its own on this base; a later kind is a further type.
/// </summary>
public abstract class MediaInput
{
    /// <summary>Creates an input.</summary>
    protected MediaInput()
    {
    }

    /// <summary>Gets the line of text that says what to make.</summary>
    public required string Prompt { get; init; }

    /// <summary>Gets the file to write; its folder is created when missing.</summary>
    public required string OutputPath { get; init; }

    /// <summary>Gets the seed; the same seed and input make the same result.</summary>
    public long Seed { get; init; } = 42;
}
