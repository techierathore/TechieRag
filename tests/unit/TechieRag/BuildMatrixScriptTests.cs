using System.Text.RegularExpressions;
using Xunit;

namespace TechieRag.Tests.Unit;

/// <summary>
/// REQ-FN-055, repair job 1 (owner fault 3 of 26 Dec 2026): <c>build-matrix.sh</c>, the replacement for
/// the stopped <c>tests/.artifacts/fn055/matrix.sh</c>, deletes nothing and gives every variant a fresh
/// output folder of its own under <c>tests/.artifacts</c>. A stand-in <c>dotnet</c> first on <c>PATH</c>
/// logs its arguments and lays down the app folder a real build would; nothing is compiled.
/// </summary>
/// <remarks>
/// The failure this guards was measured on 26 Dec 2026 (01:46-01:52): the old script removed
/// <c>samples/TechieRag.Probe/bin</c> and <c>obj</c> before every build and built back into them
/// (<c>tests/.artifacts/fn055/*.log</c>; stop proof in <c>tests/.artifacts/repair-1226/fault3-*</c>).
/// </remarks>
public sealed class BuildMatrixScriptTests
{
    private const string Script = "samples/TechieRag.Probe/scripts/build-matrix.sh";

    /// <summary>
    /// Three variants get three distinct, fresh <c>--artifacts-path</c> folders strictly inside the out
    /// folder under <c>tests/.artifacts</c>; no argument names the probe's own bin or obj; each prints PASS.
    /// </summary>
    [BashFact(DisplayName = "REQ-FN-055 BuildMatrixGivesEachVariantAFreshFolder")]
    public void BuildMatrixGivesEachVariantAFreshFolder()
    {
        var harness = NewHarness(exitCode: 0);
        var outDir = Path.Combine(harness.Root, "out");

        var (exitCode, output) = harness.Run(Script, [outDir, "catDbg", "iosDbg", "android"], Environment(harness));

        Assert.True(exitCode == 0, output);
        var calls = DotnetCalls(harness);
        Assert.Equal(3, calls.Count);
        var paths = calls.Select(call => Regex.Match(call, @"--artifacts-path (\S+)").Groups[1].Value).ToList();
        Assert.Equal(["catDbg", "iosDbg", "android"], paths.Select(Path.GetFileName));
        Assert.Equal(3, paths.Distinct().Count());
        var artifacts = Path.Combine(LibraryRepoFiles.Root(), "tests", ".artifacts") + Path.DirectorySeparatorChar;
        Assert.All(paths, path => Assert.StartsWith(artifacts, path, StringComparison.Ordinal));
        Assert.All(calls, call =>
        {
            Assert.DoesNotContain("TechieRag.Probe/bin", call, StringComparison.Ordinal);
            Assert.DoesNotContain("TechieRag.Probe/obj", call, StringComparison.Ordinal);
        });
        Assert.Equal(3, Regex.Matches(output, @"^(catDbg|iosDbg|android) PASS ", RegexOptions.Multiline).Count);
    }

    /// <summary>A variant folder that already exists is refused (exit 2) before any build, and its contents stay.</summary>
    [BashFact(DisplayName = "REQ-FN-055 BuildMatrixRefusesExistingVariantFolder")]
    public void BuildMatrixRefusesExistingVariantFolder()
    {
        var harness = NewHarness(exitCode: 0);
        var outDir = Path.Combine(harness.Root, "out");
        Directory.CreateDirectory(Path.Combine(outDir, "catDbg"));
        File.WriteAllText(Path.Combine(outDir, "catDbg", "keep.txt"), "earlier build");

        var (exitCode, output) = harness.Run(Script, [outDir, "catDbg"], Environment(harness));

        Assert.Equal(2, exitCode);
        Assert.Contains("already exists", output, StringComparison.Ordinal);
        Assert.Empty(DotnetCalls(harness));
        Assert.Equal("earlier build", File.ReadAllText(Path.Combine(outDir, "catDbg", "keep.txt")));
    }

