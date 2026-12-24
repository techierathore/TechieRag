using System.Text.Json;

namespace TechieRag.Tests;

/// <summary>
/// Reads a test setting from the test settings file, never from an environment variable.
/// </summary>
/// <remarks>
/// <para>The values come from <c>tests/verify/testsettings.json</c> with the git-ignored
/// <c>tests/verify/testsettings.Local.json</c> laid over it; the Local file holds this machine's values and every
/// secret. A key is a colon path, for example <c>Live:TechieRagLiveNetworkTests</c>, as .NET configuration
/// writes it.</para>
/// <para>Shared by the three test projects (linked into TechieRag.Agents.Tests and TechieRag.Local.Tests).</para>
/// </remarks>
public static class TestSettings
{
    private static readonly Lazy<IReadOnlyList<JsonElement>> Files = new(ReadFiles);

    /// <summary>Gets a setting, the Local file winning.</summary>
    /// <param name="key">The colon path, for example <c>Live:TechieRagLiveNetworkTests</c>.</param>
    /// <returns>The trimmed text, or null when neither file sets a non-empty value.</returns>
    public static string? Get(string key)
    {
        foreach (var file in Files.Value)
        {
            if (Find(file, key) is { Length: > 0 } value)
            {
                return value;
            }
        }

        return null;
    }

    /// <summary>Gets whether an opt-in setting is switched on: set, and not <c>0</c> or <c>false</c>.</summary>
    /// <param name="key">The colon path.</param>
    /// <returns>True when switched on.</returns>
    public static bool IsOn(string key) =>
        Get(key) is { } value
        && !value.Equals("0", StringComparison.Ordinal)
        && !value.Equals("false", StringComparison.OrdinalIgnoreCase);

    private static string? Find(JsonElement node, string key)
    {
        foreach (var part in key.Split(':'))
        {
            if (node.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var match = node.EnumerateObject().FirstOrDefault(p => p.Name.Equals(part, StringComparison.OrdinalIgnoreCase));
            if (match.Value.ValueKind == JsonValueKind.Undefined)
            {
                return null;
            }

            node = match.Value;
        }

        return node.ValueKind switch
        {
            JsonValueKind.String => node.GetString()?.Trim(),
            JsonValueKind.Number or JsonValueKind.True or JsonValueKind.False => node.GetRawText(),
            _ => null
        };
    }

    /// <summary>Reads the Local file, then the committed file, from the repository's tests/verify folder.</summary>
    private static IReadOnlyList<JsonElement> ReadFiles()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "TechieRag.slnx")))
        {
            folder = folder.Parent;
        }

        if (folder is null)
        {
            return [];
        }

        var files = new List<JsonElement>();
        foreach (var name in new[] { "testsettings.Local.json", "testsettings.json" })
        {
            var path = Path.Combine(folder.FullName, "tests", "verify", name);
            if (File.Exists(path))
            {
                using var document = JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions
                {
                    CommentHandling = JsonCommentHandling.Skip,
                    AllowTrailingCommas = true
                });
                files.Add(document.RootElement.Clone());
            }
        }

        return files;
    }
}
