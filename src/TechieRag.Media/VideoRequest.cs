namespace TechieRag.Media;

/// <summary>
/// A request for one talking clip: a line of direction, the pictures of the people in it, and their voice samples.
/// </summary>
public sealed class VideoRequest
{
    /// <summary>Gets the direction: scene, action, camera and what is said.</summary>
    public required string Prompt { get; init; }

    /// <summary>Gets the reference pictures, in order (<c>Picture 1</c>, <c>Picture 2</c> in the prompt); at least one.</summary>
    public required IReadOnlyList<string> Pictures { get; init; }

    /// <summary>Gets the voice samples, in order; each 2 to 15 seconds, at most three, 15 seconds together.</summary>
    public IReadOnlyList<string> Voices { get; init; } = [];

    /// <summary>Gets the MP4 file to write; its folder is created when missing.</summary>
    public required string OutputPath { get; init; }

    /// <summary>Gets the model; <see cref="MediaModel.MiniMaxH3Talking"/> when not set.</summary>
    public MediaModel Model { get; init; } = MediaModel.MiniMaxH3Talking;

    /// <summary>Gets the width in pixels, a multiple of 32.</summary>
    public int Width { get; init; } = 480;

    /// <summary>Gets the height in pixels, a multiple of 32.</summary>
    public int Height { get; init; } = 864;

    /// <summary>Gets the length in seconds; the engine rounds it up to its frame grid (24 frames a second).</summary>
    public double Seconds { get; init; } = 4.5;

    /// <summary>Gets the number of denoising steps.</summary>
    public int Steps { get; init; } = 20;

    /// <summary>Gets the seed.</summary>
    public long Seed { get; init; } = 42;

    /// <summary>
    /// Gets whether the transformer is read from disk block by block instead of held in memory: about
    /// 2 GB for the transformer instead of 36 GB, about a quarter slower. On by default.
    /// </summary>
    public bool LowMemory { get; init; } = true;
}
