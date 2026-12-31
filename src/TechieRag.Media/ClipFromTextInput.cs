namespace TechieRag.Media;

/// <summary>A clip from a line of text alone.</summary>
public sealed class ClipFromTextInput : MediaInput
{
    /// <summary>Gets the width in pixels.</summary>
    public int Width { get; init; } = 480;

    /// <summary>Gets the height in pixels.</summary>
    public int Height { get; init; } = 864;

    /// <summary>Gets the length in seconds.</summary>
    public double Seconds { get; init; } = 4.5;

    /// <summary>Gets the number of denoising steps.</summary>
    public int Steps { get; init; } = 20;
}
