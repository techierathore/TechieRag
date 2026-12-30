using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace TechieRag.Tests;

/// <summary>
/// Structural guards over the two publishing workflows and the packable projects they ship
/// (REQ-FN-005 / BRD-86, REQ-FN-065 / BRD-156, REQ-FN-067 / BRD-160, REQ-FN-072 / BRD-241).
/// </summary>
/// <remarks>
/// <para>A workflow cannot be run from a test, but the two regressions that matter can be caught by
/// reading the files: a packable project that one workflow forgets to pack (TechieRag.Telemetry was
/// never packed until 2026-09-24), and a second path to nuget.org reappearing in the internal-feed
/// workflow. The packable projects are discovered from <c>src/</c>, so a new package is guarded the
/// moment its project exists.</para>
/// </remarks>
public class PublishingWorkflowTests
{
    private const string InternalWorkflow = ".github/workflows/publish-github-packages.yml";
    private const string PublicWorkflow = ".github/workflows/publish-nuget.yml";
    private const string LocalProject = "src/TechieRag.Local/TechieRag.Local.csproj";

    /// <summary>
    /// Every packable project under <c>src/</c>, plus TechieRag.Agents whether or not its project is on
    /// disk yet, is restored, built and packed by path in both workflows.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-005 BothWorkflowsPackEveryPackableProject")]
    public void BothWorkflowsPackEveryPackableProject()
    {
        var missing = ExpectedProjectPaths()
            .SelectMany(path => new[] { InternalWorkflow, PublicWorkflow }
                .Where(workflow => !ReadRepoFile(workflow).Contains(path, StringComparison.Ordinal))
                .Select(workflow => $"{path} in {workflow}"))
            .ToList();

        Assert.True(missing.Count == 0, "Not packed: " + string.Join("; ", missing));
    }

    /// <summary>
    /// The public workflow gates the version increment and the packed-file check on every package id,
    /// so no package can ship at a different version from the others.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-005 PublicWorkflowChecksEveryPackageId")]
    public void PublicWorkflowChecksEveryPackageId()
    {
        var workflow = ReadRepoFile(PublicWorkflow);
        var packageIds = Regex.Match(workflow, @"PACKAGE_IDS:\s*(.+)").Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var confirmed = Regex.Match(workflow, @"for id in ([^;]+); do").Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        foreach (var id in ExpectedPackageIds())
        {
            Assert.Contains(id.ToLowerInvariant(), packageIds);
            Assert.Contains(id, confirmed);
        }
    }

    /// <summary>
    /// The internal-feed workflow has no path to nuget.org: no nuget.org source, no API-key secret, no
    /// OIDC login and no <c>publish-nuget-org</c> job. A <c>v*</c> tag therefore reaches GitHub Packages
    /// only.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-067 InternalWorkflowNeverPublishesToNuGetOrg")]
    public void InternalWorkflowNeverPublishesToNuGetOrg()
    {
        var workflow = ReadRepoFile(InternalWorkflow);

        Assert.DoesNotContain("api.nuget.org", workflow);
        Assert.DoesNotContain("secrets.NUGET_API_KEY", workflow);
        Assert.DoesNotContain("NuGet/login", workflow);
        Assert.DoesNotMatch(new Regex(@"^  publish-nuget-org:", RegexOptions.Multiline), workflow);
    }

    /// <summary>
    /// The public workflow runs only on a manual dispatch, never on a push or tag.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-067 PublicWorkflowIsManualDispatchOnly")]
    public void PublicWorkflowIsManualDispatchOnly()
    {
        var workflow = ReadRepoFile(PublicWorkflow);
        var triggers = Regex.Match(workflow, @"^on:\s*\n((?:[ \t]+.*\n|\s*\n)+)", RegexOptions.Multiline).Groups[1].Value;

        Assert.Contains("workflow_dispatch:", triggers);
        Assert.DoesNotMatch(new Regex(@"^  (push|pull_request|schedule|release):", RegexOptions.Multiline), triggers);
    }

