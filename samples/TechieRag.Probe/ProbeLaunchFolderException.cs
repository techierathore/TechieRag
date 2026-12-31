namespace TechieRag.Probe;

/// <summary>
/// Thrown when a test launch's folder is refused; nothing was written or cleared (REQ-FN-056).
/// </summary>
public sealed class ProbeLaunchFolderException : InvalidOperationException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="reason">Why the folder was refused.</param>
    /// <param name="path">The folder as given, or null when none was given.</param>
    /// <param name="detail">What was found, in plain words.</param>
    public ProbeLaunchFolderException(ProbeLaunchRefusal reason, string? path, string detail)
        : base($"{reason.ToString().ToLowerInvariant()}: {detail} (folder: {path ?? "none given"})")
    {
        Reason = reason;
        Path = path;
    }

    /// <summary>Gets why the folder was refused.</summary>
    public ProbeLaunchRefusal Reason { get; }

    /// <summary>Gets the folder as given, or null.</summary>
    public string? Path { get; }
}
