using System.Diagnostics;
using System.Text.Json;
using TechieRag.Tests;
using Xunit;

namespace TechieRag.Terminals.Tests;

/// <summary>Runs only when the test setting <see cref="FeedKey"/> names the project-local feed folder (or is 1 for
/// nupkg/terminals) on a Mac with the maccatalyst workload: it builds and starts a Mac Catalyst app.</summary>
public sealed class CatalystProofFactAttribute : FactAttribute
{
    /// <summary>Test setting naming the feed folder, or 1 for nupkg/terminals.</summary>
    public const string FeedKey = "Live:TechieRagTerminalCatalystProof";

    /// <summary>Skips unless asked for, on a Mac.</summary>
    public CatalystProofFactAttribute()
    {
        if (!OperatingSystem.IsMacOS() || string.IsNullOrEmpty(TestSettings.Get(FeedKey)))
        {
            Skip = $"Set {FeedKey} (the feed folder, or 1 for nupkg/terminals) in tests/verify/testsettings.Local.json, on a Mac with the maccatalyst workload.";
        }
    }
}

/// <summary>
/// REQ-FN-081 / BRD-302 and REQ-FN-074 / BRD-293: the locally packed package proven inside a clean Mac Catalyst app.
/// The proof app (samples/TechieRag.TerminalProof.Catalyst) is restored with the project-local feed as its ONLY source
/// into an empty package folder, built, and started; inside its own Catalyst process it runs the twelve checks with the
/// deterministic test program and the tools through a fake caller, then writes its evidence. The evidence is kept at
/// tests/.artifacts/terminals-catalyst-proof/evidence/catalyst-proof.json.
/// </summary>
public sealed class CatalystProofTests
{
    private static readonly string[] Checks =
    {
        "controllingTerminal", "knownExitCode", "promptWithoutNewlineAndAnswer", "liveOutput", "fullScreenRedraw", "resize",
        "interrupt", "closeWithChildRunning", "twoSessionsAtOnce", "deniedAcrossAccounts", "secretFiltering", "ownerTakesOver",
    };

    /// <summary>Test setting: how many times the interrupt check is repeated on a busy machine (e.g. 20).</summary>
    public const string RepeatKey = "Live:TechieRagTerminalCatalystRepeat";

