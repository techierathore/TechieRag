using Xunit;

namespace TechieRag.Tests.Unit;

/// <summary>
/// A <see cref="FactAttribute"/> for a test that runs one of the repository's bash scripts with
/// stand-ins on <c>PATH</c>; skipped with a reason on Windows, where those scripts do not run.
/// </summary>
public sealed class BashTheoryAttribute : TheoryAttribute
{
    /// <summary>Initializes a new instance of the <see cref="BashTheoryAttribute"/> class.</summary>
    public BashTheoryAttribute()
    {
        if (OperatingSystem.IsWindows())
        {
            Skip = "Runs a bash script with stand-ins on PATH; the scripts target macOS and Linux runners.";
        }
    }
}