    /// <summary>
    /// REQ-FN-067 / BRD-160: the internal workflow runs on a pushed <c>v*</c> tag, takes the version from
    /// the tag, and its publish job pushes every packed package to the GitHub Packages feed and nowhere
    /// else.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-067 VersionTagPublishesToGitHubPackages")]
    public void VersionTagPublishesToGitHubPackages()
    {
        var workflow = ReadRepoFile(InternalWorkflow);

        Assert.Matches(new Regex(@"^  push:\s*\n(?:    .*\n)*?    tags:\s*\n\s*- 'v\*'", RegexOptions.Multiline), workflow);
        Assert.Contains("refs/tags/v*", workflow);
        Assert.Matches(new Regex(@"^  publish-github:", RegexOptions.Multiline), workflow);
        Assert.Contains("https://nuget.pkg.github.com/", workflow);
        var pushes = Regex.Matches(workflow, @"dotnet nuget push .*").Select(match => match.Value).ToList();
        Assert.NotEmpty(pushes);
        Assert.All(pushes, push => Assert.Contains("--source \"github\"", push));
    }

    /// <summary>
    /// REQ-FN-065 / BRD-156: both workflows build and pack <c>TechieRag.Telemetry</c> with the same
    /// <c>-p:Version</c> as the core package into the folder they push from, and the public workflow's
    /// version gate lists its package id.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-065 TelemetryIsPackedAndPushedAtTheSharedVersion")]
    public void TelemetryIsPackedAndPushedAtTheSharedVersion()
    {
        const string telemetryProject = "src/TechieRag.Telemetry/TechieRag.Telemetry.csproj";
        const string version = "-p:Version=${{ steps.version.outputs.version }}";

        var internalFeed = ReadRepoFile(InternalWorkflow);
        var core = Regex.Match(internalFeed, @"dotnet pack src/TechieRag/TechieRag\.csproj .*").Value;
        var telemetry = Regex.Match(internalFeed, @"dotnet pack " + Regex.Escape(telemetryProject) + " .*").Value;
        Assert.Contains(version, core);
        Assert.Contains(version, telemetry);
        Assert.Contains("--output ./nupkgs", telemetry);
        Assert.Contains("for package in ./nupkgs/*.nupkg", internalFeed);

        var publicFeed = ReadRepoFile(PublicWorkflow);
        Assert.Contains("TELEMETRY_PROJECT: " + telemetryProject, publicFeed);
        var publicCore = Regex.Match(publicFeed, @"dotnet pack ""\$CORE_PROJECT"".*").Value;
        var publicTelemetry = Regex.Match(publicFeed, @"dotnet pack ""\$TELEMETRY_PROJECT"".*").Value;
        Assert.Contains(version, publicCore);
        Assert.Contains(version, publicTelemetry);
        Assert.Contains("--output ./artifacts", publicTelemetry);
        Assert.Contains("dotnet nuget push \"./artifacts/*.nupkg\"", publicFeed);
        Assert.Contains("techierag.telemetry", Regex.Match(publicFeed, @"PACKAGE_IDS:\s*(.+)").Groups[1].Value.Split(' '));
    }

    /// <summary>
    /// Every packable project carries the same SourceLink, symbol and README settings as the core.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-005 EveryPackableProjectHasSourceLinkSymbolsAndReadme")]
    public void EveryPackableProjectHasSourceLinkSymbolsAndReadme()
    {
        string[] required = ["PublishRepositoryUrl", "EmbedUntrackedSources", "IncludeSymbols", "SymbolPackageFormat", "PackageReadmeFile"];
        var gaps = PackableProjects()
            .SelectMany(project => required
                .Where(name => project.Document.Descendants(name).FirstOrDefault()?.Value is null or "" or "false")
                .Select(name => $"{project.Path}: {name}"))
            .ToList();

        Assert.True(gaps.Count == 0, "Missing packaging settings: " + string.Join("; ", gaps));
    }

