using System.Text.Json;
using System.Text.RegularExpressions;
using Xunit;

namespace TechieRag.Tests.Unit;

/// <summary>
/// REQ-FN-057: <c>run-android-emulator.sh</c> runs no device command unless its settings file allows it,
/// turns networking on only with its own permission, and lets the probe download its model only with a
/// third (repair job 1, 26 Dec 2026). Repair 1226-b (fault 1 of the second review): those permissions,
/// the model host and the network timeout come from a JSON settings file beside the tests
/// (<c>tests/probe/probe.settings.json</c>, made from its committed <c>.json.in</c> template), never from
/// the process environment; CI names its own profile explicitly. Every run uses a stand-in <c>adb</c>
/// first on <c>PATH</c> that logs each call and answers the boot, ping and logcat questions; no emulator,
/// network or download is involved.
/// </summary>
/// <remarks>
/// The failure this guards was reproduced on 26 Dec 2026 at 14:31 with today's script and a stand-in adb
/// (<c>tests/.artifacts/repair-1226-b/repro/repro-emulator-script.txt</c>): the environment alone made it
/// run device commands, turn the network on, ping a host it named and start the probe with the download
/// allowed.
/// </remarks>
public sealed class AndroidEmulatorScriptTests
{
    private const string Script = "samples/TechieRag.Probe/scripts/run-android-emulator.sh";
    private const string Setup = "samples/TechieRag.Probe/scripts/probe-settings.sh";
    private static readonly DateTime KeptStamp = new(2026, 12, 25, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>
    /// Every permission off in the settings file: the script prints the device commands it would run,
    /// exits 3, and the stand-in adb is never called; no output folder is created.
    /// </summary>
    [BashFact(DisplayName = "REQ-FN-057 AndroidScriptStopsWithoutPermission")]
    public void AndroidScriptStopsWithoutPermission()
    {
        var (harness, exitCode, output) = RunWith(Settings(device: false, network: false, download: false));

        Assert.Equal(3, exitCode);
        Assert.Contains("NOT STARTED", output, StringComparison.Ordinal);
        Assert.Contains("would run these device commands", output, StringComparison.Ordinal);
        Assert.Contains("adb wait-for-device", output, StringComparison.Ordinal);
        Assert.Contains("adb install -r app.apk", output, StringComparison.Ordinal);
        Assert.Equal(string.Empty, AdbLog(harness));
        Assert.False(Directory.Exists(Path.Combine(harness.Root, "out")));
    }

    /// <summary>
    /// The permissions CI's profile gives (device commands, network and download): networking is turned
    /// on, the settings file's model host is waited for, the probe is installed and started with
    /// <c>autorun</c> and <c>allowdownload</c>, the stand-in's OK line passes, exit 0.
    /// </summary>
    [BashFact(DisplayName = "REQ-FN-057 AndroidScriptRunsWithFullOptIn")]
    public void AndroidScriptRunsWithFullOptIn()
    {
        var (harness, exitCode, output) = RunWith(Settings(device: true, network: true, download: true));

        Assert.True(exitCode == 0, output);
        var log = AdbLog(harness);
        Assert.Contains("shell svc data enable", log, StringComparison.Ordinal);
        Assert.Contains("shell ping -c 1 -W 2 huggingface.co", log, StringComparison.Ordinal);
        Assert.Contains("install -r app.apk", log, StringComparison.Ordinal);
        Assert.Contains("shell am start -n com.techierathore.techierag.probe/.MainActivity --ez autorun true --ez allowdownload true", log, StringComparison.Ordinal);
        Assert.Contains("TECHIERAG_PROBE_RESULT: OK", File.ReadAllText(Path.Combine(harness.Root, "out", "android-result.txt")), StringComparison.Ordinal);
    }

    /// <summary>
    /// Device commands allowed, network and download not: no <c>svc</c>, no ping and no
    /// <c>allowdownload</c> extra, so the probe's test launch is offline.
    /// </summary>
    [BashFact(DisplayName = "REQ-FN-057 AndroidScriptEmulatorOnlyStaysOffline")]
    public void AndroidScriptEmulatorOnlyStaysOffline()
    {
        var (harness, exitCode, output) = RunWith(Settings(device: true, network: false, download: false));

        Assert.True(exitCode == 0, output);
        var log = AdbLog(harness);
        Assert.DoesNotContain("svc", log, StringComparison.Ordinal);
        Assert.DoesNotContain("ping", log, StringComparison.Ordinal);
        Assert.DoesNotContain("allowdownload", log, StringComparison.Ordinal);
        Assert.Matches(new Regex(@"^shell am start -n com\.techierathore\.techierag\.probe/\.MainActivity --ez autorun true$", RegexOptions.Multiline), log);
    }

    /// <summary>The download allowed without the network is refused (exit 4) before any device command, with or without device commands allowed.</summary>
    [BashFact(DisplayName = "REQ-FN-057 AndroidScriptRefusesDownloadWithoutNetwork")]
    public void AndroidScriptRefusesDownloadWithoutNetwork()
    {
        foreach (var device in new[] { true, false })
        {
            var (harness, exitCode, output) = RunWith(Settings(device, network: false, download: true));

            Assert.Equal(4, exitCode);
            Assert.Contains("REFUSED", output, StringComparison.Ordinal);
            Assert.Equal(string.Empty, AdbLog(harness));
        }
    }

    /// <summary>
    /// The process environment grants nothing: with the settings file all off, the old permission
    /// variables set to 1 and a model host and timeout in the environment, the script still stops (exit 3)
    /// without one adb call. With the settings file all on, the host it pings is the settings file's, not
    /// the environment's.
    /// </summary>
    [BashFact(DisplayName = "REQ-FN-057 AndroidScriptIgnoresEnvironment")]
    public void AndroidScriptIgnoresEnvironment()
    {
        var environment = new Dictionary<string, string?>
        {
            ["TECHIERAG_PROBE_ALLOW_EMULATOR"] = "1",
            ["TECHIERAG_PROBE_ALLOW_NETWORK"] = "1",
            ["TECHIERAG_PROBE_ALLOW_MODEL_DOWNLOAD"] = "1",
            ["MODEL_HOST"] = "environment.invalid",
            ["NET_TIMEOUT"] = "1"
        };

        var (offHarness, offExit, offOutput) = RunWith(Settings(device: false, network: false, download: false), environment);
        Assert.True(offExit == 3, offOutput);
        Assert.Equal(string.Empty, AdbLog(offHarness));
        Assert.False(Directory.Exists(Path.Combine(offHarness.Root, "out")));

        var (onHarness, onExit, onOutput) = RunWith(Settings(device: true, network: true, download: true, host: "models.example.test"), environment);
        Assert.True(onExit == 0, onOutput);
        Assert.Contains("shell ping -c 1 -W 2 models.example.test", AdbLog(onHarness), StringComparison.Ordinal);
        Assert.DoesNotContain("environment.invalid", AdbLog(onHarness), StringComparison.Ordinal);
    }

    /// <summary>
    /// A settings file that is missing (and has no template), malformed, of the wrong shape, carries an
    /// unknown key, or names an empty model host or a timeout below one second is refused with exit 5
    /// before any device command; the output folder's existing file survives byte for byte and time for time.
    /// </summary>
    [BashFact(DisplayName = "REQ-FN-057 AndroidScriptRefusesBadSettings")]
    public void AndroidScriptRefusesBadSettings()
    {
        var cases = new Dictionary<string, string?>
        {
            ["missing"] = null,
            ["malformed"] = "{ \"Emulator\": { \"AllowDeviceCommands\": true, ",
            ["wrong type"] = Settings(device: true, network: false, download: false).Replace("\"AllowDeviceCommands\": true", "\"AllowDeviceCommands\": \"yes\"", StringComparison.Ordinal),
            ["unknown key"] = Settings(device: true, network: false, download: false).Replace("\"AllowNetwork\"", "\"AllowNetwrok\"", StringComparison.Ordinal),
            ["empty host"] = Settings(device: true, network: true, download: false, host: ""),
            ["zero timeout"] = Settings(device: true, network: true, download: false, timeout: 0)
        };

        foreach (var (name, settings) in cases)
        {
            var (harness, exitCode, output) = RunWith(settings, keepOutFolder: true);

            Assert.True(exitCode == 5, $"{name}: exit {exitCode}\n{output}");
            Assert.Contains("REFUSED", output, StringComparison.Ordinal);
            Assert.Equal(string.Empty, AdbLog(harness));
            var kept = Path.Combine(harness.Root, "out", "keep.txt");
            Assert.Equal("an earlier run's file", File.ReadAllText(kept));
            Assert.Equal(KeptStamp, File.GetLastWriteTimeUtc(kept));
            Assert.Equal(["keep.txt"], Directory.EnumerateFileSystemEntries(Path.Combine(harness.Root, "out")).Select(Path.GetFileName));
        }
    }

    /// <summary>
    /// The committed templates beside the tests: <c>probe.settings.json.in</c> has every permission off;
    /// <c>probe.settings.ci.json.in</c>, CI's own profile, allows device commands, network and download.
    /// Both name the model host and a network timeout.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-057 EmulatorSettingsTemplatesDefaultOff")]
    public void EmulatorSettingsTemplatesDefaultOff()
    {
        var normal = Emulator(LibraryRepoFiles.Read("tests/probe/probe.settings.json.in"));
        var ci = Emulator(LibraryRepoFiles.Read("tests/probe/probe.settings.ci.json.in"));
        foreach (var key in new[] { "AllowDeviceCommands", "AllowNetwork", "AllowModelDownload" })
        {
            Assert.False(normal.GetProperty(key).GetBoolean(), key);
            Assert.True(ci.GetProperty(key).GetBoolean(), key);
        }

        foreach (var profile in new[] { normal, ci })
        {
            Assert.Equal("huggingface.co", profile.GetProperty("ModelHost").GetString());
            Assert.True(profile.GetProperty("NetworkTimeoutSeconds").GetInt32() > 0);
        }
    }

    /// <summary>
    /// A clean checkout, proved on a disposable fixture holding only the two templates:
    /// <c>probe-settings.sh init</c> makes <c>tests/probe/probe.settings.json</c> from its template and not
    /// the CI file; <c>init --profile ci</c> makes the CI file; a settings file that already exists is
    /// kept byte for byte and time for time.
    /// </summary>
    [BashFact(DisplayName = "REQ-FN-057 SetupMakesTestSettingsFromTemplates")]
    public void SetupMakesTestSettingsFromTemplates()
    {
        var harness = ScriptHarness.Create("settings-setup");
        var fixture = Path.Combine(harness.Root, "checkout");
        var probe = Path.Combine(fixture, "tests", "probe");
        Directory.CreateDirectory(probe);
        foreach (var name in new[] { "probe.settings.json.in", "probe.settings.ci.json.in" })
        {
            File.Copy(Path.Combine(LibraryRepoFiles.Root(), "tests", "probe", name), Path.Combine(probe, name));
        }

        var (exitCode, output) = harness.Run(Setup, ["init", "--root", fixture], new Dictionary<string, string?>());
        Assert.True(exitCode == 0, output);
        Assert.Equal(File.ReadAllText(Path.Combine(probe, "probe.settings.json.in")), File.ReadAllText(Path.Combine(probe, "probe.settings.json")));
        Assert.False(File.Exists(Path.Combine(probe, "probe.settings.ci.json")));

        (exitCode, output) = harness.Run(Setup, ["init", "--profile", "ci", "--root", fixture], new Dictionary<string, string?>());
        Assert.True(exitCode == 0, output);
        Assert.Equal(File.ReadAllText(Path.Combine(probe, "probe.settings.ci.json.in")), File.ReadAllText(Path.Combine(probe, "probe.settings.ci.json")));

        File.WriteAllText(Path.Combine(probe, "probe.settings.json"), "{ \"kept\": true }");
        File.SetLastWriteTimeUtc(Path.Combine(probe, "probe.settings.json"), KeptStamp);
        (exitCode, output) = harness.Run(Setup, ["init", "--root", fixture], new Dictionary<string, string?>());
        Assert.True(exitCode == 0, output);
        Assert.Equal("{ \"kept\": true }", File.ReadAllText(Path.Combine(probe, "probe.settings.json")));
        Assert.Equal(KeptStamp, File.GetLastWriteTimeUtc(Path.Combine(probe, "probe.settings.json")));
    }

    /// <summary>
    /// CI selects its own profile explicitly: no permission rides in the workflow's environment; the
    /// Android job builds with <c>-p:ProbeProfile=ci</c>, makes the CI test settings with
    /// <c>probe-settings.sh init --profile ci</c> before the emulator step, and names that file with
    /// <c>--settings</c>. No other head builds the CI profile.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-057 WorkflowSelectsCiProfile")]
    public void WorkflowSelectsCiProfile()
    {
        var yaml = LibraryRepoFiles.Read(".github/workflows/probe.yml");
        Assert.DoesNotContain("TECHIERAG_PROBE_", yaml, StringComparison.Ordinal);

        var android = Regex.Match(yaml, @"^  android:\n(.*?)(?=^  [a-z_]+:\n|\z)", RegexOptions.Multiline | RegexOptions.Singleline).Groups[1].Value;
        Assert.Matches(new Regex(@"dotnet build \$\{\{ env\.PROBE \}\} -f net10\.0-android [^\n]*-p:ProbeProfile=ci"), android);
        var setup = android.IndexOf("bash samples/TechieRag.Probe/scripts/probe-settings.sh init --profile ci", StringComparison.Ordinal);
        var press = android.IndexOf("script: bash samples/TechieRag.Probe/scripts/run-android-emulator.sh --settings tests/probe/probe.settings.ci.json ", StringComparison.Ordinal);
        Assert.True(setup >= 0 && press > setup, "The Android job must make the CI test settings before the emulator step names them.");

        var others = Regex.Matches(yaml, @"dotnet build \$\{\{ env\.PROBE \}\}[^\n]*").Select(match => match.Value).Where(line => !line.Contains("net10.0-android", StringComparison.Ordinal));
        Assert.All(others, line => Assert.DoesNotContain("ProbeProfile", line, StringComparison.Ordinal));
    }

    private static JsonElement Emulator(string json) => JsonDocument.Parse(json).RootElement.GetProperty("Emulator");

    private static string Settings(bool device, bool network, bool download, string host = "huggingface.co", int timeout = 10) =>
        $$"""
        {
          "Emulator": {
            "AllowDeviceCommands": {{(device ? "true" : "false")}},
            "AllowNetwork": {{(network ? "true" : "false")}},
            "AllowModelDownload": {{(download ? "true" : "false")}},
            "ModelHost": "{{host}}",
            "NetworkTimeoutSeconds": {{timeout}}
          }
        }
        """;

    /// <summary>Runs the script with a stand-in adb and the given settings file (null: none at all, no template).</summary>
    private static (ScriptHarness Harness, int ExitCode, string Output) RunWith(string? settings, IReadOnlyDictionary<string, string?>? environment = null, bool keepOutFolder = false)
    {
        var harness = ScriptHarness.Create("adb");
        File.WriteAllText(Path.Combine(harness.Root, "app.apk"), "stand-in apk");
        var settingsFile = Path.Combine(harness.Root, "probe.settings.json");
        if (settings is not null)
        {
            File.WriteAllText(settingsFile, settings);
        }

        if (keepOutFolder)
        {
            Directory.CreateDirectory(Path.Combine(harness.Root, "out"));
            File.WriteAllText(Path.Combine(harness.Root, "out", "keep.txt"), "an earlier run's file");
            File.SetLastWriteTimeUtc(Path.Combine(harness.Root, "out", "keep.txt"), KeptStamp);
        }

        harness.AddCommand("adb", """
            echo "$*" >> "$ADB_LOG"
            case "$*" in
              "shell getprop sys.boot_completed") echo 1 ;;
              "shell ping -c 1 -W 2 "*) echo "PING ${@: -1} (10.0.2.2) 56(84) bytes of data." ;;
              "logcat -d") echo "12-26 10:00:00.000 I DOTNET: TECHIERAG_PROBE_RESULT: OK stand-in top=Paris" ;;
            esac
            exit 0
            """);
        var variables = new Dictionary<string, string?>
        {
            ["ADB_LOG"] = Path.Combine(harness.Root, "adb.log"),
            ["TECHIERAG_PROBE_ALLOW_EMULATOR"] = null,
            ["TECHIERAG_PROBE_ALLOW_NETWORK"] = null,
            ["TECHIERAG_PROBE_ALLOW_MODEL_DOWNLOAD"] = null,
            ["MODEL_HOST"] = null,
            ["NET_TIMEOUT"] = null
        };
        foreach (var (key, value) in environment ?? new Dictionary<string, string?>())
        {
            variables[key] = value;
        }

        var (exitCode, output) = harness.Run(Script, ["--settings", settingsFile, "app.apk", "out", "30"], variables);
        File.WriteAllText(Path.Combine(harness.Root, "script-output.txt"), $"exit={exitCode}\n{output}");
        return (harness, exitCode, output);
    }

    private static string AdbLog(ScriptHarness harness)
    {
        var path = Path.Combine(harness.Root, "adb.log");
        return File.Exists(path) ? File.ReadAllText(path) : string.Empty;
    }
}
