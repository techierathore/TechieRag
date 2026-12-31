using TechieRag.Probe;
using TechieRag.Tests.Embedding;
using Xunit;

namespace TechieRag.Tests.Unit;

/// <summary>
/// REQ-FN-056, repair job 1 (owner fault 1 of 26 Dec 2026): a test launch of the probe writes only into
/// its own fresh folder under <c>tests/.artifacts</c>. Each test works in an isolated harness folder that
/// already holds data; after every refusal that data is byte-for-byte and time-for-time unchanged and
/// nothing new appears anywhere in the harness.
/// </summary>
/// <remarks>
/// The failure this guards was measured on 26 Dec 2026 (01:47-01:52): the probe wrote <c>probe.db</c>,
/// <c>probe-result.txt</c> and <c>data/Smoke</c> into the owner's Library folder
/// (<c>tests/.artifacts/repair-1226/listing-before.txt</c>). Before this repair there was no check to
/// call, so the old behaviour cannot be run here without launching the probe, which this job forbids.
/// </remarks>
[Collection(ModelRootCollection.Name)]
public sealed class ProbeLaunchFolderTests
{
    /// <summary>
    /// No folder named, an empty name, or a named folder that does not exist: refused as missing, and
    /// the named folder is not created.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-056 LaunchFolderRefusesMissing")]
    public void LaunchFolderRefusesMissing()
    {
        var harness = Harness.Create("missing");
        var absent = Path.Combine(harness.Root, "not-there");

        AssertRefused(harness, null, ProbeLaunchRefusal.Missing);
        AssertRefused(harness, "", ProbeLaunchRefusal.Missing);
        AssertRefused(harness, absent, ProbeLaunchRefusal.Missing);
        Assert.False(Directory.Exists(absent));
    }

