namespace TechieRag.Probe;

/// <summary>
/// How the probe was launched: whether it presses one of its buttons once the page appears, where a
/// test launch writes, and whether it may download model files (REQ-FN-056, REQ-FN-057, REQ-FN-059).
/// </summary>
/// <remarks>
/// <para><b>Settings, never the environment (repair 1226-b, 26 Dec 2026).</b> Every launch setting lives
/// in the <c>Probe:Launch</c> section of the probe's <c>appsettings.json</c>, embedded in the app as
/// <see cref="ResourceName"/> (see <see cref="ProbeLaunchSettings"/>). A build makes that file from the
/// committed <c>appsettings.json.in</c> when it is missing, with every permission off:
/// <c>AutoRun</c> <see cref="AutoRunOffValue"/>, <c>LaunchFolder</c> empty, <c>AllowModelDownload</c>
/// false. <c>-p:ProbeProfile=ci</c> embeds the separate CI profile (<c>appsettings.ci.json</c>) instead;
/// only CI's Android build asks for it. The process environment is not read.</para>
/// <para><b>Unattended runs.</b> On Windows, Mac Catalyst and iOS set <c>AutoRun</c> to
/// <see cref="AutoRunEmbedValue"/> to press <b>Embed, store, search</b>, or to
/// <see cref="AutoRunLocalValue"/> to press <b>Generate one sentence</b> (REQ-FN-059), and name a new
/// empty folder under this project's <c>tests/.artifacts</c> in <c>LaunchFolder</c>; then rebuild, since
/// the file is embedded. On Android start the activity with the boolean extra <c>autorun</c> or
/// <c>autorunlocal</c> (<c>adb shell am start -n … --ez autorunlocal true</c>); the activity hands every
/// intent, a new one in the same process included, to <see cref="Apply"/>. The result line is written
/// to the console (logcat on Android) prefixed <see cref="ResultPrefix"/>, and to
/// <c>probe-result.txt</c> in the launch folder.</para>
/// <para><b>Test launches.</b> A launch with auto-run on or a launch folder named is a test launch: it
/// writes only into its own launch folder (<see cref="ProbeLaunchFolder"/>; Android: a fresh folder in
/// the app's own storage) and is offline unless <c>AllowModelDownload</c> is true. On Android the intent
/// must also ask with the extra <c>allowdownload</c>; an intent alone cannot grant the download. A test
/// launch whose settings are missing, malformed or inconsistent is refused before anything is written.
/// Only a genuine manual launch with no test request keeps the app data folder and the download on
/// first use.</para>
/// <para>Auto-run presses the button only. A first local-model run still shows the model's terms
/// dialog and waits for <b>Accept</b> (REQ-RAG-062); an unattended run answers it through the app's
/// own window (AutomationId-level automation), never by skipping it.</para>
/// <para>This type uses no MAUI types so the unit tests compile it directly.</para>
/// </remarks>
public static class ProbeLaunch
{
    /// <summary>The logical name the probe's <c>appsettings.json</c> is embedded under.</summary>
    public const string ResourceName = "TechieRag.Probe.appsettings.json";

    /// <summary>The <c>AutoRun</c> value that presses no button.</summary>
    public const string AutoRunOffValue = "off";

    /// <summary>The <c>AutoRun</c> value that presses the embed button.</summary>
    public const string AutoRunEmbedValue = "embed";

    /// <summary>The <c>AutoRun</c> value that presses the local-model button.</summary>
    public const string AutoRunLocalValue = "local";

    /// <summary>The settings key that lets a test launch download missing model files; false unless set.</summary>
    public const string AllowModelDownloadSetting = ProbeLaunchSettings.SectionPath + ":" + ProbeLaunchSettings.AllowModelDownloadKey;

    /// <summary>The prefix of the result line an unattended run greps for.</summary>
    public const string ResultPrefix = "TECHIERAG_PROBE_RESULT:";

    private static ProbeLaunchDecision current =
        ProbeLaunchDecision.Refused("the launch settings have not been read yet", usesSandbox: false);

    /// <summary>Raised after <see cref="Apply"/> replaced the launch decision (Android: a new intent in the same process).</summary>
    public static event EventHandler? Applied;

    /// <summary>Gets the decision for the current launch.</summary>
    public static ProbeLaunchDecision Current => Volatile.Read(ref current);

    /// <summary>Gets whether the embed button is pressed automatically.</summary>
    public static bool AutoRun => Current.AutoRun;

    /// <summary>Gets whether the local-model button is pressed automatically.</summary>
    public static bool AutoRunLocal => Current.AutoRunLocal;

    /// <summary>Gets whether this test launch may download missing model files.</summary>
    public static bool AllowModelDownload => Current.AllowModelDownload;

    /// <summary>Gets whether this is a test launch: auto-run is on, a launch folder is named, or the settings could not be read.</summary>
    public static bool IsTestLaunch => Current.IsTestLaunch;

    /// <summary>Gets whether a test launch must stay offline.</summary>
    public static bool IsOfflineTestLaunch => Current.IsOfflineTestLaunch;

    /// <summary>Gets why the current launch is refused, or null.</summary>
    public static string? Refusal => Current.Refusal;

