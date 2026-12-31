using Xunit;

namespace TechieRag.Tests.Unit;

/// <summary>
/// REQ-RAG-152 / BRD-210, owner fault of 30 Dec 2026: the Live PostgreSQL run says which test failed on its page,
/// by name only, and a failed, skipped or empty run is red. Run 52772674280 ended with "Process completed
/// with exit code 1" and nothing else. The steps' own commands run here, with a stand-in for <c>dotnet</c>.
/// </summary>
public sealed class LivePostgresWorkflowTests
{
    private const string Workflow = ".github/workflows/live-postgres.yml";
    private const string TestStep = "Run the live PostgreSQL tests";
    private const string CheckStep = "Fail on any skipped live test";
    private const string Annotate = ".github/workflows/scripts/annotate-failed-tests.sh";

    /// <summary>
    /// The test step writes its output to a log through <c>tee</c> under <c>shell: bash</c>, and the next step names
    /// the failed tests from that log when the tests failed.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-152 LiveRunNamesItsFailedTests")]
    public void LiveRunNamesItsFailedTests()
    {
        var steps = WorkflowFile.Steps(Workflow);
        var index = Array.FindIndex(steps, step => step.StartsWith($"name: {TestStep}\n", StringComparison.Ordinal));

        Assert.Contains("\n        id: tests\n", steps[index], StringComparison.Ordinal);
        Assert.Contains("\n        shell: bash\n", steps[index], StringComparison.Ordinal);
        Assert.Contains("--verbosity normal 2>&1 | tee \"$RUNNER_TEMP/tests.log\"", steps[index], StringComparison.Ordinal);
        Assert.DoesNotContain("continue-on-error", LibraryRepoFiles.Read(Workflow), StringComparison.Ordinal);
        Assert.Contains("if: failure() && steps.tests.outcome == 'failure'", steps[index + 1], StringComparison.Ordinal);
        Assert.Contains($"run: bash {Annotate} \"$RUNNER_TEMP/tests.log\"", steps[index + 1], StringComparison.Ordinal);
    }

    /// <summary>A failed <c>dotnet test</c> fails the step although <c>tee</c> succeeds, and its output is in the log.</summary>
    [BashFact(DisplayName = "REQ-RAG-152 FailedLiveTestFailsTheStepThroughTee")]
    public void FailedLiveTestFailsTheStepThroughTee()
    {
        foreach (var expected in new[] { 1, 0 })
        {
            var harness = ScriptHarness.Create("live-step");
            harness.AddCommand("dotnet", $"echo \"  Failed REQ-X One [1 ms]\"\nexit {expected}\n");
            var script = WorkflowFile.WriteRunScript(Workflow, TestStep, harness);

            var (exitCode, output) = harness.Run(script, [], new Dictionary<string, string?> { ["RUNNER_TEMP"] = harness.Root });

            Assert.True(exitCode == expected, output);
            Assert.Contains("Failed REQ-X One", File.ReadAllText(Path.Combine(harness.Root, "tests.log")), StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// The check after the tests passes only when tests ran and none was skipped: a skipped test, a result file without
    /// a test, and no result file at all each fail it with a reason on the run page.
    /// </summary>
    /// <param name="outcomes">The outcomes in the result file; null for no file.</param>
    /// <param name="passes">Whether the check passes.</param>
    [BashTheory(DisplayName = "REQ-RAG-152 SkippedOrEmptyLiveRunFails")]
    [InlineData("Passed Passed", true)]
    [InlineData("Passed NotExecuted", false)]
    [InlineData("NotExecuted", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void SkippedOrEmptyLiveRunFails(string? outcomes, bool passes)
    {
        var harness = ScriptHarness.Create("live-check");
        var results = Directory.CreateDirectory(Path.Combine(harness.Root, "live-postgres-results")).FullName;
        if (outcomes is not null)
        {
            var rows = outcomes.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(outcome => $"<UnitTestResult testName=\"t\" outcome=\"{outcome}\" />");
            File.WriteAllText(Path.Combine(results, "live-postgres.trx"), $"<TestRun><Results>{string.Concat(rows)}</Results><ResultSummary outcome=\"Completed\" /></TestRun>");
        }

        var (exitCode, output) = harness.Run(WorkflowFile.WriteRunScript(Workflow, CheckStep, harness), [], new Dictionary<string, string?>());

        Assert.True((exitCode == 0) == passes, output);
        Assert.Equal(!passes, output.Contains("::error", StringComparison.Ordinal));
    }

    /// <summary>The server is stopped and the result file uploaded whatever happened before, in that order.</summary>
    [Fact(DisplayName = "REQ-RAG-152 LiveServerIsStoppedAndResultsSaved")]
    public void LiveServerIsStoppedAndResultsSaved()
    {
        var steps = WorkflowFile.Steps(Workflow);
        var stop = Array.FindIndex(steps, step => step.Contains("livetests/stop-postgres.sh", StringComparison.Ordinal));
        var save = Array.FindIndex(steps, step => step.StartsWith("uses: actions/upload-artifact", StringComparison.Ordinal));

        Assert.True(stop > 0 && save > stop);
        Assert.Contains("\n        if: always()\n", steps[stop], StringComparison.Ordinal);
        Assert.Contains("\n        if: always()\n", steps[save], StringComparison.Ordinal);
        Assert.Contains("path: live-postgres-results", steps[save], StringComparison.Ordinal);
    }

    /// <summary>
    /// The run page gets the failed tests' names and nothing else, so no connection detail can reach it however it is
    /// written: quoted, in capitals, as an address or in the server's own words.
    /// </summary>
    [BashFact(DisplayName = "REQ-RAG-152 ConnectionDetailsStayOffTheRunPage")]
    public void ConnectionDetailsStayOffTheRunPage()
    {
        string[] messages =
        [
            "Not found in \"Host=dbhost.example;Port=5551;Database=tft_techierag_x;Username=techierag;Password=s3cret\"",
            "HOST=dbhost.example;PASSWORD=s3cret",
            "Password=\"s3cret;more\";Host='dbhost.example'",
            "PGPASSWORD: s3cret",
            "Npgsql.NpgsqlException : Failed to connect to 127.0.0.1:5551",
            "28P01: password authentication failed for user \"techierag\""
        ];
        var harness = ScriptHarness.Create("live-private");
        var log = Path.Combine(harness.Root, "tests.log");
        File.WriteAllText(log, string.Concat(messages.Select((message, index) =>
            $"  Failed REQ-X Case{index} [1 ms]\n  Error Message:\n   {message}\n  Standard Output Messages:\n {message}\n")));

        var (exitCode, output) = harness.Run(Annotate, [log], new Dictionary<string, string?>());

        Assert.Equal(0, exitCode);
        Assert.Equal(messages.Select((_, index) => $"::error title=Failed test::REQ-X Case{index}"), output.Split('\n', StringSplitOptions.RemoveEmptyEntries));
    }
}
