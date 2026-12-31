namespace TechieRag.Media;

/// <summary>The engine that runs a model.</summary>
/// <param name="Name">The engine's name.</param>
/// <param name="Version">The version carried or used.</param>
/// <param name="License">The engine's licence.</param>
public sealed record MediaEngine(string Name, string Version, string License);
