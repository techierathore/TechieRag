using System.Text.RegularExpressions;
using Xunit;

namespace TechieRag.Tests.Unit;

/// <summary>
/// REQ-FN-005, owner fault of 30 Dec 2026: when a test fails in a publish workflow, the run page names it as an
/// error annotation, which can be read without signing in; the log itself cannot. Run 52748593993 failed in
/// "Run tests" and its page said only "Process completed with exit code 1".
/// </summary>
public sealed class FailedTestAnnotationTests
{
    private const string Script = ".github/workflows/scripts/annotate-failed-tests.sh";
    private const string InternalWorkflow = ".github/workflows/publish-github-packages.yml";
    private const string PublicWorkflow = ".github/workflows/publish-nuget.yml";

    /// <summary>
    /// A <c>dotnet test</c> log holding two failed tests, one a theory case with a percent sign and brackets in its
    /// name: one annotation each, with the name whole and its first message line, and nothing for a passed or
    /// skipped test or for a passing test whose name says "Failed".
    /// </summary>
    [BashFact(DisplayName = "REQ-FN-005 FailedTestsAreNamedAsAnnotations")]
    public void FailedTestsAreNamedAsAnnotations()
    {
        var lines = Annotations("""
              Passed REQ-FN-056 LaunchFolderRefusesMissing [1 ms]
            [xUnit.net 00:00:16.33]     REQ-FN-056 LaunchFolderRefusesReuse [FAIL]
              Failed REQ-FN-056 LaunchFolderRefusesReuse [< 1 ms]
              Error Message:
               Assert.Contains() Failure: Sub-string not found
            String:    "shared: /home/runner"
              Stack Trace:
                 at TechieRag.Tests.Unit.ProbeLaunchFolderTests.LaunchFolderRefusesReuse()
              Passed Failed requests are counted [2 ms]
              Skipped REQ-RAG-152 PostgresRoundTrips [1 ms]
              Failed REQ-RAG-001 Rounds(share: "50%", of: [1, 2]) [1 m 2 s]
              Error Message:
               Expected: 1
            Total tests: 5
                 Failed: 2
            """);

        Assert.Equal(
        [
            "::error title=Failed test::REQ-FN-056 LaunchFolderRefusesReuse: Assert.Contains() Failure: Sub-string not found",
            "::error title=Failed test::REQ-RAG-001 Rounds(share: \"50%25\", of: [1, 2]): Expected: 1"
        ], lines);
    }

    /// <summary>
    /// GitHub shows at most ten error annotations of one step, so with more failed tests the tenth names all the
    /// rest: no name is lost.
    /// </summary>
    [BashFact(DisplayName = "REQ-FN-005 ManyFailedTestsAreAllNamed")]
    public void ManyFailedTestsAreAllNamed()
    {
        var log = string.Join('\n', Enumerable.Range(1, 14).Select(number => $"  Failed REQ-X Case{number:00} [1 ms]\n  Error Message:\n   broke {number}"));

        var lines = Annotations(log);

        Assert.Equal(10, lines.Count);
        Assert.Equal("::error title=5 more failed tests::REQ-X Case10; REQ-X Case11; REQ-X Case12; REQ-X Case13; REQ-X Case14", lines[^1]);
        Assert.All(Enumerable.Range(1, 14), number => Assert.Contains(lines, line => line.Contains($"REQ-X Case{number:00}", StringComparison.Ordinal)));
    }

    /// <summary>
    /// A test step that fails without a failed test (the test host died, the assembly is missing) says so with the
    /// log's last lines, and a log that was never written says that; neither fails the script.
    /// </summary>
    [BashFact(DisplayName = "REQ-FN-005 RunWithoutAFailedTestSaysSo")]
    public void RunWithoutAFailedTestSaysSo()
    {
        var crashed = Assert.Single(Annotations("  Passed REQ-X One [1 ms]\nThe active test run was aborted. Reason: Test host process crashed\n"));
        Assert.StartsWith("::error title=Tests stopped without naming a failed test::", crashed, StringComparison.Ordinal);
        Assert.Contains("Test host process crashed", crashed, StringComparison.Ordinal);

        var missing = Assert.Single(Annotations(null));
        Assert.StartsWith("::error title=Tests stopped without naming a failed test::", missing, StringComparison.Ordinal);
    }

    /// <summary>
    /// Every <c>dotnet test</c> step of both publish workflows keeps its output in a log, stays a failing step
    /// (<c>shell: bash</c> turns pipefail on, so <c>tee</c> cannot hide the exit code), and is followed by the step
    /// that names the failed tests from that log when, and only when, the tests failed.
    /// </summary>
    /// <param name="path">The workflow.</param>
    [Theory(DisplayName = "REQ-FN-005 EveryTestStepNamesItsFailedTests")]
    [InlineData(InternalWorkflow)]
    [InlineData(PublicWorkflow)]
    public void EveryTestStepNamesItsFailedTests(string path)
    {
        var steps = Regex.Split(LibraryRepoFiles.Read(path), @"(?m)^      - (?=name:|uses:)");
        var tests = Enumerable.Range(0, steps.Length).Where(index => Regex.IsMatch(steps[index], @"(?m)^\s*(run: )?dotnet test ")).ToList();

        Assert.Equal(2, tests.Count);
        foreach (var index in tests)
        {
            Assert.Matches(new Regex(@"(?m)^        id: tests$"), steps[index]);
            Assert.Matches(new Regex(@"(?m)^        shell: bash$"), steps[index]);
            Assert.Matches(new Regex(@"dotnet test .* --verbosity normal 2>&1 \| tee ""\$RUNNER_TEMP/tests\.log"""), steps[index]);
            Assert.DoesNotContain("continue-on-error", steps[index], StringComparison.Ordinal);
            Assert.Contains("if: failure() && steps.tests.outcome == 'failure'", steps[index + 1], StringComparison.Ordinal);
            Assert.Contains($"run: bash {Script} \"$RUNNER_TEMP/tests.log\"", steps[index + 1], StringComparison.Ordinal);
        }
    }

    /// <summary>Runs the script on a log (null: no file) and returns its output lines; it must exit 0.</summary>
    private static List<string> Annotations(string? log)
    {
        var harness = ScriptHarness.Create("annotate");
        var file = Path.Combine(harness.Root, "tests.log");
        if (log is not null)
        {
            File.WriteAllText(file, log.Replace("\r\n", "\n", StringComparison.Ordinal) + "\n");
        }

        var (exitCode, output) = harness.Run(Script, [file], new Dictionary<string, string?>());
        Assert.True(exitCode == 0, output);
        return [.. output.Split('\n', StringSplitOptions.RemoveEmptyEntries)];
    }
}
