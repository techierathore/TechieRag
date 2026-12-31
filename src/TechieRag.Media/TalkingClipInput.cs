namespace TechieRag.Media;

/// <summary>A talking clip from pictures of the people, their voice samples and a line of direction.</summary>
public sealed class TalkingClipInput : MediaInput
{
    /// <summary>Gets the reference pictures, in order; at least one.</summary>
    public required IReadOnlyList<string> Pictures { get; init; }

    /// <summary>Gets the voice samples, in order.</summary>
    public IReadOnlyList<string> Voices { get; init; } = [];

    /// <summary>Gets the width in pixels.</summary>
    public int Width { get; init; } = 480;

    /// <summary>Gets the height in pixels.</summary>
    public int Height { get; init; } = 864;

    /// <summary>Gets the length in seconds.</summary>
    public double Seconds { get; init; } = 4.5;

    /// <summary>Gets the number of denoising steps.</summary>
    public int Steps { get; init; } = 20;

    /// <summary>Gets whether the H3 engine reads its transformer from disk block by block; other engines ignore it.</summary>
    public bool LowMemory { get; init; } = true;
}