    /// <summary>
    /// REQ-FN-071 (Sevak TR-RAG-048): in both workflows every <c>dotnet build</c> and <c>dotnet pack</c>
    /// carries the release <c>-p:Version</c>, the test project is built in the Build step, and
    /// <c>dotnet test</c> never builds. A test run that builds rebuilt the net10.0 outputs at 1.0.0.0 over
    /// the release build, and <c>pack --no-build</c> shipped them in 1.0.9 to 1.1.1.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-071 NoWorkflowStepRebuildsWithoutTheVersion")]
    public void NoWorkflowStepRebuildsWithoutTheVersion()
    {
        const string version = "-p:Version=${{ steps.version.outputs.version }}";

        foreach (var path in new[] { InternalWorkflow, PublicWorkflow })
        {
            var workflow = ReadRepoFile(path);
            var builds = Regex.Matches(workflow, @"dotnet (build|pack) .*").Select(match => match.Value).ToList();
            var tests = Regex.Matches(workflow, @"dotnet test .*").Select(match => match.Value).ToList();

            Assert.NotEmpty(builds);
            Assert.All(builds, line => Assert.Contains(version, line));
            Assert.Contains(builds, line => line.StartsWith("dotnet build", StringComparison.Ordinal)
                && (line.Contains("tests/TechieRag.Tests/TechieRag.Tests.csproj", StringComparison.Ordinal) || line.Contains("\"$TEST_PROJECT\"", StringComparison.Ordinal)));
            Assert.NotEmpty(tests);
            Assert.All(tests, line => Assert.Contains("--no-build", line));
        }
    }

    /// <summary>
    /// REQ-FN-071 (Sevak TR-RAG-048): in both workflows every job that packs runs the assembly-version
    /// check on its packed folder after its last pack, the job that pushes waits for every job that packs,
    /// and in the job that pushes the check runs before the push and before the OIDC login. Read job by job
    /// since REQ-FN-072 added a macOS job that packs TechieRag.Media.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-071 BothWorkflowsCheckAssemblyVersionsBeforePush")]
    public void BothWorkflowsCheckAssemblyVersionsBeforePush()
    {
        const string script = ".github/workflows/scripts/check-package-assembly-versions.cs";
        Assert.True(File.Exists(Path.Combine(RepoRoot(), script)), script + " is missing");

        foreach (var path in new[] { InternalWorkflow, PublicWorkflow })
        {
            var jobs = Jobs(ReadRepoFile(path));
            var packing = jobs.Where(job => job.Value.Contains("dotnet pack ", StringComparison.Ordinal)).ToList();
            var pushing = Assert.Single(jobs, job => job.Value.Contains("dotnet nuget push", StringComparison.Ordinal));
            Assert.NotEmpty(packing);
            foreach (var (name, job) in packing)
            {
                var check = job.IndexOf($"dotnet run {script} -- ", StringComparison.Ordinal);
                Assert.True(check > job.LastIndexOf("dotnet pack ", StringComparison.Ordinal), $"{path} {name}: the version check must run after the last pack");
                Assert.Contains("${{ steps.version.outputs.version }}", job[check..job.IndexOf('\n', check)]);
                Assert.True(name == pushing.Key || Needs(pushing.Value).Contains(name), $"{path}: {pushing.Key} must wait for {name}");
            }

            var push = pushing.Value.IndexOf("dotnet nuget push", StringComparison.Ordinal);
            var ownCheck = pushing.Value.IndexOf($"dotnet run {script} -- ", StringComparison.Ordinal);
            var login = pushing.Value.IndexOf("uses: NuGet/login", StringComparison.Ordinal);
            Assert.True(ownCheck < push, $"{path}: the version check must run before the push");
            Assert.True(login < 0 || ownCheck < login, $"{path}: the version check must run before the OIDC login");
        }
    }

