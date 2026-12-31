namespace TechieRag.Probe;

/// <summary>
/// The probe's bundled launch settings are missing, malformed or of the wrong shape (REQ-FN-056;
/// repair 1226-b).
/// </summary>
public sealed class ProbeLaunchSettingsException : FormatException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="detail">What is wrong, in one sentence.</param>
    public ProbeLaunchSettingsException(string detail)
        : base(detail)
    {
    }
}
