namespace TechieRag.Probe;

/// <summary>
/// Builds the probe's MAUI app (REQ-FN-056).
/// </summary>
public static class MauiProgram
{
    /// <summary>
    /// Creates the app. On Windows, Mac Catalyst and iOS it first reads the launch settings from the
    /// embedded <c>appsettings.json</c> (repair 1226-b); Android's activity does that for every intent.
    /// </summary>
    /// <returns>The configured MAUI app.</returns>
    public static MauiApp CreateMauiApp()
    {
        if (!OperatingSystem.IsAndroid())
        {
            ProbeLaunch.Apply(ProbeLaunch.ReadBundledSettings(), intent: null);
        }

        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();
        return builder.Build();
    }
}
