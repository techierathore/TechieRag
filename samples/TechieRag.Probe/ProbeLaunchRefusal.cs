namespace TechieRag.Probe;

/// <summary>
/// Why a test launch's folder was refused (REQ-FN-056, repair job 1, 26 Dec 2026).
/// </summary>
public enum ProbeLaunchRefusal
{
    /// <summary>No folder was named, or the named folder does not exist.</summary>
    Missing,

    /// <summary>The folder is not strictly inside a <c>tests/.artifacts</c> folder.</summary>
    Escaping,

    /// <summary>The folder, or a folder between it and <c>tests</c>, is a symbolic link or reparse point.</summary>
    Linked,

    /// <summary>The folder already holds something (another launch claimed it) or is a shared app folder.</summary>
    Shared
}