    /// <summary>
    /// REQ-FN-072 / BRD-241: in both workflows TechieRag.Media is built, tested and packed by a job of its own
    /// on macOS, at the version the workflow decided; the Ubuntu job never packs it; and the job that pushes
    /// waits for the macOS job and takes its package into the folder it pushes from.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-072 MediaIsPackedOnMacOsAndPushedWithTheOthers")]
    public void MediaIsPackedOnMacOsAndPushedWithTheOthers()
    {
        const string mediaProject = "src/TechieRag.Media/TechieRag.Media.csproj";
        foreach (var (path, mediaJobName, artifact, pushFolder) in new[]
        {
            (InternalWorkflow, "build-media", "nuget-packages-media", "./nupkgs"),
            (PublicWorkflow, "media", "techierag-media", "./artifacts"),
        })
        {
            var workflow = ReadRepoFile(path);
            var jobs = Jobs(workflow);
            var media = jobs[mediaJobName];
            var pushing = Assert.Single(jobs, job => job.Value.Contains("dotnet nuget push", StringComparison.Ordinal));

            Assert.Matches(new Regex(@"runs-on: macos-\d+"), media);
            Assert.Contains("TECHIERAG_CMAKE: cmake", media);
            var mediaPack = Regex.Match(media, @"dotnet pack (\S+)").Groups[1].Value;
            Assert.True(mediaPack is "\"$MEDIA_PROJECT\"" or mediaProject, $"{path}: {mediaJobName} packs {mediaPack}");
            Assert.All(Regex.Matches(media, @"dotnet pack (\S+)"), pack => Assert.Contains(pack.Groups[1].Value,
                new[] { "\"$MEDIA_PROJECT\"", mediaProject, "\"$LOCAL_PROJECT\"", LocalProject }));
            Assert.Matches(new Regex(@"dotnet test \S*Media\S* .*--no-build"), media.Replace("\"$MEDIA_TEST_PROJECT\"", "TechieRag.Media.Tests"));
            Assert.Contains("name: " + artifact, media);

            foreach (var (name, job) in jobs.Where(job => job.Key != mediaJobName))
            {
                Assert.True(job.Contains("runs-on: ubuntu-latest", StringComparison.Ordinal), $"{path}: {name} must stay on Ubuntu");
                Assert.DoesNotContain("dotnet pack " + mediaProject, job);
                Assert.DoesNotContain("dotnet pack \"$MEDIA_PROJECT\"", job);
            }

            Assert.Contains(mediaJobName, Needs(pushing.Value));
            var download = Regex.Match(pushing.Value, @"uses: actions/download-artifact@v4\s*\n\s*with:\s*\n((?:\s{10}.*\n)+)").Groups[1].Value;
            Assert.True(download.Contains("name: " + artifact, StringComparison.Ordinal) || download.Contains("pattern: nuget-packages*", StringComparison.Ordinal),
                $"{path}: {pushing.Key} does not download {artifact}");
            Assert.Contains("path: " + pushFolder, pushing.Value);
        }
    }

