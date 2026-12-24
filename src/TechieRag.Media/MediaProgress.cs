namespace TechieRag.Media;

/// <summary>One progress report from a download or a generation.</summary>
/// <param name="Stage">
/// What is running: <c>download</c> (counts are bytes), or the engine's own stage name, such as
/// <c>sampling</c> or <c>denoise</c> (counts are steps).
/// </param>
/// <param name="Completed">How much of the stage is done.</param>
/// <param name="Total">The stage's size; 0 when unknown.</param>
/// <param name="Detail">The file being downloaded, else <see langword="null"/>.</param>
public sealed record MediaProgress(string Stage, long Completed, long Total, string? Detail = null);