    private static readonly Lazy<ProofRun> Proof = new(() => RunProof("catalyst-proof.json", busy: false), LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Inside the Catalyst process, the program's own terminal is the pseudoterminal (/dev/tty opens in it), and a
    /// prompt without a newline is read and answered: launch, output and input proven in Mac Catalyst, not a console.</summary>
    [CatalystProofFact(DisplayName = "REQ-FN-074 CatalystAppDrivesInteractiveProgram")]
    public void CatalystAppDrivesInteractiveProgram()
    {
        var top = Proof.Value.Report();
        Assert.True(top.GetProperty("isMacCatalyst").GetBoolean());
        Assert.True(top.GetProperty("checks").GetProperty("controllingTerminal").GetProperty("pass").GetBoolean(), Failure(top, "controllingTerminal"));
        Assert.Contains("devtty=ok", top.GetProperty("checks").GetProperty("controllingTerminal").GetProperty("lines").GetString(), StringComparison.Ordinal);
        Assert.True(top.GetProperty("checks").GetProperty("promptWithoutNewlineAndAnswer").GetProperty("pass").GetBoolean(), Failure(top, "promptWithoutNewlineAndAnswer"));
    }

    /// <summary>The proof app, built from the feed alone, passes every check inside Mac Catalyst and leaves no process.</summary>
    [CatalystProofFact(DisplayName = "REQ-FN-081 PackedPackagePassesInsideMacCatalyst")]
    public void PackedPackagePassesInsideMacCatalyst()
    {
        var run = Proof.Value;
        var top = run.Report();
        Assert.True(top.GetProperty("isMacCatalyst").GetBoolean());
        Assert.Equal(run.Version, top.GetProperty("packageVersion").GetString()!.Split('+')[0]);
        foreach (var check in Checks)
        {
            Assert.True(top.GetProperty("checks").GetProperty(check).GetProperty("pass").GetBoolean(), Failure(top, check));
        }

        Assert.Empty(top.GetProperty("leftoverProcesses").EnumerateArray());
        Assert.True(top.GetProperty("allPassed").GetBoolean());
        Assert.Equal(0, run.ExitCode);
    }

    /// <summary>The interrupt check, repeated inside the Catalyst app (20 times by default) while this test keeps every
    /// processor busy with spinning threads of its own, which end with it. Every repeat must pass on the lines read from
    /// the cursor taken before the interrupt; the evidence also counts the repeats where the earlier check, the wait's
    /// own lines, would have failed.</summary>
    [CatalystProofFact(DisplayName = "REQ-FN-081 InterruptCheckHoldsUnderLoad")]
    public void InterruptCheckHoldsUnderLoad()
    {
        var count = int.TryParse(TestSettings.Get(RepeatKey), out var n) && n > 0 ? n : 20;
        var run = RunProof("catalyst-repeat.json", busy: true, ("TERMINAL_PROOF_REPEAT", $"interrupt:{count}"));
        var top = run.Report();
        var checks = top.GetProperty("checks").EnumerateObject().ToList();
        Assert.Equal(count, checks.Count);
        foreach (var check in checks)
        {
            Assert.True(check.Value.GetProperty("pass").GetBoolean(), Failure(top, check.Name));
        }

        Assert.Empty(top.GetProperty("leftoverProcesses").EnumerateArray());
        Assert.Equal(0, run.ExitCode);
    }

    private static string Failure(JsonElement top, string check) =>
        check + ": " + (top.GetProperty("checks").GetProperty(check).TryGetProperty("failure", out var f) ? f.GetString() : string.Empty);

    private static ProofRun RunProof(string evidenceName, bool busy, params (string Name, string Value)[] extra)
    {
        var root = Root();
        var setting = TestSettings.Get(CatalystProofFactAttribute.FeedKey)!;
        var feed = setting == "1" ? Path.Combine(root, "nupkg", "terminals") : Path.GetFullPath(setting);
        var version = Directory.GetFiles(feed, "TechieRag.Terminals.*.nupkg").Select(Path.GetFileNameWithoutExtension).Single()!["TechieRag.Terminals.".Length..];
        var area = Path.Combine(root, "tests", ".artifacts", "terminals-catalyst-proof");
        var work = Path.Combine(area, "run-" + Guid.NewGuid().ToString("N")[..8]);
        var evidence = Path.Combine(area, "evidence");
        Directory.CreateDirectory(work);
        Directory.CreateDirectory(evidence);
        try
        {
            var project = Path.Combine(root, "samples", "TechieRag.TerminalProof.Catalyst", "TechieRag.TerminalProof.Catalyst.csproj");
            var build = Run(root, "dotnet",
                $"build \"{project}\" -c Debug -p:ValidateXcodeVersion=false -p:TechieRagPackageVersion={version} -p:TechieRagPackageSource=\"{feed}\" " +
                $"-p:RestoreSources=\"{feed}\" -p:RestorePackagesPath=\"{Path.Combine(work, "packages")}\" --artifacts-path \"{Path.Combine(work, "build")}\"");
            Assert.True(build.ExitCode == 0, build.Output);
            Assert.True(Directory.Exists(Path.Combine(work, "packages", "techierag.terminals", version)), "the package came from the feed");
            var app = Directory.GetDirectories(Path.Combine(work, "build", "bin"), "*.app", SearchOption.AllDirectories).Single();
            var output = Path.Combine(evidence, evidenceName);
            File.Delete(output);
            using var load = busy ? new CpuLoad() : null;
            var run = Run(root, Path.Combine(app, "Contents", "MacOS", "TechieRag.TerminalProof.Catalyst"), string.Empty,
                new[] { ("TERMINAL_PROOF_OUT", output), ("TERMINAL_PROOF_CODEX_PROFILE", Path.Combine(work, "codex-profile")) }.Concat(extra).ToArray());
            File.WriteAllText(Path.Combine(evidence, Path.ChangeExtension(evidenceName, ".log")), run.Output);
            Assert.True(File.Exists(output), run.Output);
            return new ProofRun(version, output, run.ExitCode);
        }
        finally
        {
            for (var attempt = 1; Directory.Exists(work) && attempt <= 5; attempt++)
            {
                try
                {
                    Directory.Delete(work, recursive: true);
                }
                catch (IOException)
                {
                    Thread.Sleep(TimeSpan.FromSeconds(2));
                }
            }
        }
    }

    private static string Root()
    {
        var folder = new DirectoryInfo(Path.GetFullPath(AppContext.BaseDirectory));
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "TechieRag.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }

    private static (int ExitCode, string Output) Run(string directory, string program, string arguments, params (string Name, string Value)[] extra)
    {
        var start = new ProcessStartInfo(program, arguments) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, WorkingDirectory = directory };
        foreach (var variable in new[] { "MSBuildExtensionsPath", "MSBUILD_EXE_PATH", "MSBuildSDKsPath", "MSBuildLoadMicrosoftTargetsReadOnly" })
        {
            start.Environment.Remove(variable);
        }

        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        start.Environment["DOTNET_NOLOGO"] = "1";
        foreach (var (name, value) in extra)
        {
            start.Environment[name] = value;
        }

        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromMinutes(10)))
        {
            process.Kill(entireProcessTree: true);
            return (-1, "Timed out after 10 minutes.\n" + stdout.Result + stderr.Result);
        }

        return (process.ExitCode, stdout.Result + stderr.Result);
    }

    /// <summary>Two spinning threads per processor, owned by this test and stopped when it is disposed.</summary>
    private sealed class CpuLoad : IDisposable
    {
        private readonly List<Thread> threads = new();
        private volatile bool stop;

        public CpuLoad()
        {
            for (var i = 0; i < Environment.ProcessorCount * 2; i++)
            {
                var thread = new Thread(Spin) { IsBackground = true, Name = "proof-load-" + i };
                thread.Start();
                threads.Add(thread);
            }
        }

        public void Dispose()
        {
            stop = true;
            foreach (var thread in threads)
            {
                thread.Join();
            }
        }

        private void Spin()
        {
            var value = 1.0;
            while (!stop)
            {
                value = Math.Sqrt(value + 1.0);
            }
        }
    }

    private sealed record ProofRun(string Version, string EvidencePath, int ExitCode)
    {
        public JsonElement Report() => JsonDocument.Parse(File.ReadAllText(EvidencePath)).RootElement.Clone();
    }
}