    /// <summary>
    /// Out folders that escape <c>tests/.artifacts</c> (through <c>..</c>, or <c>tests/.artifacts</c>
    /// itself) or pass through a symbolic link are refused (exit 2) before any build or folder is made.
    /// </summary>
    [BashFact(DisplayName = "REQ-FN-055 BuildMatrixRefusesEscapingOrLinkedOut")]
    public void BuildMatrixRefusesEscapingOrLinkedOut()
    {
        var harness = NewHarness(exitCode: 0);
        var real = Path.Combine(harness.Root, "real");
        Directory.CreateDirectory(real);
        var link = Path.Combine(harness.Root, "link");
        Directory.CreateSymbolicLink(link, real);
        var escaping = Path.Combine(harness.Root, "..", "..", "..", "escaped-matrix");

        foreach (var outDir in new[] { escaping, Path.Combine(LibraryRepoFiles.Root(), "tests", ".artifacts"), Path.Combine(link, "out") })
        {
            var (exitCode, output) = harness.Run(Script, [outDir, "catDbg"], Environment(harness));
            Assert.True(exitCode == 2, output);
            Assert.Contains("REFUSED", output, StringComparison.Ordinal);
        }

        Assert.Empty(DotnetCalls(harness));
        Assert.False(Directory.Exists(Path.GetFullPath(escaping)));
        Assert.Empty(Directory.EnumerateFileSystemEntries(real));
    }

    /// <summary>A failing build prints a FAIL line for its variant and the script exits 1; the next variant still builds.</summary>
    [BashFact(DisplayName = "REQ-FN-055 BuildMatrixReportsFailedBuild")]
    public void BuildMatrixReportsFailedBuild()
    {
        var harness = NewHarness(exitCode: 1);

        var (exitCode, output) = harness.Run(Script, [Path.Combine(harness.Root, "out"), "catDbg", "android"], Environment(harness));

        Assert.Equal(1, exitCode);
        Assert.Matches(new Regex("^catDbg FAIL ", RegexOptions.Multiline), output);
        Assert.Matches(new Regex("^android FAIL ", RegexOptions.Multiline), output);
        Assert.Equal(2, DotnetCalls(harness).Count);
    }

    /// <summary>The script deletes nothing: no <c>rm</c> command anywhere in it.</summary>
    [Fact(DisplayName = "REQ-FN-055 BuildMatrixDeletesNothing")]
    public void BuildMatrixDeletesNothing()
    {
        var script = LibraryRepoFiles.Read(Script);
        Assert.DoesNotMatch(new Regex(@"(^|[\s;&|(])rm(\s|$)", RegexOptions.Multiline), script);
        Assert.Contains("--artifacts-path \"$dir\"", script, StringComparison.Ordinal);
    }

    private static ScriptHarness NewHarness(int exitCode)
    {
        var harness = ScriptHarness.Create("matrix");
        harness.AddCommand("dotnet", $$"""
            echo "$*" >> "$DOTNET_LOG"
            prev=""
            for a in "$@"; do
              if [[ "$prev" == "--artifacts-path" ]]; then
                mkdir -p "$a/bin/TechieRag.Probe/debug/TechieRag.Probe.app"
                touch "$a/bin/TechieRag.Probe/debug/com.techierathore.techierag.probe-Signed.apk"
              fi
              prev="$a"
            done
            exit {{exitCode}}
            """);
        return harness;
    }

    private static Dictionary<string, string?> Environment(ScriptHarness harness) =>
        new() { ["DOTNET_LOG"] = Path.Combine(harness.Root, "dotnet.log") };

    private static List<string> DotnetCalls(ScriptHarness harness)
    {
        var path = Path.Combine(harness.Root, "dotnet.log");
        return File.Exists(path) ? File.ReadAllLines(path).ToList() : [];
    }
}
