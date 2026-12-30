using System.Reflection;

namespace TechieRag.Probe;

/// <summary>
/// The one folder a test launch of the probe writes into: its database, side files, result line,
/// model cache and TechieRag data (REQ-FN-056; repair job 1, owner fault 1 of 26 Dec 2026).
/// </summary>
/// <remarks>
/// <para><b>Why.</b> On 26 Dec 2026 a test launch on the Mac wrote <c>probe.db</c>,
/// <c>probe-result.txt</c> and <c>data/Smoke</c> into the owner's Library folder: the probe used the
/// shared app data folder and cleared a database with a fixed name there. A test launch now gets a
/// fresh folder of its own, and every destination is checked before anything is written or cleared.</para>
/// <para><b>Bound to this project (repair 1226-b, fault 2).</b> The accepted root is this project's own
/// <c>tests/.artifacts</c>, established independently of the folder asked for: the build stamps the
/// repository root into the assembly as <see cref="RepoRootMetadataKey"/> metadata, and that root must
/// hold <c>TechieRag.slnx</c> and be reached through no symbolic link. A folder whose nearest
/// <c>tests/.artifacts</c> is any other one (a second tree with the same folder names) is refused.</para>
/// <para><b>Rules.</b> <see cref="Open"/> refuses a folder that is missing, not strictly inside this
/// project's <c>tests/.artifacts</c> (also after <c>..</c> is resolved), reached through a symbolic link
/// (the folder or any folder between it and <c>tests</c>), already in use, or a shared app folder. On
/// success it writes a claim file, so a second launch naming the same folder is refused as shared.</para>
/// <para>This type uses no MAUI types so the unit tests compile it directly.</para>
/// </remarks>
public sealed class ProbeLaunchFolder
{
    /// <summary>The assembly metadata key whose value is the repository root, stamped at build time.</summary>
    public const string RepoRootMetadataKey = "TechieRagRepoRoot";

    /// <summary>The file that marks the repository root.</summary>
    public const string RepoMarkerFileName = "TechieRag.slnx";

    /// <summary>The claim file written into an accepted folder.</summary>
    public const string ClaimFileName = ".probe-launch-claim";

    /// <summary>The result file's name.</summary>
    public const string ResultFileName = "probe-result.txt";

    /// <summary>The folder under an Android app's own data folder that holds one folder per launch.</summary>
    public const string SandboxFolderName = "probe-launches";

    private ProbeLaunchFolder(string root)
    {
        Root = root;
        DatabaseFolder = System.IO.Path.Combine(root, "db");
        ModelFolder = System.IO.Path.Combine(root, "models");
        DataFolder = System.IO.Path.Combine(root, "data");
        ResultFile = System.IO.Path.Combine(root, ResultFileName);
    }

    /// <summary>Gets the accepted launch folder (absolute).</summary>
    public string Root { get; }

    /// <summary>Gets the folder for <c>probe.db</c> and its side files.</summary>
    public string DatabaseFolder { get; }

    /// <summary>Gets the model cache, given to <c>ModelRoot.Set</c>.</summary>
    public string ModelFolder { get; }

    /// <summary>Gets the TechieRag data root (one folder per app name), given to <c>DataRoot.Set</c>.</summary>
    public string DataFolder { get; }

    /// <summary>Gets the result file.</summary>
    public string ResultFile { get; }