    /// <summary>A folder that already holds data is refused as shared; its files stay as they were and no claim is written.</summary>
    [Fact(DisplayName = "REQ-FN-056 LaunchFolderRefusesNonEmpty")]
    public void LaunchFolderRefusesNonEmpty()
    {
        var harness = Harness.Create("nonempty");

        var error = AssertRefused(harness, harness.Existing, ProbeLaunchRefusal.Shared);
        Assert.Contains("is not empty", error.Message, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Combine(harness.Existing, ProbeLaunchFolder.ClaimFileName)));
    }

    /// <summary>A second launch naming a folder a first launch already claimed is refused as shared.</summary>
    [Fact(DisplayName = "REQ-FN-056 LaunchFolderRefusesReuse")]
    public void LaunchFolderRefusesReuse()
    {
        var harness = Harness.Create("reuse");
        var fresh = harness.NewEmptyFolder("fresh");
        ProbeLaunchFolder.Open(fresh);
        harness.TakeSnapshot();

        var error = AssertRefused(harness, fresh, ProbeLaunchRefusal.Shared);
        Assert.Contains("already claimed", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// A claimed folder is named as claimed whatever else it holds and in whatever order the disk lists it.
    /// Linux (ext4) lists by a hash that differs per disk, so on GitHub's runner another entry came first and
    /// the refusal said "is not empty" (run 52748593993, 30 Dec 2026). Twenty more files make the claim file
    /// unlikely to be listed first on any disk.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-056 LaunchFolderReuseIsNamedInAnyListingOrder")]
    public void LaunchFolderReuseIsNamedInAnyListingOrder()
    {
        var harness = Harness.Create("reuseorder");
        var fresh = harness.NewEmptyFolder("fresh");
        ProbeLaunchFolder.Open(fresh);
        foreach (var number in Enumerable.Range(1, 20))
        {
            File.WriteAllText(Path.Combine(fresh, $"written-{number}.txt"), "written by the first launch");
        }

        harness.TakeSnapshot();

        var error = AssertRefused(harness, fresh, ProbeLaunchRefusal.Shared);
        Assert.Contains("already claimed", error.Message, StringComparison.Ordinal);
    }

    /// <summary>
    /// The launch folder itself is a symbolic link (to a folder holding data, and to an empty folder):
    /// refused as linked, and neither target is touched.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-056 LaunchFolderRefusesLinkedFolder")]
    public void LaunchFolderRefusesLinkedFolder()
    {
        var harness = Harness.Create("linked");
        var emptyTarget = harness.NewEmptyFolder("empty-target");
        var toData = Path.Combine(harness.Root, "link-to-data");
        var toEmpty = Path.Combine(harness.Root, "link-to-empty");
        Directory.CreateSymbolicLink(toData, harness.Existing);
        Directory.CreateSymbolicLink(toEmpty, emptyTarget);
        harness.TakeSnapshot();

        AssertRefused(harness, toData, ProbeLaunchRefusal.Linked);
        AssertRefused(harness, toEmpty, ProbeLaunchRefusal.Linked);
        Assert.Empty(Directory.EnumerateFileSystemEntries(emptyTarget));
    }

    /// <summary>A folder reached through a linked parent folder is refused as linked, and the real folder stays empty.</summary>
    [Fact(DisplayName = "REQ-FN-056 LaunchFolderRefusesLinkedParent")]
    public void LaunchFolderRefusesLinkedParent()
    {
        var harness = Harness.Create("linkedparent");
        var realParent = harness.NewEmptyFolder("real-parent");
        var realLeaf = Path.Combine(realParent, "leaf");
        Directory.CreateDirectory(realLeaf);
        var linkedParent = Path.Combine(harness.Root, "linked-parent");
        Directory.CreateSymbolicLink(linkedParent, realParent);
        harness.TakeSnapshot();

        AssertRefused(harness, Path.Combine(linkedParent, "leaf"), ProbeLaunchRefusal.Linked);
        Assert.Empty(Directory.EnumerateFileSystemEntries(realLeaf));
    }

    /// <summary>
    /// Folders outside <c>tests/.artifacts</c> (the repository's samples folder, which holds the probe;
    /// a sibling of <c>.artifacts</c>; <c>tests/.artifacts</c> itself) are refused as escaping.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-056 LaunchFolderRefusesOutsideArtifacts")]
    public void LaunchFolderRefusesOutsideArtifacts()
    {
        var harness = Harness.Create("outside");
        var repo = LibraryRepoFiles.Root();
        var samplesBefore = Directory.EnumerateFileSystemEntries(Path.Combine(repo, "samples")).Order().ToList();

        AssertRefused(harness, Path.Combine(repo, "samples"), ProbeLaunchRefusal.Escaping);
        AssertRefused(harness, Path.Combine(repo, "tests", "not-artifacts"), ProbeLaunchRefusal.Escaping);
        AssertRefused(harness, Path.Combine(repo, "tests", ".artifacts"), ProbeLaunchRefusal.Escaping);
        Assert.Equal(samplesBefore, Directory.EnumerateFileSystemEntries(Path.Combine(repo, "samples")).Order().ToList());
        Assert.False(Directory.Exists(Path.Combine(repo, "tests", "not-artifacts")));
    }

    /// <summary>
    /// Repair 1226-b, fault 2: a second, disposable tree with the same folder names
    /// (<c>other-project/tests/.artifacts/fresh</c>, fresh and empty) is not this project's
    /// <c>tests/.artifacts</c>, so it is refused as escaping; no claim file is written and the other
    /// tree's existing file is unchanged. Before the repair the nearest folder named <c>.artifacts</c>
    /// under a folder named <c>tests</c> was accepted wherever it was.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-056 LaunchFolderRefusesForeignTree")]
    public void LaunchFolderRefusesForeignTree()
    {
        var harness = Harness.Create("foreign");
        var foreignArtifacts = harness.NewEmptyFolder(Path.Combine("other-project", "tests", ".artifacts"));
        File.WriteAllText(Path.Combine(foreignArtifacts, "keep.txt"), "the other tree's file");
        var fresh = harness.NewEmptyFolder(Path.Combine("other-project", "tests", ".artifacts", "fresh"));
        harness.TakeSnapshot();

        AssertRefused(harness, fresh, ProbeLaunchRefusal.Escaping);
        Assert.Empty(Directory.EnumerateFileSystemEntries(fresh));
        Assert.Equal("the other tree's file", File.ReadAllText(Path.Combine(foreignArtifacts, "keep.txt")));
    }

    /// <summary>
    /// Repair 1226-b, fault 2: the same foreign tree reached through a linked parent folder inside this
    /// project's <c>tests/.artifacts</c> is refused as linked, and the foreign folder stays empty.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-056 LaunchFolderRefusesForeignTreeThroughLink")]
    public void LaunchFolderRefusesForeignTreeThroughLink()
    {
        var harness = Harness.Create("foreignlink");
        var foreignArtifacts = harness.NewEmptyFolder(Path.Combine("other-project", "tests", ".artifacts"));
        var fresh = harness.NewEmptyFolder(Path.Combine("other-project", "tests", ".artifacts", "fresh"));
        var link = Path.Combine(harness.Root, "linked-artifacts");
        Directory.CreateSymbolicLink(link, foreignArtifacts);
        harness.TakeSnapshot();

        AssertRefused(harness, Path.Combine(link, "fresh"), ProbeLaunchRefusal.Linked);
        Assert.Empty(Directory.EnumerateFileSystemEntries(fresh));
    }

    /// <summary>Paths that start inside the harness and climb out with <c>..</c> are refused as escaping.</summary>
    [Fact(DisplayName = "REQ-FN-056 LaunchFolderRefusesDotDotEscape")]
    public void LaunchFolderRefusesDotDotEscape()
    {
        var harness = Harness.Create("dotdot");
        var fresh = harness.NewEmptyFolder("fresh");
        harness.TakeSnapshot();

        AssertRefused(harness, Path.Combine(fresh, "..", "..", "..", "..", "samples"), ProbeLaunchRefusal.Escaping);
        AssertRefused(harness, Path.Combine(fresh, "..", "..", ".."), ProbeLaunchRefusal.Escaping);
        Assert.Empty(Directory.EnumerateFileSystemEntries(fresh));
    }

    /// <summary>An empty folder that is (or is inside) a shared app folder is refused as shared, with no claim written.</summary>
    [Fact(DisplayName = "REQ-FN-056 LaunchFolderRefusesSharedAppFolder")]
    public void LaunchFolderRefusesSharedAppFolder()
    {
        var harness = Harness.Create("shared");
        var appData = harness.NewEmptyFolder("app-data");
        harness.TakeSnapshot();

        var error = Assert.Throws<ProbeLaunchFolderException>(() => ProbeLaunchFolder.Open(appData, [appData]));
        Assert.Equal(ProbeLaunchRefusal.Shared, error.Reason);
        harness.AssertUnchanged();
    }

    /// <summary>
    /// A new empty folder under <c>tests/.artifacts</c> is accepted: the database folder, model cache,
    /// data root and result file all lie inside it, and the claim file is written.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-056 LaunchFolderAcceptsFreshFolder")]
    public void LaunchFolderAcceptsFreshFolder()
    {
        var harness = Harness.Create("accept");
        var fresh = harness.NewEmptyFolder("fresh");

        var folder = ProbeLaunchFolder.Open(fresh);

        var root = Path.GetFullPath(fresh);
        Assert.Equal(root, folder.Root);
        foreach (var inside in new[] { folder.DatabaseFolder, folder.ModelFolder, folder.DataFolder, folder.ResultFile })
        {
            Assert.StartsWith(root + Path.DirectorySeparatorChar, inside, StringComparison.Ordinal);
        }

        Assert.True(Directory.Exists(folder.DatabaseFolder) && Directory.Exists(folder.ModelFolder) && Directory.Exists(folder.DataFolder));
        Assert.True(File.Exists(Path.Combine(root, ProbeLaunchFolder.ClaimFileName)));
        Assert.Equal("probe-result.txt", Path.GetFileName(folder.ResultFile));
        harness.AssertExistingUntouched();
    }

    /// <summary>
    /// Android: each launch gets its own new folder under the app's data folder, and a linked app data
    /// folder is refused.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-056 SandboxLaunchFolderIsNewEachTime")]
    public void SandboxLaunchFolderIsNewEachTime()
    {
        var harness = Harness.Create("sandbox");
        var appData = harness.NewEmptyFolder("app-data");

        var first = ProbeLaunchFolder.CreateInSandbox(appData);
        var second = ProbeLaunchFolder.CreateInSandbox(appData);

        Assert.NotEqual(first.Root, second.Root);
        Assert.Equal(Path.Combine(Path.GetFullPath(appData), ProbeLaunchFolder.SandboxFolderName), Path.GetDirectoryName(first.Root));

        var linked = Path.Combine(harness.Root, "linked-app-data");
        Directory.CreateSymbolicLink(linked, appData);
        var error = Assert.Throws<ProbeLaunchFolderException>(() => ProbeLaunchFolder.CreateInSandbox(linked));
        Assert.Equal(ProbeLaunchRefusal.Linked, error.Reason);
    }

    private static ProbeLaunchFolderException AssertRefused(Harness harness, string? path, ProbeLaunchRefusal reason)
    {
        var error = Assert.Throws<ProbeLaunchFolderException>(() => ProbeLaunchFolder.Open(path));
        Assert.Equal(reason, error.Reason);
        harness.AssertUnchanged();
        return error;
    }

    /// <summary>An isolated folder holding data that must survive every refusal.</summary>
    private sealed class Harness
    {
        private readonly Dictionary<string, (byte[] Bytes, DateTime Modified)> existingFiles = [];
        private List<string> snapshot = [];

        private Harness(string root)
        {
            Root = root;
            Existing = Path.Combine(root, "existing");
            Directory.CreateDirectory(Existing);
            File.WriteAllBytes(Path.Combine(Existing, "keep.db"), [1, 2, 3, 4, 5]);
            File.WriteAllText(Path.Combine(Existing, "keep.txt"), "data that must survive");
            var stamp = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);
            foreach (var file in Directory.GetFiles(Existing))
            {
                File.SetLastWriteTimeUtc(file, stamp);
                existingFiles[file] = (File.ReadAllBytes(file), File.GetLastWriteTimeUtc(file));
            }

            TakeSnapshot();
        }

        public string Root { get; }

        public string Existing { get; }

        public static Harness Create(string name) => new(ScriptHarness.Create("launch-" + name).Root);

        public string NewEmptyFolder(string name)
        {
            var folder = Path.Combine(Root, name);
            Directory.CreateDirectory(folder);
            TakeSnapshot();
            return folder;
        }

        public void TakeSnapshot() => snapshot = List();

        public void AssertUnchanged()
        {
            AssertExistingUntouched();
            Assert.Equal(snapshot, List());
        }

        public void AssertExistingUntouched()
        {
            foreach (var (file, (bytes, modified)) in existingFiles)
            {
                Assert.Equal(bytes, File.ReadAllBytes(file));
                Assert.Equal(modified, File.GetLastWriteTimeUtc(file));
            }
        }

        private List<string> List() =>
            new DirectoryInfo(Root).EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 })
                .Where(info => !IsBelowLink(info))
                .Select(info => $"{Path.GetRelativePath(Root, info.FullName)} {(info is FileInfo file ? file.Length : -1)} {info.LastWriteTimeUtc:O}")
                .Order(StringComparer.Ordinal)
                .ToList();

        private bool IsBelowLink(FileSystemInfo info)
        {
            for (var parent = Path.GetDirectoryName(info.FullName); parent is not null && parent.Length > Root.Length; parent = Path.GetDirectoryName(parent))
            {
                if (new DirectoryInfo(parent).LinkTarget is not null)
                {
                    return true;
                }
            }

            return false;
        }
    }
}
