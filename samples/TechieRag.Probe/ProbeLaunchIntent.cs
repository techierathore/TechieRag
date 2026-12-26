namespace TechieRag.Probe;

/// <summary>
/// What an Android launch intent asks for, read from its boolean extras <c>autorun</c>,
/// <c>autorunlocal</c> and <c>allowdownload</c> (REQ-FN-057; repair 1226-b). An intent can ask for a test
/// run; it cannot grant the download on its own: <see cref="ProbeLaunch.Decide"/> allows the download
/// only when the bundled settings allow it too.
/// </summary>
/// <remarks>This type uses no MAUI types so the unit tests compile it directly.</remarks>
/// <param name="AutoRun">The extra <c>autorun</c>: press <b>Embed, store, search</b>.</param>
/// <param name="AutoRunLocal">The extra <c>autorunlocal</c>: press <b>Generate one sentence</b>.</param>
/// <param name="AllowDownload">The extra <c>allowdownload</c>: ask for the leave to download model files.</param>
public sealed record ProbeLaunchIntent(bool AutoRun, bool AutoRunLocal, bool AllowDownload)
{
    /// <summary>The intent extra that asks for the embed button.</summary>
    public const string AutoRunExtra = "autorun";

    /// <summary>The intent extra that asks for the local-model button.</summary>
    public const string AutoRunLocalExtra = "autorunlocal";

    /// <summary>The intent extra that asks for the leave to download model files.</summary>
    public const string AllowDownloadExtra = "allowdownload";

    /// <summary>Gets an intent with no extras: a manual launch from the launcher.</summary>
    public static ProbeLaunchIntent None { get; } = new(false, false, false);
}
