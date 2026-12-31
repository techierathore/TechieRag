using System.Text.Json;
using TechieRag.Probe;
using TechieRag.Tests.Embedding;
using Xunit;

namespace TechieRag.Tests.Unit;

/// <summary>
/// REQ-FN-056, repair 1226-b (26 Dec 2026): the probe works every launch out afresh from its bundled
/// <c>appsettings.json</c> and, on Android, the launch intent; nothing comes from the process environment.
/// Every test drives the probe's own decision code (<see cref="ProbeLaunch.Decide"/>,
/// <see cref="ProbeLaunch.Apply"/>, <see cref="ProbeLaunch.OpenStorage"/>) with settings text written by
/// the test and an intent stand-in (<see cref="ProbeLaunchIntent"/>), in disposable folders under
/// <c>tests/.artifacts/repair-1226-b/</c>. No app is launched and no device, network or model is touched.
/// </summary>
[Collection(ModelRootCollection.Name)]
public sealed class ProbeLaunchDecisionTests
{
    private static readonly DateTime KeptStamp = new(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// An allowed Android launch followed by an unapproved one in the same process: with the CI build's
    /// settings (download allowed) a first intent asking for <c>autorun</c> and <c>allowdownload</c> gets
    /// the download; a second intent asking only for <c>autorun</c> is offline, and a third with no
    /// extras is a manual launch with no test request. Each launch gets its own fresh sandbox folder and
    /// <see cref="ProbeLaunch.Applied"/> is raised for each.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-056 AndroidSecondLaunchDropsDownload")]
    public void AndroidSecondLaunchDropsDownload()
    {
        var appData = Directory.CreateDirectory(Path.Combine(ScriptHarness.Create("decision-second").Root, "app-data")).FullName;
        var ci = Settings(ProbeLaunch.AutoRunEmbedValue, string.Empty, allowDownload: true);
        var applied = 0;
        void OnApplied(object? sender, EventArgs e) => applied++;
        ProbeLaunch.Applied += OnApplied;
        try
        {
            var first = ProbeLaunch.Apply(ci, new ProbeLaunchIntent(AutoRun: true, AutoRunLocal: false, AllowDownload: true));
            Assert.Null(first.Refusal);
            Assert.True(ProbeLaunch.IsTestLaunch);
            Assert.True(ProbeLaunch.AllowModelDownload);
            Assert.False(ProbeLaunch.IsOfflineTestLaunch);
            var firstFolder = ProbeLaunch.OpenStorage(first, appData, [appData]).Folder;

            var second = ProbeLaunch.Apply(ci, new ProbeLaunchIntent(AutoRun: true, AutoRunLocal: false, AllowDownload: false));
            Assert.Null(second.Refusal);
            Assert.True(ProbeLaunch.AutoRun);
            Assert.False(ProbeLaunch.AllowModelDownload);
            Assert.True(ProbeLaunch.IsOfflineTestLaunch);
            var secondFolder = ProbeLaunch.OpenStorage(second, appData, [appData]).Folder;

            Assert.NotNull(firstFolder);
            Assert.NotNull(secondFolder);
            Assert.NotEqual(firstFolder.Root, secondFolder.Root);
            Assert.Equal(Path.Combine(appData, ProbeLaunchFolder.SandboxFolderName), Path.GetDirectoryName(secondFolder.Root));

            var third = ProbeLaunch.Apply(Settings(ProbeLaunch.AutoRunOffValue, string.Empty, allowDownload: true), ProbeLaunchIntent.None);
            Assert.True(third.IsManualLaunch);
            Assert.False(ProbeLaunch.AllowModelDownload);
            Assert.Equal(3, applied);
        }
        finally
        {
            ProbeLaunch.Applied -= OnApplied;
        }
    }

    /// <summary>
    /// An Android intent asking for the download when the bundled settings deny it (the normal build's
    /// template) stays offline: an intent alone cannot grant the download, for either auto-run button.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-056 AndroidIntentCannotGrantDownload")]
    public void AndroidIntentCannotGrantDownload()
    {
        var normal = LibraryRepoFiles.Read("samples/TechieRag.Probe/appsettings.json.in");

        foreach (var intent in new[] { new ProbeLaunchIntent(true, false, true), new ProbeLaunchIntent(false, true, true) })
        {
            var decision = ProbeLaunch.Decide(normal, intent);
            Assert.Null(decision.Refusal);
            Assert.True(decision.IsTestLaunch);
            Assert.True(decision.UsesSandbox);
            Assert.False(decision.AllowModelDownload);
            Assert.True(decision.IsOfflineTestLaunch);
        }
    }

    /// <summary>
    /// A test request whose settings are missing, malformed (bad JSON, a wrong type, an unknown key, an
    /// auto-run mode that does not exist) or inconsistent (a desktop auto-run with no launch folder, an
    /// Android launch naming a host folder) is refused with every permission off, and opening its
    /// storage writes nothing: the app data folder's existing files are unchanged byte for byte and time
    /// for time, the fresh folder the settings name stays empty, and no sandbox folder appears.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-056 BadSettingsRefusedBeforeAnyWrite")]
    public void BadSettingsRefusedBeforeAnyWrite()
    {
        var harness = ScriptHarness.Create("decision-bad").Root;
        var artifactsRoot = Directory.CreateDirectory(Path.Combine(harness, "project", "tests", ".artifacts")).FullName;
        var fresh = Directory.CreateDirectory(Path.Combine(artifactsRoot, "fresh")).FullName;
        var appData = Directory.CreateDirectory(Path.Combine(harness, "app-data")).FullName;
        var kept = Path.Combine(appData, "probe.db");
        File.WriteAllBytes(kept, [1, 2, 3, 4, 5]);
        File.SetLastWriteTimeUtc(kept, KeptStamp);
        var good = Settings(ProbeLaunch.AutoRunEmbedValue, fresh, allowDownload: false);
        var android = new ProbeLaunchIntent(AutoRun: true, AutoRunLocal: false, AllowDownload: true);

        var cases = new (string Name, string? Json, ProbeLaunchIntent? Intent)[]
        {
            ("missing, desktop", null, null),
            ("missing, Android", null, android),
            ("malformed", good[..^3], null),
            ("malformed, Android", "{ \"Probe\": { \"Launch\": ", android),
            ("wrong type", good.Replace("\"AllowModelDownload\":false", "\"AllowModelDownload\":\"no\"", StringComparison.Ordinal), null),
            ("unknown key", good.Replace("\"LaunchFolder\"", "\"LaunchFoldr\"", StringComparison.Ordinal), null),
            ("unknown mode", Settings("always", fresh, allowDownload: false), null),
            ("no section", "{ \"Probe\": {} }", android),
            ("desktop auto-run without folder", Settings(ProbeLaunch.AutoRunLocalValue, string.Empty, allowDownload: false), null),
            ("Android naming a host folder", good, android)
        };
        var before = Snapshot(harness);

        foreach (var (name, json, intent) in cases)
        {
            var decision = ProbeLaunch.Decide(json, intent);
            Assert.True(decision.Refusal is not null, name);
            Assert.True(decision.IsTestLaunch, name);
            Assert.False(decision.AutoRun || decision.AutoRunLocal || decision.AllowModelDownload, name);

            var start = ProbeLaunch.OpenStorage(decision, appData, [appData], artifactsRoot);
            Assert.Null(start.Folder);
            Assert.Equal(decision.Refusal, start.Refusal);
            Assert.False(start.UsesAppStorage, name);
            Assert.Equal(before, Snapshot(harness));
        }

        Assert.Equal(new byte[] { 1, 2, 3, 4, 5 }, File.ReadAllBytes(kept));
        Assert.Equal(KeptStamp, File.GetLastWriteTimeUtc(kept));
        Assert.Empty(Directory.EnumerateFileSystemEntries(fresh));
        Assert.False(Directory.Exists(Path.Combine(appData, ProbeLaunchFolder.SandboxFolderName)));
    }

    /// <summary>
    /// A genuine manual launch with no test request (the committed template on a desktop head; the same
    /// template with an intent carrying no extras on Android) uses the app's normal storage: no launch
    /// folder, no refusal, and nothing is created in the app data folder.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-056 ManualLaunchUsesAppStorage")]
    public void ManualLaunchUsesAppStorage()
    {
        var harness = ScriptHarness.Create("decision-manual").Root;
        var appData = Directory.CreateDirectory(Path.Combine(harness, "app-data")).FullName;
        var normal = LibraryRepoFiles.Read("samples/TechieRag.Probe/appsettings.json.in");
        var before = Snapshot(harness);

        foreach (var intent in new[] { null, ProbeLaunchIntent.None })
        {
            var decision = ProbeLaunch.Decide(normal, intent);
            Assert.True(decision.IsManualLaunch);
            Assert.False(decision.AllowModelDownload);

            var start = ProbeLaunch.OpenStorage(decision, appData, [appData]);
            Assert.True(start.UsesAppStorage);
            Assert.Null(start.Folder);
            Assert.Null(start.Refusal);
            Assert.Equal(before, Snapshot(harness));
        }
    }

    /// <summary>
    /// A desktop test launch whose settings name a fresh empty folder under the given
    /// <c>tests/.artifacts</c> root claims that folder, with the download only as the settings allow it.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-056 DesktopTestLaunchClaimsFreshFolder")]
    public void DesktopTestLaunchClaimsFreshFolder()
    {
        var harness = ScriptHarness.Create("decision-desktop").Root;
        var artifactsRoot = Directory.CreateDirectory(Path.Combine(harness, "project", "tests", ".artifacts")).FullName;
        var fresh = Directory.CreateDirectory(Path.Combine(artifactsRoot, "fresh")).FullName;

        var decision = ProbeLaunch.Decide(Settings(ProbeLaunch.AutoRunLocalValue, fresh, allowDownload: false), null);
        Assert.Null(decision.Refusal);
        Assert.True(decision.AutoRunLocal);
        Assert.True(decision.IsOfflineTestLaunch);

        var start = ProbeLaunch.OpenStorage(decision, Path.Combine(harness, "app-data"), [], artifactsRoot);
        Assert.Null(start.Refusal);
        Assert.Equal(Path.GetFullPath(fresh), start.Folder!.Root);
        Assert.True(File.Exists(Path.Combine(fresh, ProbeLaunchFolder.ClaimFileName)));
    }

    /// <summary>
    /// Fault 2 with an explicit root: a second disposable tree with identical folder names
    /// (<c>project-b/tests/.artifacts/fresh</c>) is refused as escaping when the root is
    /// <c>project-a/tests/.artifacts</c>, directly and through a desktop test launch's settings; no claim
    /// is written and the second tree's existing file survives unchanged.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-056 SecondTreeOutsideRootRefused")]
    public void SecondTreeOutsideRootRefused()
    {
        var harness = ScriptHarness.Create("decision-second-tree").Root;
        var root = Directory.CreateDirectory(Path.Combine(harness, "project-a", "tests", ".artifacts")).FullName;
        var other = Directory.CreateDirectory(Path.Combine(harness, "project-b", "tests", ".artifacts")).FullName;
        var fresh = Directory.CreateDirectory(Path.Combine(other, "fresh")).FullName;
        var keep = Path.Combine(other, "keep.txt");
        File.WriteAllText(keep, "the other tree's file");
        File.SetLastWriteTimeUtc(keep, KeptStamp);
        var before = Snapshot(harness);

        var error = Assert.Throws<ProbeLaunchFolderException>(() => ProbeLaunchFolder.OpenUnder(root, fresh));
        Assert.Equal(ProbeLaunchRefusal.Escaping, error.Reason);

        var start = ProbeLaunch.OpenStorage(ProbeLaunch.Decide(Settings(ProbeLaunch.AutoRunEmbedValue, fresh, false), null), null, [], root);
        Assert.Null(start.Folder);
        Assert.Contains("not in this project's", start.Refusal!, StringComparison.Ordinal);

        Assert.Equal(before, Snapshot(harness));
        Assert.Empty(Directory.EnumerateFileSystemEntries(fresh));
        Assert.Equal("the other tree's file", File.ReadAllText(keep));
        Assert.Equal(KeptStamp, File.GetLastWriteTimeUtc(keep));
    }

    /// <summary>
    /// Fault 2 through a linked parent: inside the given root a symbolic link points at the second tree's
    /// <c>tests/.artifacts</c>; a fresh folder reached through it is refused as linked and the second
    /// tree's folder stays empty.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-056 SecondTreeThroughLinkRefused")]
    public void SecondTreeThroughLinkRefused()
    {
        var harness = ScriptHarness.Create("decision-link").Root;
        var root = Directory.CreateDirectory(Path.Combine(harness, "project-a", "tests", ".artifacts")).FullName;
        var other = Directory.CreateDirectory(Path.Combine(harness, "project-b", "tests", ".artifacts")).FullName;
        var fresh = Directory.CreateDirectory(Path.Combine(other, "fresh")).FullName;
        var link = Path.Combine(root, "linked");
        Directory.CreateSymbolicLink(link, other);
        var before = Snapshot(harness);

        var error = Assert.Throws<ProbeLaunchFolderException>(() => ProbeLaunchFolder.OpenUnder(root, Path.Combine(link, "fresh")));
        Assert.Equal(ProbeLaunchRefusal.Linked, error.Reason);

        Assert.Equal(before, Snapshot(harness));
        Assert.Empty(Directory.EnumerateFileSystemEntries(fresh));
    }

    /// <summary>The probe's <c>appsettings.json</c> text for one launch, built with the JSON writer so paths are escaped.</summary>
    private static string Settings(string autoRun, string launchFolder, bool allowDownload) =>
        JsonSerializer.Serialize(new { Probe = new { Launch = new { AutoRun = autoRun, LaunchFolder = launchFolder, AllowModelDownload = allowDownload } } });

    /// <summary>Every entry under a folder with its size and write time, not following links.</summary>
    private static List<string> Snapshot(string root) =>
        new DirectoryInfo(root).EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 })
            .Where(info => !IsBelowLink(root, info))
            .Select(info => $"{Path.GetRelativePath(root, info.FullName)} {(info is FileInfo file ? file.Length : -1)} {info.LastWriteTimeUtc:O}")
            .Order(StringComparer.Ordinal)
            .ToList();

    private static bool IsBelowLink(string root, FileSystemInfo info)
    {
        for (var parent = Path.GetDirectoryName(info.FullName); parent is not null && parent.Length > root.Length; parent = Path.GetDirectoryName(parent))
        {
            if (new DirectoryInfo(parent).LinkTarget is not null)
            {
                return true;
            }
        }

        return false;
    }
}
