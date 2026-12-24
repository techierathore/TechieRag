namespace TechieRag.Media;

/// <summary>A request for one picture.</summary>
public sealed class PictureRequest
{
    /// <summary>Gets the line of text that describes the picture.</summary>
    public required string Prompt { get; init; }

    /// <summary>Gets the PNG file to write; its folder is created when missing.</summary>
    public required string OutputPath { get; init; }

    /// <summary>Gets the model; <see cref="MediaModel.SdTurbo"/> when not set.</summary>
    public MediaModel Model { get; init; } = MediaModel.SdTurbo;

    /// <summary>Gets the width in pixels, a multiple of 64.</summary>
    public int Width { get; init; } = 512;

    /// <summary>Gets the height in pixels, a multiple of 64.</summary>
    public int Height { get; init; } = 512;

    /// <summary>Gets the number of sampling steps; SD-Turbo needs one to four.</summary>
    public int Steps { get; init; } = 4;

    /// <summary>Gets the guidance scale; SD-Turbo is made for 1.</summary>
    public float GuidanceScale { get; init; } = 1f;

    /// <summary>Gets the seed; the same seed and request make the same picture.</summary>
    public long Seed { get; init; } = 42;
}
