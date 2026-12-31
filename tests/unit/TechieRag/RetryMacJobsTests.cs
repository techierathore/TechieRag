using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace TechieRag.Tests.Unit;

/// <summary>
/// REQ-FN-072 / REQ-FN-057, owner fault of 30 Dec 2026: a pull request's run is started again too when GitHub gave one
/// of its jobs no Mac (check run 163341181627 was cancelled after 15 minutes without a runner). Runs the commands of
/// <c>retry-mac-jobs.yml</c> with stand-ins for <c>gh</c> and <c>sleep</c>.
/// </summary>
public sealed class RetryMacJobsTests
{
    private const string Workflow = ".github/workflows/retry-mac-jobs.yml";
    private const string Probe = "Probe (four heads)";
    private const string Publish = "Build and Publish NuGet Packages";
    private const string OwnRepository = "owner/library";

    private static readonly Job IosWithoutMac = new("iOS head (simulator)", "cancelled", null);
    private static readonly Job CatalystWithoutMac = new("Mac Catalyst head", "cancelled", null);
    private static readonly Job WindowsBuilt = new("Windows head", "success", "GitHub Actions 7");
    private static readonly Job WindowsFailed = new("Windows head", "failure", "GitHub Actions 7", "Build Windows head");
    private static readonly Job ReportRed = new("Probe heads report", "failure", "GitHub Actions 9", "Write the head table");
    private static readonly Job MediaWithoutMac = new("build-media", "cancelled", null);
    private static readonly Job PackagesBuilt = new("build", "success", "GitHub Actions 3");
    private static readonly Job PublishedWithoutMedia = new("publish-github", "failure", "GitHub Actions 4", "Say whether TechieRag.Media and TechieRag.Local were published");
    private static readonly Job PushRefused = new("publish-github", "failure", "GitHub Actions 4", "Publish to GitHub Packages");

    /// <summary>
    /// A run whose only trouble is a job without a Mac is started again, on a pull request and on a push; the job that
    /// is red only because it reports the missing one does not count as a failure.
    /// </summary>
    [BashFact(DisplayName = "REQ-FN-072 JobWithoutAMacIsStartedAgain")]
    public void JobWithoutAMacIsStartedAgain()
    {
        Assert.True(Retry(Probe, 1, [WindowsBuilt, IosWithoutMac, ReportRed]).Restarted);
        Assert.True(Retry(Probe, 3, [WindowsBuilt, IosWithoutMac, CatalystWithoutMac, ReportRed]).Restarted);
        Assert.True(Retry(Publish, 1, [PackagesBuilt, MediaWithoutMac, PublishedWithoutMedia]).Restarted);
    }

    /// <summary>
    /// Only a job that needs a Mac starts a retry: a Windows or Ubuntu job without a runner, or the report alone, does
    /// not, and neither gets a mention as one without a Mac. Beside a job without a Mac it does not stop the retry
    /// either, because it did not fail.
    /// </summary>
    [BashFact(DisplayName = "REQ-FN-072 OnlyAMacJobStartsARetry")]
    public void OnlyAMacJobStartsARetry()
    {
        var iosBuilt = new Job("iOS head (simulator)", "success", "GitHub Actions 8");
        foreach (var (workflow, job) in new[] { (Probe, "Windows head"), (Probe, "Android head"), (Probe, "Probe heads report"), (Publish, "build"), (Publish, "publish-github") })
        {
            var other = Retry(workflow, 1, [iosBuilt, new Job(job, "cancelled", null)]);
            Assert.False(other.Restarted, job);
            Assert.Equal(0, other.ExitCode);
            Assert.DoesNotContain("::", other.Output, StringComparison.Ordinal);

            var last = Retry(workflow, 4, [iosBuilt, new Job(job, "cancelled", null)]);
            Assert.Equal(0, last.ExitCode);
        }

        var beside = Retry(Probe, 1, [new Job("Windows head", "cancelled", null), IosWithoutMac, ReportRed]);
        Assert.True(beside.Restarted);
        Assert.Contains("no machine to iOS head (simulator).", beside.Output, StringComparison.Ordinal);
    }

    /// <summary>The names the retry looks for are those of the jobs that run on a Mac in the two watched workflows, all of them and no other.</summary>
    [Fact(DisplayName = "REQ-FN-072 RetryKnowsEveryMacJob")]
    public void RetryKnowsEveryMacJob()
    {
        var macJobs = new[] { ".github/workflows/probe.yml", ".github/workflows/publish-github-packages.yml" }
            .SelectMany(path => Regex.Matches(LibraryRepoFiles.Read(path), @"(?m)^  ([a-z-]+):\n((?:    .*\n|\s*\n|  #.*\n)+)"))
            .Where(job => Regex.IsMatch(job.Groups[2].Value, @"(?m)^    runs-on: macos-"))
            .Select(job => Regex.Match(job.Groups[2].Value, @"(?m)^    name: (.+)$") is { Success: true } name ? name.Groups[1].Value.Trim() : job.Groups[1].Value)
            .Order(StringComparer.Ordinal);

        var known = JsonSerializer.Deserialize<string[]>(Regex.Match(LibraryRepoFiles.Read(Workflow), @"(?m)^      MAC_JOBS: '(\[.+\])'$").Groups[1].Value)!;

        Assert.Equal(["Mac Catalyst head", "build-media", "iOS head (simulator)"], known.Order(StringComparer.Ordinal));
        Assert.Equal(macJobs, known.Order(StringComparer.Ordinal));
    }

