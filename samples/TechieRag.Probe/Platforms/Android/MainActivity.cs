using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;

namespace TechieRag.Probe;

/// <summary>
/// Android head's activity. The boolean intent extra <c>autorun</c> presses the probe's button once
/// the page appears (REQ-FN-057, the CI emulator run); <c>autorunlocal</c> presses the local-model
/// button (REQ-FN-059). <c>allowdownload</c> asks for the leave to download missing model files; it is
/// granted only when the bundled <c>appsettings.json</c> allows the download too, so an intent alone
/// never grants it. The Java name is fixed so
/// <c>adb shell am start -n com.techierathore.techierag.probe/.MainActivity</c> is stable.
/// </summary>
/// <remarks>
/// Repair 1226-b (26 Dec 2026): every launch is worked out afresh by <see cref="ProbeLaunch.Apply"/>,
/// in <see cref="OnCreate"/> and in <see cref="OnNewIntent"/> (a new intent in the same process), so a
/// permission an earlier launch had is never kept. The activity sets no permission itself.
/// </remarks>
[Activity(
    Name = "com.techierathore.techierag.probe.MainActivity",
    Theme = "@style/Maui.MainTheme.NoActionBar",
    MainLauncher = true,
    Exported = true,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    /// <inheritdoc/>
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        ProbeLaunch.Apply(ProbeLaunch.ReadBundledSettings(), ReadIntent(Intent));
        base.OnCreate(savedInstanceState);
    }

    /// <inheritdoc/>
    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        Intent = intent;
        ProbeLaunch.Apply(ProbeLaunch.ReadBundledSettings(), ReadIntent(intent));
    }

    /// <summary>Reads what an intent asks for; a missing intent or extra asks for nothing.</summary>
    /// <param name="intent">The launch intent.</param>
    /// <returns>The intent's request.</returns>
    private static ProbeLaunchIntent ReadIntent(Intent? intent) =>
        intent is null
            ? ProbeLaunchIntent.None
            : new ProbeLaunchIntent(
                intent.GetBooleanExtra("autorun", false),
                intent.GetBooleanExtra("autorunlocal", false),
                intent.GetBooleanExtra("allowdownload", false));
}
