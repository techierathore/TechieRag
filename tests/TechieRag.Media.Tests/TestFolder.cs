namespace TechieRag.Media.Tests;

/// <summary>Where the media tests keep what they make: under tests/.artifacts of the repository.</summary>
internal static class TestFolder
{
    /// <summary>Gets the repository root.</summary>
    public static string Root { get; } = FindRoot();

    /// <summary>Makes a fresh folder under tests/.artifacts.</summary>
    /// <param name="group">The group folder.</param>
    public static string New(string group) =>
        Directory.CreateDirectory(Path.Combine(Root, "tests", ".artifacts", group, Guid.NewGuid().ToString("N")[..12])).FullName;

    /// <summary>Gets a path under the repository root, or the path itself when it is already absolute.</summary>
    public static string Full(string path) => Path.GetFullPath(path, Root);

    private static string FindRoot()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "TechieRag.slnx")))
        {
            folder = folder.Parent;
        }

        return folder?.FullName ?? AppContext.BaseDirectory;
    }
}
