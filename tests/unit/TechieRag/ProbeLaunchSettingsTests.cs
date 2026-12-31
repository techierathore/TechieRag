using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace TechieRag.Tests.Unit;

/// <summary>
/// REQ-FN-056, repair 1226-b (fault 1 of the second review, 26 Dec 2026): the probe's launch settings
/// live in <c>appsettings.json</c>, never in the process environment. The file is ignored by Git (the
/// repository's <c>*.json</c> rule), so a clean checkout makes it from the committed
/// <c>appsettings.json.in</c> template when the probe builds; the CI profile is a separate template,
/// embedded only when a build asks for it with <c>-p:ProbeProfile=ci</c>.
/// </summary>
/// <remarks>
/// The failure this guards was reproduced on 26 Dec 2026 at 14:30 with a throwaway console project
/// compiling the probe's own launch files (<c>tests/.artifacts/repair-1226-b/repro/repro-probe-code.txt</c>):
/// <c>TECHIERAG_PROBE_AUTORUN=local</c> and <c>TECHIERAG_PROBE_ALLOW_MODEL_DOWNLOAD=1</c> in the
/// environment turned on the local auto-run and the leave to download.
/// </remarks>
public sealed class ProbeLaunchSettingsTests
{
    private const string ProbeFolder = "samples/TechieRag.Probe";
    private const string ResourceName = "TechieRag.Probe.appsettings.json";

    /// <summary>
    /// No source file of the probe (the app, every head's platform code) reads the process
    /// environment: not the two auto-run modes, not the launch folder, not the leave to download.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-056 ProbeSourcesReadNoEnvironment")]
    public void ProbeSourcesReadNoEnvironment()
    {
        var probe = Path.Combine(LibraryRepoFiles.Root(), ProbeFolder);
        var readers = Directory.EnumerateFiles(probe, "*.cs", SearchOption.AllDirectories)
            .Where(file => !IsBuildOutput(probe, file))
            .Where(file => Regex.IsMatch(File.ReadAllText(file), @"GetEnvironmentVariables?\s*\("))
            .Select(file => Path.GetRelativePath(probe, file))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(readers.Count == 0, "These probe files read the process environment: " + string.Join(", ", readers));
    }

    /// <summary>
    /// The committed templates: <c>appsettings.json.in</c> starts with every permission off (no auto-run,
    /// no launch folder, no download); <c>appsettings.ci.json.in</c>, the separate CI profile, presses the
    /// embed button and allows the download, and names no host folder (CI's emulator uses device storage).
    /// </summary>
    [Fact(DisplayName = "REQ-FN-056 ProbeSettingsTemplatesDefaultOff")]
    public void ProbeSettingsTemplatesDefaultOff()
    {
        var normal = Launch(LibraryRepoFiles.Read(ProbeFolder + "/appsettings.json.in"));
        Assert.Equal("off", normal.GetProperty("AutoRun").GetString());
        Assert.Equal(string.Empty, normal.GetProperty("LaunchFolder").GetString());
        Assert.False(normal.GetProperty("AllowModelDownload").GetBoolean());

        var ci = Launch(LibraryRepoFiles.Read(ProbeFolder + "/appsettings.ci.json.in"));
        Assert.Equal("embed", ci.GetProperty("AutoRun").GetString());
        Assert.Equal(string.Empty, ci.GetProperty("LaunchFolder").GetString());
        Assert.True(ci.GetProperty("AllowModelDownload").GetBoolean());
    }