    /// <summary>
    /// A job that ran and failed is never started again: not alone, not beside a job without a Mac, not when it passed
    /// its time limit or was stopped on its machine, and not when the publish job failed at the push itself. The run
    /// page says which job it was.
    /// </summary>
    [BashFact(DisplayName = "REQ-FN-072 RealFailureIsNeverStartedAgain")]
    public void RealFailureIsNeverStartedAgain()
    {
        Assert.False(Retry(Probe, 1, [WindowsFailed, new Job("iOS head (simulator)", "success", "GitHub Actions 8"), ReportRed]).Restarted);
        Assert.False(Retry(Publish, 1, [PackagesBuilt, MediaWithoutMac, PushRefused]).Restarted);
        Assert.False(Retry(Probe, 1, [WindowsBuilt, CatalystWithoutMac, new Job("iOS head (simulator)", "timed_out", "GitHub Actions 8"), ReportRed]).Restarted);
        Assert.False(Retry(Probe, 1, [WindowsBuilt, CatalystWithoutMac, new Job("iOS head (simulator)", "cancelled", "GitHub Actions 8"), ReportRed]).Restarted);

        var both = Retry(Probe, 1, [WindowsFailed, IosWithoutMac, ReportRed]);
        Assert.False(both.Restarted);
        Assert.Equal(0, both.ExitCode);
        Assert.Contains("Windows head", both.Output, StringComparison.Ordinal);
        Assert.Contains("iOS head (simulator)", both.Output, StringComparison.Ordinal);
        Assert.DoesNotContain("Probe heads report", both.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// A fork's run is never started again: the job's condition leaves it out, and the commands refuse it as well,
    /// without asking GitHub anything.
    /// </summary>
    [BashFact(DisplayName = "REQ-FN-072 ForkIsNeverStartedAgain")]
    public void ForkIsNeverStartedAgain()
    {
        var fork = Retry(Probe, 1, [IosWithoutMac, ReportRed], headRepository: "someone/library");

        Assert.False(fork.Restarted);
        Assert.Equal(0, fork.ExitCode);
        Assert.False(fork.AskedGitHub);
        Assert.Contains("github.event.workflow_run.head_repository.full_name == github.repository", JobCondition(), StringComparison.Ordinal);
    }

    /// <summary>
    /// A pull request's run is left alone when its branch has moved on: the newer commit has a run of its own, and the
    /// older one would only take a Mac away from it. A run on main is started again even so, because each push there
    /// publishes.
    /// </summary>
    [BashFact(DisplayName = "REQ-FN-072 OlderPullRequestRunIsLeftAlone")]
    public void OlderPullRequestRunIsLeftAlone()
    {
        var older = Retry(Probe, 1, [WindowsBuilt, IosWithoutMac, ReportRed], branchCommit: "newer");
        Assert.False(older.Restarted);
        Assert.Equal(0, older.ExitCode);
        Assert.False(Retry(Probe, 1, [WindowsBuilt, IosWithoutMac, ReportRed], branchCommit: null).Restarted);

        Assert.True(Retry(Publish, 1, [PackagesBuilt, MediaWithoutMac, PublishedWithoutMedia], branchCommit: "newer", runEvent: "push").Restarted);
    }

    /// <summary>The run is given up, red and with the reason, after the fixed number of tries.</summary>
    [BashFact(DisplayName = "REQ-FN-072 RetryStopsAtTheLimit")]
    public void RetryStopsAtTheLimit()
    {
        var last = Retry(Probe, 4, [WindowsBuilt, IosWithoutMac, ReportRed]);

        Assert.False(last.Restarted);
        Assert.Equal(1, last.ExitCode);
        Assert.Contains("::error title=No Mac machine after 4 tries::", last.Output, StringComparison.Ordinal);
    }

    /// <summary>
    /// The workflow holds a token that may start runs, so it takes nothing from the pull request: it checks out no code
    /// and uses no action, reads the run's values from its environment only, and may write nothing but actions. The
    /// two jobs it knows as reporting only exist under those names.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-072 RetryRunsNoPullRequestCode")]
    public void RetryRunsNoPullRequestCode()
    {
        var retry = LibraryRepoFiles.Read(Workflow);
        var run = retry[retry.IndexOf("        run: |", StringComparison.Ordinal)..];

        Assert.DoesNotContain("uses:", retry, StringComparison.Ordinal);
        Assert.DoesNotContain("git clone", retry, StringComparison.Ordinal);
        Assert.DoesNotContain("${{", run, StringComparison.Ordinal);
        Assert.Equal(["actions: write", "contents: read"], Regex.Match(retry, @"(?m)^permissions:\n((?:  .+\n)+)").Groups[1].Value.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries));
        Assert.Contains("github.event.workflow_run.event == 'push' || github.event.workflow_run.event == 'pull_request'", JobCondition(), StringComparison.Ordinal);
        Assert.Contains("github.event.workflow_run.conclusion != 'success'", JobCondition(), StringComparison.Ordinal);

        Assert.Contains($"\n    name: {ReportRed.Name}\n", LibraryRepoFiles.Read(".github/workflows/probe.yml"), StringComparison.Ordinal);
        var publish = LibraryRepoFiles.Read(".github/workflows/publish-github-packages.yml");
        Assert.Contains($"\n  {PublishedWithoutMedia.Name}:\n", publish, StringComparison.Ordinal);
        Assert.Contains($"\n      - name: {PublishedWithoutMedia.FailedStep}\n", publish, StringComparison.Ordinal);
        Assert.Contains(PublishedWithoutMedia.FailedStep!, run, StringComparison.Ordinal);
    }

    private static string JobCondition() =>
        Regex.Replace(Regex.Match(LibraryRepoFiles.Read(Workflow), @"(?m)^    if: >-?\n((?:      .+\n)+)").Groups[1].Value, @"\s+", " ");

    /// <summary>Runs the workflow's commands on a finished run with these jobs.</summary>
    /// <param name="workflow">The watched workflow.</param>
    /// <param name="attempt">Which try of the run this was.</param>
    /// <param name="jobs">The run's jobs.</param>
    /// <param name="headRepository">The repository the run's branch is in.</param>
    /// <param name="branchCommit">Where that branch stands now (the run is on <c>tested</c>); null when it is gone.</param>
    /// <param name="runEvent">What started the run.</param>
    private static Outcome Retry(string workflow, int attempt, Job[] jobs, string headRepository = OwnRepository, string? branchCommit = "tested", string runEvent = "pull_request")
    {
        var harness = ScriptHarness.Create("retry");
        var calls = Path.Combine(harness.Root, "gh-calls.txt");
        File.WriteAllText(Path.Combine(harness.Root, "jobs.json"), JsonSerializer.Serialize(new
        {
            jobs = jobs.Select(job => new
            {
                name = job.Name,
                conclusion = job.Conclusion,
                runner_name = job.Runner,
                steps = job.FailedStep is null ? [] : new[] { new { name = "Set up job", conclusion = "success" }, new { name = job.FailedStep, conclusion = "failure" } }
            })
        }));
        harness.AddCommand("gh", $$"""
            echo "$*" >> "{{calls}}"
            [ "$1" = api ] || exit 0
            case "$2" in
              */git/ref/heads/dev) {{(branchCommit is null ? "echo 'gh: Not Found (HTTP 404)' >&2; exit 1" : $"echo {branchCommit}; exit 0")}} ;;
              */git/ref/*) echo "asked for the wrong branch: $2" >&2; exit 1 ;;
            esac
            while [ $# -gt 0 ]; do [ "$1" = --jq ] && filter="$2"; shift; done
            jq -r "${filter:-.}" "{{harness.Root}}/jobs.json"
            """);
        harness.AddCommand("sleep", "exit 0\n");

        var text = LibraryRepoFiles.Read(Workflow);
        var (exitCode, output) = harness.Run(WorkflowFile.WriteRunScript(Workflow, "Find jobs GitHub gave no machine, and start them again", harness), [], new Dictionary<string, string?>
        {
            ["GH_REPO"] = OwnRepository,
            ["HEAD_REPO"] = headRepository,
            ["HEAD_BRANCH"] = "dev",
            ["HEAD_SHA"] = "tested",
            ["RUN_EVENT"] = runEvent,
            ["RUN_ID"] = "42",
            ["ATTEMPT"] = attempt.ToString(),
            ["WORKFLOW"] = workflow,
            ["MAC_JOBS"] = Regex.Match(text, @"MAC_JOBS: '(.+)'").Groups[1].Value,
            ["MAX_ATTEMPTS"] = Regex.Match(text, @"MAX_ATTEMPTS: (\d+)").Groups[1].Value,
            ["GITHUB_STEP_SUMMARY"] = Path.Combine(harness.Root, "summary.md")
        });
        var asked = File.Exists(calls) ? File.ReadAllLines(calls) : [];
        return new Outcome(exitCode, output, asked.Contains("run rerun 42 --failed"), asked.Length > 0);
    }

    private sealed record Job(string Name, string Conclusion, string? Runner, string? FailedStep = null);

    private sealed record Outcome(int ExitCode, string Output, bool Restarted, bool AskedGitHub);
}
