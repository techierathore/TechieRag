using System.Diagnostics;

namespace TechieRag.Tests.Unit;

/// <summary>
/// A fresh folder under <c>tests/.artifacts/repair-1226-b/</c> for one test, with helpers to place
/// stand-in commands first on <c>PATH</c> and run a repository script (repair job 1, 26 Dec 2026;
/// repair 1226-b moved new harnesses into that job's proof folder).
/// Nothing is written outside it; it is kept for the record and swept with the run's artifacts.
/// </summary>
internal sealed class ScriptHarness
{
    private ScriptHarness(string root)
    {
        Root = root;
        BinFolder = Path.Combine(root, "bin");
        Directory.CreateDirectory(BinFolder);
    }

    /// <summary>Gets the harness folder.</summary>
    public string Root { get; }

    /// <summary>Gets the folder put first on <c>PATH</c>.</summary>
    public string BinFolder { get; }

    /// <summary>Creates a new, uniquely named harness.</summary>
    /// <param name="name">A short name for the test.</param>
    /// <returns>The harness.</returns>
    public static ScriptHarness Create(string name)
    {
        var root = Path.Combine(LibraryRepoFiles.Root(), "tests", ".artifacts", "repair-1226-b",
            $"harness-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{name}-{Guid.NewGuid().ToString("N")[..6]}");
        Directory.CreateDirectory(root);
        return new ScriptHarness(root);
    }

    /// <summary>Writes an executable stand-in command into <see cref="BinFolder"/>.</summary>
    /// <param name="name">The command name, for example <c>adb</c>.</param>
    /// <param name="body">The bash body after the shebang.</param>
    public void AddCommand(string name, string body)
    {
        var path = Path.Combine(BinFolder, name);
        File.WriteAllText(path, "#!/usr/bin/env bash\n" + body.Replace("\r\n", "\n"));
        if (!OperatingSystem.IsWindows())
        {
            File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /// <summary>Runs a repository script with bash, the stand-ins first on <c>PATH</c>.</summary>
    /// <param name="script">The script, relative to the repository root.</param>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="environment">Variables to set; a null value removes the variable.</param>
    /// <returns>The exit code and the combined output.</returns>
    public (int ExitCode, string Output) Run(string script, IEnumerable<string> arguments, IReadOnlyDictionary<string, string?> environment)
    {
        var start = new ProcessStartInfo("bash")
        {
            WorkingDirectory = Root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        start.ArgumentList.Add(Path.Combine(LibraryRepoFiles.Root(), script));
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        start.Environment["PATH"] = BinFolder + Path.PathSeparator + Environment.GetEnvironmentVariable("PATH");
        foreach (var (key, value) in environment)
        {
            if (value is null)
            {
                start.Environment.Remove(key);
            }
            else
            {
                start.Environment[key] = value;
            }
        }

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromSeconds(60)))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"{script} did not finish within 60 s.");
        }

        return (process.ExitCode, output.Result + error.Result);
    }
}