    /// <summary>
    /// Works out the current launch afresh and replaces every earlier value, so nothing a previous launch
    /// was allowed survives into this one.
    /// </summary>
    /// <param name="settingsJson">The bundled <c>appsettings.json</c> (<see cref="ReadBundledSettings"/>); null when missing.</param>
    /// <param name="intent">Android: what the launch intent asks for. Null on the other heads.</param>
    /// <returns>The new decision.</returns>
    public static ProbeLaunchDecision Apply(string? settingsJson, ProbeLaunchIntent? intent)
    {
        var decision = Decide(settingsJson, intent);
        Volatile.Write(ref current, decision);
        Applied?.Invoke(null, EventArgs.Empty);
        return decision;
    }

    /// <summary>
    /// Decides what a launch may do. Every permission starts off. Settings that are missing, malformed
    /// or inconsistent refuse the launch: a test launch on Windows, Mac Catalyst or iOS without a launch
    /// folder, or an Android launch naming a host launch folder.
    /// </summary>
    /// <param name="settingsJson">The <c>appsettings.json</c> text; null when missing.</param>
    /// <param name="intent">Android: what the launch intent asks for. Null on the other heads.</param>
    /// <returns>The decision.</returns>
    public static ProbeLaunchDecision Decide(string? settingsJson, ProbeLaunchIntent? intent)
    {
        var android = intent is not null;
        ProbeLaunchSettings settings;
        try
        {
            settings = ProbeLaunchSettings.Parse(settingsJson);
        }
        catch (ProbeLaunchSettingsException exception)
        {
            return ProbeLaunchDecision.Refused("launch settings: " + exception.Message, android);
        }

        var autoRun = settings.AutoRun == AutoRunEmbedValue || (intent?.AutoRun ?? false);
        var autoRunLocal = settings.AutoRun == AutoRunLocalValue || (intent?.AutoRunLocal ?? false);
        if (android)
        {
            if (settings.LaunchFolder.Length > 0)
            {
                return ProbeLaunchDecision.Refused(
                    $"launch settings: {ProbeLaunchSettings.SectionPath}:{ProbeLaunchSettings.LaunchFolderKey} must be empty on Android, whose launches stay in the app's own storage",
                    android);
            }

            var testLaunch = autoRun || autoRunLocal;

            // Both must agree: the bundled settings allow the download and this very intent asks for it.
            var download = testLaunch && settings.AllowModelDownload && intent!.AllowDownload;
            return new ProbeLaunchDecision(autoRun, autoRunLocal, download, string.Empty, testLaunch, true, null);
        }

        var isTest = autoRun || autoRunLocal || settings.LaunchFolder.Length > 0;
        if (isTest && string.IsNullOrWhiteSpace(settings.LaunchFolder))
        {
            return ProbeLaunchDecision.Refused(
                $"launch settings: {ProbeLaunchSettings.SectionPath}:{ProbeLaunchSettings.AutoRunKey} is '{settings.AutoRun}' but {ProbeLaunchSettings.LaunchFolderKey} names no folder; name a new empty folder under this project's tests/.artifacts",
                android);
        }

        return new ProbeLaunchDecision(autoRun, autoRunLocal, isTest && settings.AllowModelDownload, settings.LaunchFolder, isTest, false, null);
    }

    /// <summary>
    /// Opens where a launch writes, before anything else touches the disk. A refused launch returns its
    /// reason with nothing written; a manual launch returns neither folder nor refusal (the app's normal
    /// storage); a test launch claims its own folder.
    /// </summary>
    /// <param name="decision">The launch decision.</param>
    /// <param name="appDataFolder">The app's own data folder (Android: where the per-launch sandbox folder goes).</param>
    /// <param name="sharedFolders">App folders a host launch folder must never be or lie inside.</param>
    /// <param name="artifactsRoot">The <c>tests/.artifacts</c> root to bind host folders to; null for this project's own (the probe's).</param>
    /// <returns>Where the launch writes.</returns>
    public static ProbeLaunchStart OpenStorage(ProbeLaunchDecision decision, string? appDataFolder, IReadOnlyList<string> sharedFolders, string? artifactsRoot = null)
    {
        ArgumentNullException.ThrowIfNull(decision);
        if (decision.Refusal is not null)
        {
            return new ProbeLaunchStart(null, decision.Refusal);
        }

        if (!decision.IsTestLaunch)
        {
            return new ProbeLaunchStart(null, null);
        }

        try
        {
            var folder = decision.UsesSandbox
                ? ProbeLaunchFolder.CreateInSandbox(appDataFolder)
                : artifactsRoot is null
                    ? ProbeLaunchFolder.Open(decision.LaunchFolder, sharedFolders)
                    : ProbeLaunchFolder.OpenUnder(artifactsRoot, decision.LaunchFolder, sharedFolders);
            return new ProbeLaunchStart(folder, null);
        }
        catch (ProbeLaunchFolderException exception)
        {
            return new ProbeLaunchStart(null, exception.Message);
        }
    }

    /// <summary>Reads the <c>appsettings.json</c> embedded in the probe as <see cref="ResourceName"/>.</summary>
    /// <returns>The text, or null when the app carries none.</returns>
    public static string? ReadBundledSettings()
    {
        using var stream = typeof(ProbeLaunch).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null)
        {
            return null;
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