    /// <summary>
    /// A clean checkout, proved on a disposable fixture holding only the two templates and the probe's
    /// <c>ProbeSettings.targets</c>: a normal build makes <c>appsettings.json</c> from its template and
    /// embeds it as the one settings resource; the CI profile file is neither made nor embedded. With
    /// <c>-p:ProbeProfile=ci</c> the CI file is made and embedded under the same resource name instead.
    /// An <c>appsettings.json</c> the developer already has is kept byte for byte. The probe's folder
    /// imports that targets file through its <c>Directory.Build.targets</c>, not through the project file.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-056 ProbeBuildMakesSettingsAndKeepsCiOut")]
    public void ProbeBuildMakesSettingsAndKeepsCiOut()
    {
        // The probe's project file keeps REQ-FN-055's rule (its only imports are the libraries' buildTransitive
        // targets), so the settings come in through the folder's Directory.Build.targets, which MSBuild imports
        // by itself; no Directory.Build.targets above it could shadow it.
        Assert.DoesNotContain("ProbeSettings.targets\" />", LibraryRepoFiles.Read(ProbeFolder + "/TechieRag.Probe.csproj"), StringComparison.Ordinal);
        Assert.Matches(new Regex(@"<Import Project=""ProbeSettings\.targets"" />"), LibraryRepoFiles.Read(ProbeFolder + "/Directory.Build.targets"));
        Assert.False(File.Exists(Path.Combine(LibraryRepoFiles.Root(), "samples", "Directory.Build.targets")));
        Assert.False(File.Exists(Path.Combine(LibraryRepoFiles.Root(), "Directory.Build.targets")));

        var fixture = ScriptHarness.Create("probe-settings-build").Root;
        foreach (var name in new[] { "appsettings.json.in", "appsettings.ci.json.in", "ProbeSettings.targets" })
        {
            File.Copy(Path.Combine(LibraryRepoFiles.Root(), ProbeFolder, name), Path.Combine(fixture, name));
        }

        File.WriteAllText(Path.Combine(fixture, "fixture.proj"), "<Project>\n  <Import Project=\"ProbeSettings.targets\" />\n</Project>\n");
        Assert.False(File.Exists(Path.Combine(fixture, "appsettings.json")));

        var normal = Embedded(RunMsBuild(fixture));
        Assert.Equal(File.ReadAllText(Path.Combine(fixture, "appsettings.json.in")), File.ReadAllText(Path.Combine(fixture, "appsettings.json")));
        Assert.False(File.Exists(Path.Combine(fixture, "appsettings.ci.json")), "a normal build must not make the CI profile");
        Assert.Equal(["appsettings.json"], normal);

        var ci = Embedded(RunMsBuild(fixture, "-p:ProbeProfile=ci"));
        Assert.True(File.Exists(Path.Combine(fixture, "appsettings.ci.json")));
        Assert.Equal(["appsettings.ci.json"], ci);

        File.WriteAllText(Path.Combine(fixture, "appsettings.json"), "{ \"developer\": \"kept\" }");
        var stamp = new DateTime(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(Path.Combine(fixture, "appsettings.json"), stamp);
        RunMsBuild(fixture);
        Assert.Equal("{ \"developer\": \"kept\" }", File.ReadAllText(Path.Combine(fixture, "appsettings.json")));
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(Path.Combine(fixture, "appsettings.json")));
    }

    /// <summary>
    /// The Android activity works out the launch again on every launch, a new intent in the same
    /// process included (<c>OnCreate</c> and <c>OnNewIntent</c> both hand the intent to
    /// <c>ProbeLaunch.Apply</c>), and never sets a permission to <see langword="true"/> on its own.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-056 AndroidActivityResetsEveryLaunch")]
    public void AndroidActivityResetsEveryLaunch()
    {
        var activity = LibraryRepoFiles.Read(ProbeFolder + "/Platforms/Android/MainActivity.cs");

        Assert.Matches(new Regex(@"protected override void OnCreate\(.*?ProbeLaunch\.Apply\(", RegexOptions.Singleline), activity);
        Assert.Matches(new Regex(@"protected override void OnNewIntent\(.*?ProbeLaunch\.Apply\(", RegexOptions.Singleline), activity);
        Assert.DoesNotMatch(new Regex(@"ProbeLaunch\.\w+\s*=\s*true"), activity);
    }

    private static JsonElement Launch(string json) =>
        JsonDocument.Parse(json).RootElement.GetProperty("Probe").GetProperty("Launch");

    private static bool IsBuildOutput(string probe, string file)
    {
        var relative = Path.GetRelativePath(probe, file).Replace('\\', '/');
        return relative.StartsWith("bin/", StringComparison.Ordinal) || relative.StartsWith("obj/", StringComparison.Ordinal);
    }

    /// <summary>The settings files embedded under the one resource name, from MSBuild's item output.</summary>
    private static List<string> Embedded(string itemJson)
    {
        var items = JsonDocument.Parse(itemJson).RootElement.GetProperty("Items");
        return !items.TryGetProperty("EmbeddedResource", out var resources)
            ? []
            : resources.EnumerateArray()
                .Where(item => item.TryGetProperty("LogicalName", out var name) && name.GetString() == ResourceName)
                .Select(item => Path.GetFileName(item.GetProperty("Identity").GetString()!))
                .ToList();
    }

    /// <summary>Runs the settings target of the fixture with MSBuild; no restore, no network.</summary>
    private static string RunMsBuild(string fixture, params string[] extra)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = fixture,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        foreach (var argument in new[] { "msbuild", "fixture.proj", "-nologo", "-nodeReuse:false", "-t:ProbeGenerateSettings", "-getItem:EmbeddedResource" }.Concat(extra))
        {
            start.ArgumentList.Add(argument);
        }

        // The test host runs under dotnet test, whose MSBuild variables would steer the child build.
        foreach (var key in start.Environment.Keys.Where(key => key.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            start.Environment.Remove(key);
        }

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromSeconds(120)))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("dotnet msbuild did not finish within 120 s.");
        }

        File.WriteAllText(Path.Combine(fixture, $"msbuild-{(extra.Length == 0 ? "normal" : "ci")}.txt"), output.Result + error.Result);
        Assert.True(process.ExitCode == 0, output.Result + error.Result);
        return output.Result;
    }
}