    /// <summary>
    /// Checks a launch folder against this project's own <c>tests/.artifacts</c> and claims it; nothing
    /// is written before every check passed.
    /// </summary>
    /// <param name="path">The folder, normally the <c>Probe:Launch:LaunchFolder</c> setting.</param>
    /// <param name="sharedFolders">App folders a launch must never use (the app data folder, the default model and data roots).</param>
    /// <returns>The claimed folder, its sub-folders created.</returns>
    /// <exception cref="ProbeLaunchFolderException">The folder is missing, escaping, linked or shared, or this project's root cannot be established.</exception>
    public static ProbeLaunchFolder Open(string? path, IEnumerable<string>? sharedFolders = null)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            throw MissingName(path);
        }

        var root = ProjectArtifactsRoot()
            ?? throw new ProbeLaunchFolderException(ProbeLaunchRefusal.Escaping, path, "this project's tests/.artifacts could not be established (no repository root with TechieRag.slnx, reached through no link, was stamped into the app)");
        return OpenUnder(root, path, sharedFolders);
    }

    /// <summary>
    /// Checks a launch folder against a given <c>tests/.artifacts</c> root and claims it: the folder's
    /// nearest <c>tests/.artifacts</c> must be that root, and no folder from the root's <c>tests</c>
    /// folder down to it may be a link. Nothing is written before every check passed.
    /// </summary>
    /// <param name="artifactsRoot">The only <c>tests/.artifacts</c> folder accepted.</param>
    /// <param name="path">The folder.</param>
    /// <param name="sharedFolders">App folders a launch must never use.</param>
    /// <returns>The claimed folder, its sub-folders created.</returns>
    /// <exception cref="ProbeLaunchFolderException">The folder is missing, escaping, linked or shared.</exception>
    public static ProbeLaunchFolder OpenUnder(string artifactsRoot, string? path, IEnumerable<string>? sharedFolders = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(artifactsRoot);
        if (string.IsNullOrWhiteSpace(path))
        {
            throw MissingName(path);
        }

        var root = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(artifactsRoot));
        var full = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(path));
        var anchor = FindArtifactsAnchor(full);
        if (anchor is null || string.Equals(anchor, full, StringComparison.Ordinal))
        {
            throw new ProbeLaunchFolderException(ProbeLaunchRefusal.Escaping, path, $"{full} is not strictly inside a tests/.artifacts folder");
        }

        if (!string.Equals(anchor, root, StringComparison.Ordinal))
        {
            throw new ProbeLaunchFolderException(ProbeLaunchRefusal.Escaping, path, $"{full} lies in {anchor}, not in this project's {root}");
        }

        if (!Directory.Exists(full))
        {
            throw new ProbeLaunchFolderException(ProbeLaunchRefusal.Missing, path, $"{full} does not exist; create a new empty folder first");
        }

        var testsFolder = Directory.GetParent(anchor)!.FullName;
        var linked = FindLink(testsFolder, full);
        if (linked is not null)
        {
            throw new ProbeLaunchFolderException(ProbeLaunchRefusal.Linked, path, $"{linked} is a symbolic link or reparse point");
        }

        foreach (var shared in sharedFolders ?? [])
        {
            if (!string.IsNullOrWhiteSpace(shared) && IsSameOrInside(full, shared))
            {
                throw new ProbeLaunchFolderException(ProbeLaunchRefusal.Shared, path, $"{full} is the shared app folder {shared}");
            }
        }

        return Claim(full, path);
    }

    /// <summary>
    /// Establishes this project's <c>tests/.artifacts</c> from the repository root stamped into the
    /// assembly at build time (<see cref="RepoRootMetadataKey"/>), never from a requested path. The root
    /// must hold <see cref="RepoMarkerFileName"/>, and neither it nor any folder above it, nor
    /// <c>tests</c> or <c>tests/.artifacts</c>, may be a link.
    /// </summary>
    /// <returns>The absolute <c>tests/.artifacts</c> folder, or null when it cannot be established (on a device, for example).</returns>
    public static string? ProjectArtifactsRoot()
    {
        var stamped = typeof(ProbeLaunchFolder).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .Where(attribute => attribute.Key == RepoRootMetadataKey)
            .Select(attribute => attribute.Value)
            .FirstOrDefault();
        if (string.IsNullOrWhiteSpace(stamped) || !System.IO.Path.IsPathFullyQualified(stamped))
        {
            return null;
        }

        var repo = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(stamped));
        var artifacts = System.IO.Path.Combine(repo, "tests", ".artifacts");
        if (!File.Exists(System.IO.Path.Combine(repo, RepoMarkerFileName)) || !Directory.Exists(artifacts))
        {
            return null;
        }

        for (var current = new DirectoryInfo(artifacts); current is not null; current = current.Parent)
        {
            if (IsLink(current.FullName))
            {
                return null;
            }
        }

        return artifacts;
    }

    /// <summary>
    /// Creates and claims a new folder under an Android app's own data folder. The emulator's app
    /// sandbox is the device's storage, not the host's, so <c>tests/.artifacts</c> cannot be named there;
    /// a fresh uniquely named folder per launch keeps launches apart all the same.
    /// </summary>
    /// <param name="appDataFolder">The app's own data folder on the device.</param>
    /// <returns>The claimed folder, its sub-folders created.</returns>
    /// <exception cref="ProbeLaunchFolderException">The data folder is missing or linked, or the new folder already exists.</exception>
    public static ProbeLaunchFolder CreateInSandbox(string? appDataFolder)
    {
        if (string.IsNullOrWhiteSpace(appDataFolder) || !Directory.Exists(appDataFolder))
        {
            throw new ProbeLaunchFolderException(ProbeLaunchRefusal.Missing, appDataFolder, "the app data folder does not exist");
        }

        var appData = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(appDataFolder));
        var launches = System.IO.Path.Combine(appData, SandboxFolderName);
        var leaf = System.IO.Path.Combine(launches, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..8]);
        if (IsLink(appData) || (Directory.Exists(launches) && IsLink(launches)))
        {
            throw new ProbeLaunchFolderException(ProbeLaunchRefusal.Linked, appDataFolder, $"{appData} or {launches} is a symbolic link or reparse point");
        }

        if (Directory.Exists(leaf) || File.Exists(leaf))
        {
            throw new ProbeLaunchFolderException(ProbeLaunchRefusal.Shared, leaf, "the new launch folder already exists");
        }

        Directory.CreateDirectory(leaf);
        return Claim(leaf, leaf);
    }

    private static ProbeLaunchFolderException MissingName(string? path) =>
        new(ProbeLaunchRefusal.Missing, path, "no launch folder was named; set Probe:Launch:LaunchFolder in appsettings.json to a new empty folder under this project's tests/.artifacts");

    /// <summary>Finds the nearest folder named <c>.artifacts</c> whose parent is named <c>tests</c>, at or above a path.</summary>
    /// <param name="full">An absolute path.</param>
    /// <returns>The anchor folder, or null.</returns>
    private static string? FindArtifactsAnchor(string full)
    {
        for (var current = new DirectoryInfo(full); current is not null; current = current.Parent)
        {
            if (current.Name == ".artifacts" && current.Parent?.Name == "tests")
            {
                return System.IO.Path.TrimEndingDirectorySeparator(current.FullName);
            }
        }

        return null;
    }

    /// <summary>Returns the first folder from <paramref name="top"/> down to <paramref name="leaf"/> that is a link.</summary>
    /// <param name="top">The highest folder checked.</param>
    /// <param name="leaf">The launch folder, inside <paramref name="top"/>.</param>
    /// <returns>The linked folder, or null.</returns>
    private static string? FindLink(string top, string leaf)
    {
        var chain = new List<string>();
        for (var current = new DirectoryInfo(leaf); current is not null; current = current.Parent)
        {
            chain.Add(System.IO.Path.TrimEndingDirectorySeparator(current.FullName));
            if (string.Equals(chain[^1], System.IO.Path.TrimEndingDirectorySeparator(top), StringComparison.Ordinal))
            {
                break;
            }
        }

        chain.Reverse();
        return chain.FirstOrDefault(IsLink);
    }

    /// <summary>Whether a folder is a symbolic link or a reparse point.</summary>
    /// <param name="folder">The folder.</param>
    /// <returns><see langword="true"/> for a link.</returns>
    private static bool IsLink(string folder)
    {
        var info = new DirectoryInfo(folder);
        return info.LinkTarget is not null || info.Attributes.HasFlag(FileAttributes.ReparsePoint);
    }

    /// <summary>Whether <paramref name="path"/> is <paramref name="folder"/> or inside it.</summary>
    /// <param name="path">An absolute path.</param>
    /// <param name="folder">A folder.</param>
    /// <returns><see langword="true"/> when it is the same folder or below it.</returns>
    private static bool IsSameOrInside(string path, string folder)
    {
        var parent = System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(folder));
        return string.Equals(path, parent, StringComparison.OrdinalIgnoreCase)
            || path.StartsWith(parent + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Refuses a folder that holds anything, then writes the claim file and creates the sub-folders.</summary>
    /// <param name="full">The absolute folder.</param>
    /// <param name="given">The folder as given, for messages.</param>
    /// <returns>The claimed folder.</returns>
    private static ProbeLaunchFolder Claim(string full, string given)
    {
        // Every name is read: a disk lists a folder in its own order (Linux ext4 by a hash that differs per disk),
        // so the claim file need not come first.
        var existing = Directory.EnumerateFileSystemEntries(full).Select(System.IO.Path.GetFileName).ToList();
        if (existing.Count > 0)
        {
            var detail = existing.Contains(ClaimFileName)
                ? $"{full} was already claimed by another launch"
                : $"{full} is not empty (it holds {existing[0]}); use a new empty folder";
            throw new ProbeLaunchFolderException(ProbeLaunchRefusal.Shared, given, detail);
        }

        try
        {
            using var claim = new FileStream(System.IO.Path.Combine(full, ClaimFileName), FileMode.CreateNew, FileAccess.Write);
            using var writer = new StreamWriter(claim);
            writer.WriteLine($"claimed {DateTime.UtcNow:O} by process {Environment.ProcessId}");
        }
        catch (IOException exception) when (File.Exists(System.IO.Path.Combine(full, ClaimFileName)))
        {
            throw new ProbeLaunchFolderException(ProbeLaunchRefusal.Shared, given, $"{full} was claimed by another launch at the same moment ({exception.Message})");
        }

        var folder = new ProbeLaunchFolder(full);
        Directory.CreateDirectory(folder.DatabaseFolder);
        Directory.CreateDirectory(folder.ModelFolder);
        Directory.CreateDirectory(folder.DataFolder);
        return folder;
    }
}
