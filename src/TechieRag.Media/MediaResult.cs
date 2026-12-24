namespace TechieRag.Media;

/// <summary>What a generation made.</summary>
/// <param name="FilePath">The file written: a PNG for a picture, an MP4 with sound for a video.</param>
/// <param name="Elapsed">How long the generation took, without the download.</param>
public sealed record MediaResult(string FilePath, TimeSpan Elapsed);