    /// <summary>
    /// REQ-RAG-058 / BRD-97: TechieRag.Local carries the GGUF engine, built only on a Mac. In both workflows it is
    /// built and packed in the macOS job beside TechieRag.Media, at the shared version, with cmake named so a
    /// missing cmake fails the build; no Ubuntu job builds or packs it; and the pack-time check that runs after
    /// that job's pack refuses a TechieRag.Local package without the macOS or the Mac Catalyst library.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-058 LocalIsPackedOnMacOsWithItsEngine")]
    public void LocalIsPackedOnMacOsWithItsEngine()
    {
        const string version = "-p:Version=${{ steps.version.outputs.version }}";
        foreach (var (path, macJobName) in new[] { (InternalWorkflow, "build-media"), (PublicWorkflow, "media") })
        {
            var jobs = Jobs(ReadRepoFile(path));
            var mac = jobs[macJobName];

            Assert.Contains("TECHIERAG_CMAKE: cmake", mac);
            var build = Regex.Match(mac, @"dotnet build (?:\""\$LOCAL_PROJECT\""|" + Regex.Escape(LocalProject) + ") .*").Value;
            var pack = Regex.Match(mac, @"dotnet pack (?:\""\$LOCAL_PROJECT\""|" + Regex.Escape(LocalProject) + ") .*").Value;
            Assert.True(build.Length > 0 && pack.Length > 0, $"{path}: {macJobName} must build and pack TechieRag.Local");
            Assert.Contains(version, build);
            Assert.Contains(version, pack);
            Assert.Contains("--no-build", pack);
            Assert.True(mac.IndexOf("check-package-assembly-versions.cs", StringComparison.Ordinal) > mac.IndexOf(pack, StringComparison.Ordinal),
                $"{path}: the package check must run after TechieRag.Local is packed");

            foreach (var (name, job) in jobs.Where(job => job.Key != macJobName))
            {
                Assert.DoesNotMatch(new Regex(@"dotnet (build|pack) (\""\$LOCAL_PROJECT\""|" + Regex.Escape(LocalProject) + ")"), job);
            }
        }

        var check = ReadRepoFile(".github/workflows/scripts/check-package-assembly-versions.cs");
        Assert.Contains("\"TechieRag.Local.\"", check);
        Assert.Contains("runtimes/osx-arm64/native/libtechierag_llama.dylib", check);
        Assert.Contains("runtimes/maccatalyst-arm64/native/libtechierag_llama.dylib", check);
    }

    /// <summary>
    /// REQ-FN-072: a push to main publishes the Ubuntu packages even when the Mac job got no machine
    /// (run 51622599539, 24 Dec 2026, published nothing). publish-github runs whenever the build job passed, and
    /// its last step fails the run and names the reason when TechieRag.Media and TechieRag.Local did not come.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-072 UbuntuPackagesPublishWithoutAMac")]
    public void UbuntuPackagesPublishWithoutAMac()
    {
        var pushing = Jobs(ReadRepoFile(InternalWorkflow))["publish-github"];
        var condition = Regex.Match(pushing, @"^    if:\s*(.+)$", RegexOptions.Multiline).Groups[1].Value;

        Assert.StartsWith("always() && needs.build.result == 'success'", condition, StringComparison.Ordinal);
        var push = pushing.IndexOf("dotnet nuget push", StringComparison.Ordinal);
        var verdict = pushing.IndexOf("MEDIA: ${{ needs.build-media.result }}", StringComparison.Ordinal);
        Assert.True(push > 0 && verdict > push, "The Media verdict must come after the push.");
        Assert.Contains("::error title=TechieRag.Media and TechieRag.Local not published::", pushing[verdict..], StringComparison.Ordinal);
        Assert.Contains("exit 1", pushing[verdict..], StringComparison.Ordinal);
    }

    /// <summary>
    /// REQ-FN-072: the internal workflow's last step counts the packages as they are: all of them on success, and
    /// all but TechieRag.Media and TechieRag.Local when the Mac job did not deliver. The publishing guide and the
    /// shipped reference and assistant files give the same number and name every package. The numbers follow the
    /// packable projects under <c>src/</c>, so a new package cannot leave them behind (it said eight with nine
    /// projects, 30 Dec 2026).
    /// </summary>
    [Fact(DisplayName = "REQ-FN-072 PublishedPackageCountMatchesTheProjects")]
    public void PublishedPackageCountMatchesTheProjects()
    {
        string[] words = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve"];
        var count = ExpectedPackageIds().Distinct(StringComparer.Ordinal).Count();
        var pushing = Jobs(ReadRepoFile(InternalWorkflow))["publish-github"];

        Assert.Contains($"All {words[count]} packages published.", pushing, StringComparison.Ordinal);
        Assert.Equal(3, Regex.Matches(pushing, $"The other {words[count - 2]} packages were published").Count);
        var written = Regex.Matches(pushing, @"\b(" + string.Join('|', words) + @") packages\b").Select(match => match.Groups[1].Value).Distinct();
        Assert.Subset(new HashSet<string> { words[count], words[count - 2] }, written.ToHashSet());

        var guide = ReadRepoFile("NUGET-PUBLISHING.md");
        Assert.Contains($"All {words[count]} packable projects go to both feeds", guide, StringComparison.Ordinal);
        Assert.All(ExpectedProjectPaths(), project => Assert.Contains(project, guide, StringComparison.Ordinal));
        Assert.All(new[] { "TechieRag-AI-Reference.md", "techierag-opencode-command.md", "techierag-codex-agent.toml" }, file =>
        {
            var line = ReadRepoFile("src/TechieRag/build/content/" + file).Split('\n')
                .FirstOrDefault(text => text.Contains(words[count] + " packages", StringComparison.OrdinalIgnoreCase));
            Assert.True(line is not null, $"{file} does not say {words[count]} packages");
            Assert.All(ExpectedPackageIds(), id => Assert.Contains(id, line, StringComparison.Ordinal));
        });
    }

    /// <summary>
    /// REQ-FN-072: a job GitHub gave no machine is started again without the owner pressing anything.
    /// retry-mac-jobs.yml watches both workflows that ask for a Mac, on a push and for a pull request from this
    /// repository, picks only cancelled Mac jobs with no runner (a job that ran and failed is a real failure), waits,
    /// re-runs the failed jobs, and stops after a fixed number of tries with a note on the run page.
    /// <c>RetryMacJobsTests</c> runs its commands.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-072 MacJobWithNoMachineIsStartedAgain")]
    public void MacJobWithNoMachineIsStartedAgain()
    {
        var retry = ReadRepoFile(".github/workflows/retry-mac-jobs.yml");
        var watched = Regex.Match(retry, @"workflows:\s*\[(.+)\]").Groups[1].Value;
        foreach (var path in new[] { InternalWorkflow, ".github/workflows/probe.yml" })
        {
            var name = Regex.Match(ReadRepoFile(path), @"^name:\s*(.+)$", RegexOptions.Multiline).Groups[1].Value.Trim();
            Assert.Contains("\"" + name + "\"", watched, StringComparison.Ordinal);
        }

        Assert.Contains("actions: write", retry, StringComparison.Ordinal);
        Assert.Contains("github.event.workflow_run.head_repository.full_name == github.repository &&", retry, StringComparison.Ordinal);
        Assert.Contains("(github.event.workflow_run.event == 'push' || github.event.workflow_run.event == 'pull_request')", retry, StringComparison.Ordinal);
        Assert.Contains("select(.conclusion == \"cancelled\" and ((.runner_name // \"\") == \"\"))", retry, StringComparison.Ordinal);
        Assert.Contains("select(.name | IN($mac[]))", retry, StringComparison.Ordinal);
        Assert.Matches(new Regex(@"MAX_ATTEMPTS: \d+"), retry);
        Assert.Contains("::error title=No Mac machine after", retry, StringComparison.Ordinal);
        Assert.Contains("gh run rerun \"$RUN_ID\" --failed", retry, StringComparison.Ordinal);
    }

    /// <summary>
    /// REQ-FN-072: the native build writes to files on the machine, so both Mac jobs run watch-native-build.sh
    /// beside the build to show where it is on the run page, and print the log's last lines when the build
    /// fails or the job is cancelled at its time limit.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-072 MacBuildShowsWhereItIs")]
    public void MacBuildShowsWhereItIs()
    {
        Assert.True(File.Exists(Path.Combine(RepoRoot(), ".github/workflows/scripts/watch-native-build.sh")));
        foreach (var (path, job) in new[] { (InternalWorkflow, "build-media"), (PublicWorkflow, "media") })
        {
            var media = Jobs(ReadRepoFile(path))[job];
            var watch = media.IndexOf("bash .github/workflows/scripts/watch-native-build.sh", StringComparison.Ordinal);
            Assert.True(watch > 0 && watch < media.IndexOf("dotnet build", StringComparison.Ordinal), $"{path}: the watcher must start before the build");
            Assert.Contains("trap 'kill $watcher", media, StringComparison.Ordinal);
            Assert.Contains("if: failure() || cancelled()", media, StringComparison.Ordinal);
        }
    }

    /// <summary>
    /// REQ-FN-072 / BRD-241: the TechieRag.Media package carries the three native files under
    /// <c>runtimes/osx-arm64/native</c> and a <c>buildTransitive</c> targets file that copies them beside the
    /// referencing program; the pack-time check refuses a media package without them.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-072 MediaPackageCarriesItsNativeFiles")]
    public void MediaPackageCarriesItsNativeFiles()
    {
        var project = ReadRepoFile("src/TechieRag.Media/TechieRag.Media.csproj");
        var natives = XDocument.Parse(project).Descendants("None")
            .Where(item => (string?)item.Attribute("PackagePath") == "runtimes/osx-arm64/native/")
            .Select(item => (string?)item.Attribute("Include") ?? string.Empty)
            .ToList();
        foreach (var file in new[] { "libtechierag_h3.dylib", "h3_shaders.metal", "libtechierag_sd.dylib" })
        {
            Assert.Contains(natives, include => include.Contains(file, StringComparison.Ordinal));
            Assert.Contains(file, ReadRepoFile(".github/workflows/scripts/check-package-assembly-versions.cs"));
        }

        Assert.Matches(new Regex(@"<None Update=""buildTransitive/TechieRag\.Media\.targets"" Pack=""true"" PackagePath=""buildTransitive/TechieRag\.Media\.targets"" />"), project);
        var targets = XDocument.Parse(ReadRepoFile("src/TechieRag.Media/buildTransitive/TechieRag.Media.targets"));
        var copy = Assert.Single(targets.Descendants("None"));
        Assert.Equal("$(MSBuildThisFileDirectory)../runtimes/osx-arm64/native/*", (string?)copy.Attribute("Include"));
        Assert.Equal("PreserveNewest", (string?)copy.Attribute("CopyToOutputDirectory"));
        Assert.Equal("%(Filename)%(Extension)", (string?)copy.Attribute("Link"));
    }

    /// <summary>Splits a workflow into its jobs, by name, each with its own text.</summary>
    private static Dictionary<string, string> Jobs(string workflow)
    {
        var body = workflow[(workflow.IndexOf("\njobs:\n", StringComparison.Ordinal) + 7)..];
        var heads = Regex.Matches(body, @"^  ([\w-]+):\s*$", RegexOptions.Multiline);
        return heads.Select((head, index) => (Name: head.Groups[1].Value,
                Text: body[head.Index..(index + 1 < heads.Count ? heads[index + 1].Index : body.Length)]))
            .ToDictionary(job => job.Name, job => job.Text);
    }

    /// <summary>The jobs a job's <c>needs:</c> names.</summary>
    private static string[] Needs(string job) =>
        Regex.Match(job, @"^    needs:\s*(.+)$", RegexOptions.Multiline).Groups[1].Value
            .Split(['[', ']', ',', ' '], StringSplitOptions.RemoveEmptyEntries);

    private static IEnumerable<string> ExpectedProjectPaths() =>
        PackableProjects().Select(project => project.Path)
            .Append("src/TechieRag.Agents/TechieRag.Agents.csproj")
            .Distinct();

    private static IEnumerable<string> ExpectedPackageIds() =>
        ExpectedProjectPaths().Select(path => Path.GetFileNameWithoutExtension(path));

    private static IEnumerable<(string Path, XDocument Document)> PackableProjects()
    {
        var sourceRoot = Path.Combine(RepoRoot(), "src");
        foreach (var file in Directory.GetFiles(sourceRoot, "*.csproj", SearchOption.AllDirectories).Order())
        {
            var document = XDocument.Load(file);
            var isPackable = document.Descendants("IsPackable").FirstOrDefault()?.Value;
            if (document.Descendants("PackageId").Any() && isPackable != "false")
            {
                yield return (Path.GetRelativePath(RepoRoot(), file).Replace('\\', '/'), document);
            }
        }
    }

    private static string ReadRepoFile(string relativePath) =>
        File.ReadAllText(Path.Combine(RepoRoot(), relativePath)).Replace("\r\n", "\n");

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
