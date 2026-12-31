namespace TechieRag.Media;

/// <summary>A picture from a line of text.</summary>
public sealed class PictureFromTextInput : MediaInput
{
    /// <summary>Gets the width in pixels.</summary>
    public int Width { get; init; } = 512;

    /// <summary>Gets the height in pixels.</summary>
    public int Height { get; init; } = 512;

    /// <summary>Gets the number of sampling steps.</summary>
    public int Steps { get; init; } = 4;

    /// <summary>Gets the guidance scale.</summary>
    public float GuidanceScale { get; init; } = 1f;
}
