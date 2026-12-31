using TechieRag.Embedded;

namespace TechieRag.Probe;

/// <summary>
/// Keeps an offline test launch offline: names every missing model file and refuses before any
/// request (REQ-FN-056; repair job 1, owner fault 2 of 26 Dec 2026).
/// </summary>
/// <remarks>
/// <para><c>EmbeddedEmbeddingProvider.InitializeAsync</c> downloads every missing file. The probe
/// calls this gate first on a test launch whose launch settings do not allow the download
/// (<see cref="ProbeLaunch.AllowModelDownloadSetting"/> in <c>appsettings.json</c>; repair 1226-b).</para>
/// <para>The folder checked is <see cref="EmbeddedModel.GetModelDirectory"/>, the model root's folder.
/// Not <see cref="EmbeddedModel.GetLoadDirectory"/>: that also answers with a folder an earlier load in
/// this process used, which the download step does not consult, so a gate passed on it could still
/// download. A complete copy left beside the assembly by an older version is not counted either, so
/// the gate may refuse where the provider would have loaded that copy; refusing is the safe side.</para>
/// <para>This type uses no MAUI types so the unit tests compile it directly.</para>
/// </remarks>
public static class ProbeModelGate
{
    /// <summary>Lists the files that are missing from a folder or shorter than expected.</summary>
    /// <param name="directory">The model folder.</param>
    /// <param name="files">The model's files.</param>
    /// <returns>One entry per missing or short file, for example <c>model.onnx (missing)</c>; empty when complete.</returns>
    public static IReadOnlyList<string> FindMissing(string directory, IReadOnlyList<ModelDownloadFile> files)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);
        ArgumentNullException.ThrowIfNull(files);
        var missing = new List<string>();
        foreach (var file in files)
        {
            var info = new FileInfo(Path.Combine(directory, file.FileName));
            if (!info.Exists)
            {
                missing.Add($"{file.FileName} (missing)");
            }
            else if (info.Length != file.ExpectedBytes)
            {
                missing.Add($"{file.FileName} ({info.Length} of {file.ExpectedBytes} bytes)");
            }
        }

        return missing;
    }

    /// <summary>Throws, before any request, when a model's files are not all in the model root.</summary>
    /// <param name="model">The model the probe is about to load.</param>
    /// <exception cref="ProbeModelMissingException">A file is missing or short.</exception>
    public static void EnsureOnDisk(EmbeddedModel model)
    {
        ArgumentNullException.ThrowIfNull(model);
        var directory = model.GetModelDirectory();
        var missing = FindMissing(directory, model.GetDownloadFiles());
        if (missing.Count > 0)
        {
            throw new ProbeModelMissingException(model.Name, directory, missing);
        }
    }
}
