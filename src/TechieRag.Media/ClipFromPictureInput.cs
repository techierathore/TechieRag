namespace TechieRag.Media;

/// <summary>
/// A clip from a picture and a line of text. How the picture is used is the model's: the H3 engine takes it as a
/// reference for who and what is in the clip, not as the first frame.
/// </summary>
public sealed class ClipFromPictureInput : MediaInput
{
    /// <summary>Gets the picture file.</summary>
    public required string Picture { get; init; }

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
