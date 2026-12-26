namespace TechieRag.Probe;

/// <summary>
/// Where one launch of the probe writes (REQ-FN-056; repair 1226-b): its own claimed launch folder, the
/// app's normal storage (a genuine manual launch only), or nowhere because the launch was refused.
/// </summary>
/// <remarks>This type uses no MAUI types so the unit tests compile it directly.</remarks>
/// <param name="Folder">The claimed launch folder of a test launch, or null.</param>
/// <param name="Refusal">Why the launch is refused, or null.</param>
public sealed record ProbeLaunchStart(ProbeLaunchFolder? Folder, string? Refusal)
{
    /// <summary>Gets whether this launch uses the app's normal storage: a manual launch with no test request.</summary>
    public bool UsesAppStorage => Folder is null && Refusal is null;
}
