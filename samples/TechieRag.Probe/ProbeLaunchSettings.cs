using System.Text.Json;

namespace TechieRag.Probe;

/// <summary>
/// The probe's launch settings, the <c>Probe:Launch</c> section of its <c>appsettings.json</c>
/// (REQ-FN-056; repair 1226-b, 26 Dec 2026). The file is made at build time from the committed
/// <c>appsettings.json.in</c> template (every permission off) or, under <c>-p:ProbeProfile=ci</c>, from
/// <c>appsettings.ci.json.in</c>, and embedded as <see cref="ProbeLaunch.ResourceName"/>. The process
/// environment is never read.
/// </summary>
/// <remarks>This type uses no MAUI types so the unit tests compile it directly.</remarks>
/// <param name="AutoRun"><c>off</c>, <c>embed</c> (press <b>Embed, store, search</b>) or <c>local</c> (press <b>Generate one sentence</b>).</param>
/// <param name="LaunchFolder">The host folder a test launch on Windows, Mac Catalyst or iOS writes into; empty for none.</param>
/// <param name="AllowModelDownload">Whether a test launch may download missing model files.</param>
public sealed record ProbeLaunchSettings(string AutoRun, string LaunchFolder, bool AllowModelDownload)
{
    /// <summary>The settings section that holds the launch settings.</summary>
    public const string SectionPath = "Probe:Launch";

    /// <summary>The settings key of the auto-run mode.</summary>
    public const string AutoRunKey = "AutoRun";

    /// <summary>The settings key of the host launch folder.</summary>
    public const string LaunchFolderKey = "LaunchFolder";

    /// <summary>The settings key of the leave to download model files.</summary>
    public const string AllowModelDownloadKey = "AllowModelDownload";

    /// <summary>
    /// Reads the launch settings from the text of an <c>appsettings.json</c>. Every one of the three keys
    /// must be present with its type; an unknown or repeated key in <c>Probe:Launch</c>, or an auto-run
    /// mode other than <c>off</c>, <c>embed</c> or <c>local</c>, is refused.
    /// </summary>
    /// <param name="json">The file's text; null when the bundled file is missing.</param>
    /// <returns>The settings.</returns>
    /// <exception cref="ProbeLaunchSettingsException">The text is missing, malformed or of the wrong shape.</exception>
    public static ProbeLaunchSettings Parse(string? json)
    {
        if (json is null)
        {
            throw new ProbeLaunchSettingsException("the bundled appsettings.json is missing; build the probe so it is made from appsettings.json.in");
        }

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
        }
        catch (JsonException exception)
        {
            throw new ProbeLaunchSettingsException("appsettings.json is not valid JSON: " + exception.Message);
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("Probe", out var probe) || probe.ValueKind != JsonValueKind.Object
                || !probe.TryGetProperty("Launch", out var launch) || launch.ValueKind != JsonValueKind.Object)
            {
                throw new ProbeLaunchSettingsException($"appsettings.json has no {SectionPath} object");
            }

            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in launch.EnumerateObject())
            {
                if (property.Name is not (AutoRunKey or LaunchFolderKey or AllowModelDownloadKey))
                {
                    throw new ProbeLaunchSettingsException($"{SectionPath} has an unknown key '{property.Name}'");
                }

                if (!seen.Add(property.Name))
                {
                    throw new ProbeLaunchSettingsException($"{SectionPath}:{property.Name} appears more than once");
                }
            }

            var autoRun = ReadString(launch, AutoRunKey);
            if (autoRun is not (ProbeLaunch.AutoRunOffValue or ProbeLaunch.AutoRunEmbedValue or ProbeLaunch.AutoRunLocalValue))
            {
                throw new ProbeLaunchSettingsException($"{SectionPath}:{AutoRunKey} is '{autoRun}'; use off, embed or local");
            }

            var launchFolder = ReadString(launch, LaunchFolderKey);
            if (!launch.TryGetProperty(AllowModelDownloadKey, out var allow) || allow.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            {
                throw new ProbeLaunchSettingsException($"{SectionPath}:{AllowModelDownloadKey} must be true or false");
            }

            return new ProbeLaunchSettings(autoRun, launchFolder, allow.GetBoolean());
        }
    }

    private static string ReadString(JsonElement launch, string key) =>
        launch.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()!
            : throw new ProbeLaunchSettingsException($"{SectionPath}:{key} must be a string");
}
