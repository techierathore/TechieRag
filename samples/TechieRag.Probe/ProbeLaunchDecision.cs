namespace TechieRag.Probe;

/// <summary>
/// What one launch of the probe may do, worked out afresh on every launch from the bundled settings
/// and, on Android, the launch intent (REQ-FN-056; repair 1226-b). Every permission is off unless the
/// settings turn it on; a refused launch runs nothing and writes nothing.
/// </summary>
/// <remarks>This type uses no MAUI types so the unit tests compile it directly.</remarks>
/// <param name="AutoRun">Whether the embed button is pressed once the page appears.</param>
/// <param name="AutoRunLocal">Whether the local-model button is pressed once the page appears.</param>
/// <param name="AllowModelDownload">Whether this test launch may download missing model files.</param>
/// <param name="LaunchFolder">The host launch folder named by the settings; empty for none.</param>
/// <param name="IsTestLaunch">Whether this is a test launch (auto-run, a launch folder, or settings that could not be read).</param>
/// <param name="UsesSandbox">Whether a test launch gets a fresh folder in the app's own device storage (Android) instead of a host folder.</param>
/// <param name="Refusal">Why the launch is refused, or null when it may go ahead.</param>
public sealed record ProbeLaunchDecision(
    bool AutoRun,
    bool AutoRunLocal,
    bool AllowModelDownload,
    string LaunchFolder,
    bool IsTestLaunch,
    bool UsesSandbox,
    string? Refusal)
{
    /// <summary>Gets whether a test launch must stay offline.</summary>
    public bool IsOfflineTestLaunch => IsTestLaunch && !AllowModelDownload;

    /// <summary>Gets whether this is a genuine manual launch: no test request and nothing refused.</summary>
    public bool IsManualLaunch => !IsTestLaunch && Refusal is null;

    /// <summary>Builds a refused launch: a test launch with every permission off.</summary>
    /// <param name="reason">Why it is refused.</param>
    /// <param name="usesSandbox">Whether the head keeps launches in device storage.</param>
    /// <returns>The refused decision.</returns>
    public static ProbeLaunchDecision Refused(string reason, bool usesSandbox) =>
        new(false, false, false, string.Empty, true, usesSandbox, reason);
}
