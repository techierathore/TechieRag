namespace TechieRag.Probe;

/// <summary>
/// Thrown by an offline test launch when model files are missing; no request was made (REQ-FN-056).
/// </summary>
public sealed class ProbeModelMissingException : InvalidOperationException
{
    /// <summary>Creates the exception.</summary>
    /// <param name="modelName">The model.</param>
    /// <param name="directory">The folder the files were looked for in.</param>
    /// <param name="missing">One entry per missing or short file.</param>
    public ProbeModelMissingException(string modelName, string directory, IReadOnlyList<string> missing)
        : base($"offline test launch: model {modelName} is missing {missing.Count} file(s) in {directory}: {string.Join(", ", missing)}. "
            + $"Nothing was requested. Set {ProbeLaunch.AllowModelDownloadSetting} to true in appsettings.json to allow the download.")
    {
        ModelName = modelName;
        Directory = directory;
        MissingFiles = missing;
    }

    /// <summary>Gets the model.</summary>
    public string ModelName { get; }

    /// <summary>Gets the folder the files were looked for in.</summary>
    public string Directory { get; }

    /// <summary>Gets one entry per missing or short file, for example <c>model.onnx (missing)</c>.</summary>
    public IReadOnlyList<string> MissingFiles { get; }
}
