using System.Diagnostics;
using System.Runtime.InteropServices;
using Xunit;

namespace TechieRag.Tests;

/// <summary>
/// REQ-FN-082 to REQ-FN-084 / BRD-307 to BRD-309: the local packages made on the Mac with
/// <c>bash pack-local.sh</c>, so an app can use today's TechieRag without waiting for a GitHub release.
/// </summary>
/// <remarks>
/// Every folder these tests touch is a fresh one under <c>tests/.artifacts/local-package-tests</c>: a
/// fake package store, a fake output folder and a fake app. The real package store, the real
/// <c>nupkg/local</c> folder and nuget.org are never used; the published versions come from a fixture
/// folder named through <c>NUGET_FLAT_BASE</c>.
/// </remarks>
public sealed class LocalPackageTests : IDisposable
{
    private readonly string workFolder;

    /// <summary>Creates this test's own working folder under <c>tests/.artifacts</c>.</summary>
    public LocalPackageTests()
    {
        workFolder = Path.Combine(RepoRoot(), "tests", ".artifacts", "local-package-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workFolder);
    }

    /// <summary>
    /// An app built against a TechieRag package whose version ends in <c>-local.N</c> (the package
    /// store folder <c>techierag/1.3.1-local.7/build</c>) gets none of the four help pages written into
    /// its repository: <c>.techierag</c>, <c>.claude</c>, <c>.opencode</c> and <c>.codex</c> stay absent.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-084 LocalPackageLeavesHelpPagesAlone")]
    public void LocalPackageLeavesHelpPagesAlone()
    {
        var app = BuildFakeApp("1.3.1-local.7");

        foreach (var page in HelpPages)
        {
            Assert.False(File.Exists(Path.Combine(app, page)), page + " was written by a local package build");
        }
    }

    /// <summary>
    /// An app built against a published TechieRag package (store folder <c>techierag/1.3.0/build</c>)
    /// still gets all four help pages written, as before the change.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-084 PublishedPackageWritesHelpPages")]
    public void PublishedPackageWritesHelpPages()
    {
        var app = BuildFakeApp("1.3.0");

        foreach (var page in HelpPages)
        {
            Assert.True(File.Exists(Path.Combine(app, page)), page + " was not written by a published package build");
        }
    }

    /// <summary>
    /// With nuget.org reporting 1.4.2 as the last published version, three runs of
    /// <c>pack-local.sh --version-only</c> give three different versions, each <c>1.4.3-local.N</c>
    /// with N rising, so each is above the published one and none is used twice.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-083 LocalVersionRisesAboveThePublished")]
    public void LocalVersionRisesAboveThePublished()
    {
        var versions = Enumerable.Range(0, 3).Select(_ => RunScript("--version-only").Trim().Split('\n').Last().Trim()).ToList();

        Assert.Equal(3, versions.Distinct().Count());
        var numbers = versions.Select(version =>
        {
            Assert.StartsWith("1.4.3-local.", version);
            return int.Parse(version["1.4.3-local.".Length..]);
        }).ToList();
        Assert.True(numbers[0] < numbers[1] && numbers[1] < numbers[2], "local numbers do not rise: " + string.Join(", ", versions));
    }

    /// <summary>
    /// With three local versions made by the command (1.3.1-local.1 to .3), a published 1.3.0, a
    /// <c>-local</c> version the command did not make, and another package's local version,
    /// <c>pack-local.sh --prune-only</c> removes only 1.3.1-local.1, from the output folder and from the
    /// package store; everything else stays.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-083 PruneKeepsTheLastTwoItMade")]
    public void PruneKeepsTheLastTwoItMade()
    {
        var output = Path.Combine(workFolder, "out");
        var store = Path.Combine(workFolder, "store");
        Directory.CreateDirectory(output);
        File.WriteAllLines(Path.Combine(output, "made-versions.txt"), ["1.3.1-local.1", "1.3.1-local.2", "1.3.1-local.3"]);
        foreach (var version in new[] { "1.3.1-local.1", "1.3.1-local.2", "1.3.1-local.3" })
        {
            File.WriteAllText(Path.Combine(output, $"TechieRag.{version}.nupkg"), "x");
            File.WriteAllText(Path.Combine(output, $"TechieRag.Media.{version}.nupkg"), "x");
            Directory.CreateDirectory(Path.Combine(store, "techierag", version));
            Directory.CreateDirectory(Path.Combine(store, "techierag.media", version));
        }

        Directory.CreateDirectory(Path.Combine(store, "techierag", "1.3.0"));
        Directory.CreateDirectory(Path.Combine(store, "techierag", "1.3.1-local.99"));
        Directory.CreateDirectory(Path.Combine(store, "otherpackage", "1.3.1-local.1"));

        RunScript("--prune-only");

        Assert.False(File.Exists(Path.Combine(output, "TechieRag.1.3.1-local.1.nupkg")));
        Assert.False(File.Exists(Path.Combine(output, "TechieRag.Media.1.3.1-local.1.nupkg")));
        Assert.False(Directory.Exists(Path.Combine(store, "techierag", "1.3.1-local.1")));
        Assert.False(Directory.Exists(Path.Combine(store, "techierag.media", "1.3.1-local.1")));
        Assert.True(File.Exists(Path.Combine(output, "TechieRag.1.3.1-local.2.nupkg")));
        Assert.True(File.Exists(Path.Combine(output, "TechieRag.1.3.1-local.3.nupkg")));
        Assert.True(Directory.Exists(Path.Combine(store, "techierag", "1.3.1-local.2")));
        Assert.True(Directory.Exists(Path.Combine(store, "techierag", "1.3.1-local.3")));
        Assert.True(Directory.Exists(Path.Combine(store, "techierag", "1.3.0")));
        Assert.True(Directory.Exists(Path.Combine(store, "techierag", "1.3.1-local.99")));
        Assert.True(Directory.Exists(Path.Combine(store, "otherpackage", "1.3.1-local.1")));
    }

    /// <summary>
    /// The local folder sits under <c>nupkg/</c>, which the repository's <c>.gitignore</c> ignores,
    /// and the command names <c>nupkg/local</c> as its default folder.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-083 LocalFolderIsIgnoredByGit")]
    public void LocalFolderIsIgnoredByGit()
    {
        var ignore = File.ReadAllLines(Path.Combine(RepoRoot(), ".gitignore")).Select(line => line.Trim());
        Assert.Contains("nupkg/", ignore);
        Assert.Contains("nupkg/local", File.ReadAllText(Path.Combine(RepoRoot(), "pack-local.sh")));
    }

    /// <summary>
    /// <c>pack-local.sh</c> packs every packable project under <c>src/</c> (all nine), runs the release
    /// workflows' own check of assembly versions and Media and Local native files, keeps its build cache
    /// between runs so unchanged native parts are not compiled again, refuses to run off a Mac, and prints
    /// the version, the time taken and the folder.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-082 PackCommandCoversEveryPackage")]
    public void PackCommandCoversEveryPackage()
    {
        var script = File.ReadAllText(Path.Combine(RepoRoot(), "pack-local.sh"));
        var listed = script.Split('\n').Single(line => line.StartsWith("PROJECTS=", StringComparison.Ordinal))
            .Split('"')[1].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var packable = Directory.GetDirectories(Path.Combine(RepoRoot(), "src"))
            .Select(Path.GetFileName)
            .Where(name => File.Exists(Path.Combine(RepoRoot(), "src", name!, name + ".csproj")))
            .Where(name => !File.ReadAllText(Path.Combine(RepoRoot(), "src", name!, name + ".csproj")).Contains("<IsPackable>false</IsPackable>"))
            .OrderBy(name => name)
            .ToList();

        Assert.Equal(9, packable.Count);
        Assert.Equal(packable, listed.OrderBy(name => name));
        Assert.Contains("check-package-assembly-versions.cs", script);
        Assert.Contains("--artifacts-path \"$build\"", script);
        Assert.Contains("build=\"$OUT/.build\"", script);
        Assert.Contains("Darwin", script);
        Assert.Contains("version : ", script);
        Assert.Contains("time    : ", script);
        Assert.Contains("folder  : ", script);
    }

    /// <summary>
    /// Eight <c>pack-local.sh --version-only</c> commands started at the same moment get eight different
    /// version numbers: the command holds a lock, so no two runs can read the same counter.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-083 RunsAtTheSameMomentGetDifferentVersions")]
    public void RunsAtTheSameMomentGetDifferentVersions()
    {
        PrepareFixture();
        var runs = Enumerable.Range(0, 8).Select(_ => Task.Run(() => RunScriptRaw("--version-only", null))).ToArray();
        Task.WaitAll(runs);

        foreach (var run in runs)
        {
            Assert.True(run.Result.ExitCode == 0, "a run failed:\n" + run.Result.Output);
        }

        var versions = runs.Select(run => VersionLine(run.Result.Output)).ToList();
        Assert.Equal(8, versions.Distinct().Count());
    }

    /// <summary>
    /// While another program holds the system lock on <c>.pack-local.lockfile</c>, a command told not to
    /// wait stops with a plain sentence and reserves no number; both <c>--version-only</c> and
    /// <c>--prune-only</c> are stopped.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-083 BusyLockStopsWithAPlainSentence")]
    public void BusyLockStopsWithAPlainSentence()
    {
        PrepareFixture();
        var holder = HoldSystemLock();
        try
        {
            foreach (var mode in new[] { "--version-only", "--prune-only" })
            {
                var (exitCode, output) = RunScriptRaw(mode, "0");
                Assert.NotEqual(0, exitCode);
                Assert.Contains("another pack-local.sh is running", output);
            }
        }
        finally
        {
            holder.Kill(entireProcessTree: true);
            holder.WaitForExit();
            holder.Dispose();
        }

        Assert.False(File.Exists(Path.Combine(workFolder, "out", "last-local-number.txt")));
    }

    /// <summary>
    /// When the program holding the lock is killed, the system releases the lock by itself: the next
    /// command goes on at once, with no takeover step.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-083 LockOfAKilledRunDoesNotBlock")]
    public void LockOfAKilledRunDoesNotBlock()
    {
        PrepareFixture();
        var holder = HoldSystemLock();
        holder.Kill(entireProcessTree: true);
        holder.WaitForExit();
        holder.Dispose();

        var (exitCode, output) = RunScriptRaw("--version-only", "0");

        Assert.True(exitCode == 0, output);
        Assert.StartsWith("1.4.3-local.", VersionLine(output));
    }

    /// <summary>
    /// With an abandoned lock of the old kind lying in the folder (a <c>.pack-local.lock</c> folder naming
    /// a process that no longer exists), eight commands started at the same moment still get eight
    /// different numbers, and the old folder is left as it was: nothing takes it over or removes it.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-083 AbandonedOldLockStillGivesDifferentVersions")]
    public void AbandonedOldLockStillGivesDifferentVersions()
    {
        PrepareFixture();
        var oldLock = Path.Combine(workFolder, "out", ".pack-local.lock");
        Directory.CreateDirectory(oldLock);
        File.WriteAllText(Path.Combine(oldLock, "pid"), "999999");

        var runs = Enumerable.Range(0, 8).Select(_ => Task.Run(() => RunScriptRaw("--version-only", null))).ToArray();
        Task.WaitAll(runs);

        foreach (var run in runs)
        {
            Assert.True(run.Result.ExitCode == 0, "a run failed:\n" + run.Result.Output);
        }

        Assert.Equal(8, runs.Select(run => VersionLine(run.Result.Output)).Distinct().Count());
        Assert.True(File.Exists(Path.Combine(oldLock, "pid")), "the old lock folder was taken over or removed");
    }

    /// <summary>
    /// Holds the lock the way <c>pack-local.sh</c> takes it: <c>lockf</c> where it is (macOS), otherwise
    /// python3 with <c>fcntl.flock</c> (Linux, and any run that names a missing <c>TECHIERAG_LOCAL_LOCKF</c>).
    /// Returns once the lock is held, signalled by a file the holder writes after taking it.
    /// </summary>
    private Process HoldSystemLock()
    {
        var lockFile = Path.Combine(workFolder, "out", ".pack-local.lockfile");
        var ready = Path.Combine(workFolder, "holder-ready");
        var lockf = Environment.GetEnvironmentVariable("TECHIERAG_LOCAL_LOCKF") ?? "/usr/bin/lockf";
        var start = File.Exists(lockf)
            ? new ProcessStartInfo(lockf) { ArgumentList = { "-k", lockFile, "sh", "-c", $"echo held > '{ready}'; sleep 60" } }
            : new ProcessStartInfo("python3")
            {
                ArgumentList =
                {
                    "-c",
                    "import fcntl, sys, time\nh = open(sys.argv[1], 'a')\nfcntl.flock(h, fcntl.LOCK_EX)\nopen(sys.argv[2], 'w').write('held')\ntime.sleep(60)",
                    lockFile,
                    ready
                }
            };
        start.UseShellExecute = false;
        var process = Process.Start(start)!;
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (!File.Exists(ready) && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(50);
        }

        Assert.True(File.Exists(ready), "the lock holder did not take the lock");
        return process;
    }

    private static string VersionLine(string output) =>
        output.Split('\n').Select(line => line.Trim()).LastOrDefault(line => line.Contains("-local.") && !line.Contains(' ')) ?? "";

    private void PrepareFixture()
    {
        var flat = Path.Combine(workFolder, "flat");
        Directory.CreateDirectory(Path.Combine(flat, "techierag"));
        File.WriteAllText(Path.Combine(flat, "techierag", "index.json"), """{"versions":["1.2.0","1.4.2"]}""");
        Directory.CreateDirectory(Path.Combine(workFolder, "out"));
    }

    private (int ExitCode, string Output) RunScriptRaw(string mode, string? wait)
    {
        var environment = new Dictionary<string, string>
        {
            ["TECHIERAG_LOCAL_OUT"] = Path.Combine(workFolder, "out"),
            ["TECHIERAG_LOCAL_STORE"] = Path.Combine(workFolder, "store"),
            ["NUGET_FLAT_BASE"] = Path.Combine(workFolder, "flat")
        };
        if (wait is not null) environment["TECHIERAG_LOCAL_WAIT"] = wait;
        return Run("bash", $"\"{Path.Combine(RepoRoot(), "pack-local.sh")}\" {mode}", RepoRoot(), environment);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        try
        {
            if (Directory.Exists(workFolder)) Directory.Delete(workFolder, recursive: true);
        }
        catch (IOException)
        {
            // A lingering build handle only delays removing a working folder; it is not a test result.
        }
    }

    private static readonly string[] HelpPages =
    [
        ".techierag/TechieRag-AI-Reference.md",
        ".claude/commands/techierag.md",
        ".opencode/command/techierag.md",
        ".codex/agents/techierag.toml"
    ];

    private string BuildFakeApp(string version)
    {
        var packageBuild = Path.Combine(workFolder, "store", "techierag", version, "build");
        CopyFolder(Path.Combine(RepoRoot(), "src", "TechieRag", "build"), packageBuild);
        var app = Path.Combine(workFolder, "app");
        Directory.CreateDirectory(app);
        File.WriteAllText(Path.Combine(app, ".git"), "gitdir: none");
        var project = Path.Combine(app, "App.proj");
        File.WriteAllText(project, $"""
            <Project>
              <Import Project="{Path.Combine(packageBuild, "TechieRag.targets")}" />
              <Target Name="Build" />
            </Project>
            """);

        var (exitCode, text) = Run(DotnetHost(), $"msbuild \"{project}\" -t:Build -nologo -nodeReuse:false", app, new Dictionary<string, string>());
        Assert.True(exitCode == 0, "the fake app build failed:\n" + text);
        return app;
    }

    private string RunScript(string mode)
    {
        var flat = Path.Combine(workFolder, "flat");
        Directory.CreateDirectory(Path.Combine(flat, "techierag"));
        File.WriteAllText(Path.Combine(flat, "techierag", "index.json"), """{"versions":["1.2.0","1.4.2"]}""");
        var environment = new Dictionary<string, string>
        {
            ["TECHIERAG_LOCAL_OUT"] = Path.Combine(workFolder, "out"),
            ["TECHIERAG_LOCAL_STORE"] = Path.Combine(workFolder, "store"),
            ["NUGET_FLAT_BASE"] = flat
        };

        var (exitCode, text) = Run("bash", $"\"{Path.Combine(RepoRoot(), "pack-local.sh")}\" {mode}", RepoRoot(), environment);
        Assert.True(exitCode == 0, $"pack-local.sh {mode} failed (exit {exitCode}):\n{text}");
        return text;
    }

    private static void CopyFolder(string source, string target)
    {
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination, overwrite: true);
        }
    }

    private static string DotnetHost()
    {
        var root = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));
        var host = Path.Combine(root, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
        return File.Exists(host) ? host : "dotnet";
    }

    private static (int ExitCode, string Output) Run(string program, string arguments, string folder, IDictionary<string, string> environment)
    {
        var start = new ProcessStartInfo(program, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = folder
        };

        foreach (var variable in new[] { "MSBuildExtensionsPath", "MSBUILD_EXE_PATH", "MSBuildSDKsPath", "MSBuildLoadMicrosoftTargetsReadOnly" })
        {
            start.Environment.Remove(variable);
        }

        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        start.Environment["DOTNET_NOLOGO"] = "1";
        foreach (var (name, value) in environment)
        {
            start.Environment[name] = value;
        }

        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromMinutes(3)))
        {
            process.Kill(entireProcessTree: true);
            return (-1, "Timed out after 3 minutes.\n" + stdout.Result + stderr.Result);
        }

        return (process.ExitCode, stdout.Result + stderr.Result);
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "TechieRag.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("Repository root (TechieRag.slnx) not found above the test output.");
    }
}
