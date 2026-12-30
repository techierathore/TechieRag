// REQ-FN-081 / BRD-302, REQ-FN-074 / BRD-293: the Mac Catalyst proof of TechieRag.Terminals, through its public API only.
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Foundation;
using TechieRag.Models;
using TechieRag.Terminals;
using UIKit;

namespace TechieRag.TerminalProof.Catalyst;

/// <summary>The app's entry point.</summary>
public static class Application
{
    /// <summary>Starts UIKit with <see cref="AppDelegate"/>.</summary>
    /// <param name="args">Unused.</param>
    public static void Main(string[] args) => UIApplication.Main(args, null, typeof(AppDelegate));
}

/// <summary>Shows the running check in the app's one window.</summary>
[Register("SceneDelegate")]
public sealed class SceneDelegate : UIWindowSceneDelegate
{
    /// <summary>The label the checks write their progress to.</summary>
    public static UILabel? Status { get; private set; }

    /// <inheritdoc />
    public override UIWindow? Window { get; set; }

    /// <inheritdoc />
    public override void WillConnect(UIScene scene, UISceneSession session, UISceneConnectionOptions connectionOptions)
    {
        if (scene is not UIWindowScene windowScene)
        {
            return;
        }

        var controller = new UIViewController();
        controller.View!.BackgroundColor = UIColor.SystemBackground;
        Status = new UILabel(new CoreGraphics.CGRect(20, 40, 700, 40)) { Text = "TechieRag terminal proof running…" };
        controller.View.AddSubview(Status);
        Window = new UIWindow(windowScene) { RootViewController = controller };
        Window.MakeKeyAndVisible();
    }
}

/// <summary>Runs the checks in the background, writes the evidence and quits.</summary>
[Register("AppDelegate")]
public sealed class AppDelegate : UIApplicationDelegate
{
    /// <inheritdoc />
    public override bool FinishedLaunching(UIApplication application, NSDictionary? launchOptions)
    {
        _ = Task.Run(RunAndQuitAsync);
        return true;
    }

    private static async Task RunAndQuitAsync()
    {
        var output = Environment.GetEnvironmentVariable("TERMINAL_PROOF_OUT") ?? Path.Combine(Path.GetTempPath(), "terminal-proof.json");
        var report = new JsonObject
        {
            ["date"] = DateTime.UtcNow.ToString("u"),
            ["platform"] = $"{RuntimeInformation.OSDescription} {RuntimeInformation.RuntimeIdentifier} {RuntimeInformation.FrameworkDescription}",
            ["isMacCatalyst"] = OperatingSystem.IsMacCatalyst(),
            ["package"] = typeof(TerminalHost).Assembly.Location,
            ["packageVersion"] = typeof(TerminalHost).Assembly.GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
                .OfType<System.Reflection.AssemblyInformationalVersionAttribute>().FirstOrDefault()?.InformationalVersion,
        };
        var checks = new JsonObject();
        report["checks"] = checks;
        var code = 0;
        try
        {
            var proof = new Proof(NSBundle.MainBundle.PathForResource("terminal-test-program", "sh") ?? throw new FileNotFoundException("test program not bundled"));

            // TERMINAL_PROOF_REPEAT=<check>:<count> runs that one check count times (e.g. interrupt:20 on a busy machine).
            var repeat = Environment.GetEnvironmentVariable("TERMINAL_PROOF_REPEAT")?.Split(':');
            var selected = repeat is { Length: 2 } && int.TryParse(repeat[1], out var times) && times > 0
                ? Enumerable.Range(1, times).SelectMany(i => proof.Checks().Where(c => c.Name == repeat[0]).Select(c => ($"{c.Name}-{i:00}", c.Check))).ToList()
                : proof.Checks().ToList();
            report["repeat"] = repeat is null ? null : string.Join(':', repeat);
            foreach (var (name, check) in selected)
            {
                Show(name);
                var result = new JsonObject();
                try
                {
                    await check(result).WaitAsync(TimeSpan.FromSeconds(60)).ConfigureAwait(false);
                    result["pass"] = true;
                }
                catch (Exception failure)
                {
                    result["pass"] = false;
                    result["failure"] = failure.ToString();
                    code = 1;
                }

                checks[name] = result;
            }

            if (repeat is null)
            {
                Show("codex");
                report["codex"] = await proof.CodexAsync().ConfigureAwait(false);
            }

            await proof.DisposeAsync().ConfigureAwait(false);
            report["leftoverProcesses"] = new JsonArray(proof.Started.Where(Proof.IsAlive).Select(p => (JsonNode?)p).ToArray());
        }
        catch (Exception failure)
        {
            report["failure"] = failure.ToString();
            code = 1;
        }

        report["allPassed"] = code == 0;
        await File.WriteAllTextAsync(output, report.ToJsonString(new JsonSerializerOptions { WriteIndented = true })).ConfigureAwait(false);
        Environment.Exit(code);
    }

    private static void Show(string text) => UIApplication.SharedApplication.InvokeOnMainThread(() =>
    {
        if (SceneDelegate.Status is { } label)
        {
            label.Text = "Checking: " + text;
        }
    });
}

/// <summary>The checks, each against the packed package inside this Catalyst process.</summary>
internal sealed class Proof : IAsyncDisposable
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(15);
    private readonly string script;
    private readonly string folder = Path.GetTempPath();
    private readonly TerminalScope accountA = new("proof-account-a", "proof-workspace");
    private readonly TerminalScope accountB = new("proof-account-b", "proof-workspace");
    private readonly List<TerminalRequest> requests = new();
    private readonly List<string> log = new();
    private readonly TerminalHost host;
    private Func<TerminalRequest, CancellationToken, ValueTask<TerminalDecision>> decide = (_, _) => ValueTask.FromResult(TerminalDecision.Approve());
    private int calls;

    public Proof(string script)
    {
        this.script = script;
        host = new TerminalHost(new TerminalOptions
        {
            Enabled = true,
            Authorizer = new Authorizer(this),
            DefaultWorkingDirectory = folder,
            Logger = new ListLogger(log),
            KnownSecrets = new[] { "launch-secret-value" },
            CloseGrace = TimeSpan.FromSeconds(1),
        });
    }

    public List<int> Started { get; } = new();

    public static bool IsAlive(int pid) => Kill(pid, 0) == 0;

    public IEnumerable<(string Name, Func<JsonObject, Task> Check)> Checks()
    {
        yield return ("controllingTerminal", ControllingTerminalAsync);
        yield return ("knownExitCode", KnownExitCodeAsync);
        yield return ("promptWithoutNewlineAndAnswer", PromptAsync);
        yield return ("liveOutput", LiveOutputAsync);
        yield return ("fullScreenRedraw", RedrawAsync);
        yield return ("resize", ResizeAsync);
        yield return ("interrupt", InterruptAsync);
        yield return ("closeWithChildRunning", CloseWithChildAsync);
        yield return ("twoSessionsAtOnce", TwoSessionsAsync);
        yield return ("deniedAcrossAccounts", DeniedAcrossAccountsAsync);
        yield return ("secretFiltering", SecretFilteringAsync);
        yield return ("ownerTakesOver", OwnerTakesOverAsync);
    }

    public async Task<JsonObject> CodexAsync()
    {
        var result = new JsonObject();
        var codex = new[] { "/Users/" + Environment.UserName + "/.local/bin/codex", "/opt/homebrew/bin/codex", "/usr/local/bin/codex" }.FirstOrDefault(File.Exists)
            ?? Environment.GetEnvironmentVariable("TERMINAL_PROOF_CODEX");
        if (codex is null || !File.Exists(codex))
        {
            result["checked"] = false;
            result["reason"] = "codex is not installed on this machine.";
            return result;
        }

        // An isolated test profile: its own empty CODEX_HOME and HOME under this run's temporary folder, so the
        // owner's sign-in, settings and history are never read or changed. Not signed in, codex cannot call a model.
        var profile = Environment.GetEnvironmentVariable("TERMINAL_PROOF_CODEX_PROFILE") ?? Path.Combine(folder, "codex-profile-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(Path.Combine(profile, "codex-home"));
        Directory.CreateDirectory(Path.Combine(profile, "work"));
        var session = host.Open(accountA, new TerminalLaunch
        {
            Name = "codex first screen",
            Program = codex,
            WorkingDirectory = Path.Combine(profile, "work"),
            Columns = 100,
            Rows = 30,
            Environment = new Dictionary<string, string>
            {
                ["HOME"] = profile,
                ["CODEX_HOME"] = Path.Combine(profile, "codex-home"),
                ["OPENAI_API_KEY"] = string.Empty,
                ["PATH"] = "/usr/bin:/bin:/usr/sbin:/sbin",
            },
        });
        Track(session);
        result["checked"] = true;
        result["program"] = codex;
        result["profile"] = profile;
        var screen = await session.WaitAsync(TerminalWaitFor.Text, "Codex", TimeSpan.FromSeconds(20)).ConfigureAwait(false);
        await Task.Delay(2000).ConfigureAwait(false);
        var text = session.ReadText();
        result["outcome"] = screen.Outcome.ToString();
        result["state"] = text.Session.State.ToString();
        result["fullScreen"] = text.AlternateScreen;
        result["screen"] = host.Filter.Filter(string.Join('\n', text.Screen).TrimEnd());
        result["lines"] = host.Filter.Filter(string.Join('\n', text.Lines.Select(l => l.Text)));
        result["promptKind"] = text.Prompt.Kind.ToString();
        await session.CloseAsync().ConfigureAwait(false);
        result["closedState"] = session.Info.State.ToString();
        // What codex wrote, by folder (it fetches its plugin catalogue into CODEX_HOME at start: not a model call).
        var written = new JsonObject();
        foreach (var group in Directory.EnumerateFiles(profile, "*", SearchOption.AllDirectories)
            .GroupBy(p => string.Join('/', Path.GetRelativePath(profile, p).Split('/').Take(3))))
        {
            written[group.Key] = group.Count();
        }

        result["profileFilesByFolder"] = written;
        return result;
    }

    public async ValueTask DisposeAsync()
    {
        await host.DisposeAsync().ConfigureAwait(false);
        await Task.Delay(500).ConfigureAwait(false);
    }

    [DllImport("/usr/lib/libSystem.B.dylib", EntryPoint = "kill", SetLastError = true)]
    private static extern int Kill(int pid, int signal);

    private static void Require(bool condition, string what)
    {
        if (!condition)
        {
            throw new InvalidOperationException("Not met: " + what);
        }
    }

    private TerminalLaunch Launch(string mode, params string[] extra) => new()
    {
        Name = "proof " + mode,
        Program = "/bin/bash",
        Arguments = new[] { script, mode }.Concat(extra).ToList(),
        WorkingDirectory = folder,
        Columns = 80,
        Rows = 24,
    };

    private TerminalSession Open(TerminalScope scope, string mode, params string[] extra) => Track(host.Open(scope, Launch(mode, extra)));

    private TerminalSession Track(TerminalSession session)
    {
        if (session.Info.ProcessId is { } pid)
        {
            Started.Add(pid);
        }

        return session;
    }

    private async Task<JsonElement> ToolAsync(TerminalToolHandler tools, string name, object arguments, JsonObject evidence)
    {
        var result = await tools.ExecuteToolAsync(new ToolCall { Id = $"proof-{++calls}", Name = name, ArgumentsJson = JsonSerializer.Serialize(arguments) }).ConfigureAwait(false);
        evidence[$"{calls:00}-{name}"] = result.Content;
        Require(result.IsSuccess, $"{name} succeeded: {result.Content}");
        var parsed = JsonDocument.Parse(result.Content).RootElement.Clone();
        if (parsed.TryGetProperty("session_id", out var id) || (parsed.TryGetProperty("session", out var s) && s.TryGetProperty("session_id", out id)))
        {
            if (host.Find(accountA, id.GetString()!) is { } session)
            {
                Track(session);
            }
        }

        return parsed;
    }

    private async Task ControllingTerminalAsync(JsonObject evidence)
    {
        var session = Open(accountA, "tty");
        await session.WaitAsync(TerminalWaitFor.Exit, null, Wait).ConfigureAwait(false);
        await Eventually(() => session.ReadText().Lines.Any(l => l.Text == "devtty=ok"), "devtty line").ConfigureAwait(false);
        var lines = session.ReadText().Lines.Select(l => l.Text).ToList();
        evidence["lines"] = string.Join('\n', lines);
        Require(lines.Any(l => l.StartsWith("tty=/dev/ttys", StringComparison.Ordinal)), "the program's terminal is a pseudoterminal");
        Require(lines.Contains("devtty=ok"), "/dev/tty opens in the program (controlling terminal)");
    }

    private async Task KnownExitCodeAsync(JsonObject evidence)
    {
        var tools = new TerminalToolHandler(host, accountA);
        var opened = await ToolAsync(tools, "terminal_open", new { name = "exit three", program = "/bin/bash", arguments = new[] { script, "exit", "3" } }, evidence).ConfigureAwait(false);
        var id = opened.GetProperty("session_id").GetString()!;
        var waited = await ToolAsync(tools, "terminal_wait", new { session_id = id, until = "exit", timeout_seconds = 15 }, evidence).ConfigureAwait(false);
        Require(waited.GetProperty("outcome").GetString() == "Exited", "the wait ended on exit");
        await Eventually(() => host.Find(accountA, id)!.Info.ExitCode == 3, "exit code 3 observed").ConfigureAwait(false);
        var list = await ToolAsync(tools, "terminal_list", new { }, evidence).ConfigureAwait(false);
        var entry = list.GetProperty("sessions").EnumerateArray().Single(s => s.GetProperty("session_id").GetString() == id);
        Require(entry.GetProperty("exit_code").GetInt32() == 3 && entry.GetProperty("state").GetString() == "Exited", "list shows Exited with code 3");
        var missing = await tools.ExecuteToolAsync(new ToolCall { Id = "missing", Name = "terminal_open", ArgumentsJson = JsonSerializer.Serialize(new { program = "no-such-program-1229" }) }).ConfigureAwait(false);
        evidence["missingProgram"] = missing.Content;
        Require(!missing.IsSuccess && missing.Content.Contains("FailedToStart", StringComparison.Ordinal) && missing.Content.Contains("\"exit_code\":null", StringComparison.Ordinal), "a missing program fails to start with no exit code");
    }

    private async Task PromptAsync(JsonObject evidence)
    {
        var tools = new TerminalToolHandler(host, accountA);
        var raised = new List<string>();
        host.PossibleInputRequest += (_, e) => raised.Add(e.Value.CursorLine);
        var id = (await ToolAsync(tools, "terminal_open", new { name = "greeter", program = "/bin/bash", arguments = new[] { script, "prompt" } }, evidence).ConfigureAwait(false)).GetProperty("session_id").GetString()!;
        var asked = await ToolAsync(tools, "terminal_wait", new { session_id = id, until = "text", text = "Your name? ", timeout_seconds = 15 }, evidence).ConfigureAwait(false);
        Require(asked.GetProperty("possible_wait").GetBoolean() && asked.GetProperty("prompt_line").GetString() == "Your name?", "the prompt without a newline is seen as a possible wait");
        await Eventually(() => raised.Contains("Your name?"), "the host was told of the prompt").ConfigureAwait(false);
        await ToolAsync(tools, "terminal_type", new { session_id = id, text = "Catalyst", keys = new[] { "Return" } }, evidence).ConfigureAwait(false);
        var typed = requests.Last(r => r.Operation == TerminalOperation.Type);
        evidence["approvalShown"] = typed.Summary;
        Require(typed.Text == "Catalyst" && typed.Keys!.SequenceEqual(new[] { TerminalKey.Return }), "the owner was shown the exact text and keys");
        await ToolAsync(tools, "terminal_wait", new { session_id = id, until = "exit", timeout_seconds = 15 }, evidence).ConfigureAwait(false);
        var read = await ToolAsync(tools, "terminal_read", new { session_id = id }, evidence).ConfigureAwait(false);
        Require(read.GetProperty("lines").GetString()!.Contains("Hello, Catalyst!", StringComparison.Ordinal), "the answer reached the program");
    }

    private async Task LiveOutputAsync(JsonObject evidence)
    {
        var session = Open(accountA, "live");
        var stamps = new List<DateTimeOffset>();
        session.OutputReceived += (_, _) => stamps.Add(DateTimeOffset.UtcNow);
        var early = await session.WaitAsync(TerminalWaitFor.Text, "tick 2", Wait).ConfigureAwait(false);
        Require(early.Text.Session.State == TerminalSessionState.Running, "output was read while the program still ran");
        await session.WaitAsync(TerminalWaitFor.Exit, null, Wait).ConfigureAwait(false);
        await Eventually(() => session.ReadText().Lines.Count(l => l.Text.StartsWith("tick", StringComparison.Ordinal)) == 5, "five ticks").ConfigureAwait(false);
        evidence["ticks"] = string.Join(", ", session.ReadText().Lines.Select(l => l.Text));
        evidence["chunkSpanMs"] = stamps.Count > 1 ? (stamps[^1] - stamps[0]).TotalMilliseconds : 0;
        Require(stamps.Count >= 3 && (stamps[^1] - stamps[0]).TotalMilliseconds > 600, "output arrived in pieces over time, not at the end");
    }

    private async Task RedrawAsync(JsonObject evidence)
    {
        var session = Open(accountA, "redraw");
        var drawn = await session.WaitAsync(TerminalWaitFor.Text, "press q", Wait).ConfigureAwait(false);
        evidence["screen"] = string.Join('\n', drawn.Text.Screen).TrimEnd();
        Require(drawn.Text.AlternateScreen, "the program switched to the alternate screen");
        Require(drawn.Text.Screen[1] == "| FRAME 3 of 3     |", "the last frame overwrote the earlier ones");
        Require(drawn.Text.Screen[2] == "| done café 漢     |", "a character split across reads and a wide character are whole");
        session.TypeFromOwner("q");
        await session.WaitAsync(TerminalWaitFor.Exit, null, Wait).ConfigureAwait(false);
        Require(!session.ReadText().AlternateScreen && session.ReadText().Lines.Any(l => l.Text == "left full screen"), "leaving restored the main screen");
    }

    private async Task ResizeAsync(JsonObject evidence)
    {
        var session = Open(accountA, "size");
        await session.WaitAsync(TerminalWaitFor.Text, "size 24 80", Wait).ConfigureAwait(false);
        session.Resize(100, 30);
        var resized = await session.WaitAsync(TerminalWaitFor.Text, "size 30 100", Wait).ConfigureAwait(false);
        evidence["lines"] = string.Join('\n', session.ReadText().Lines.Select(l => l.Text));
        Require(resized.Outcome == TerminalWaitOutcome.TextFound, "the program saw the new size");
        session.TypeFromOwner("q");
        await session.WaitAsync(TerminalWaitFor.Exit, null, Wait).ConfigureAwait(false);
    }

    private async Task InterruptAsync(JsonObject evidence)
    {
        var tools = new TerminalToolHandler(host, accountA);
        var id = (await ToolAsync(tools, "terminal_open", new { program = "/bin/bash", arguments = new[] { script, "interrupt" } }, evidence).ConfigureAwait(false)).GetProperty("session_id").GetString()!;
        var working = await ToolAsync(tools, "terminal_wait", new { session_id = id, until = "text", text = "working", timeout_seconds = 15 }, evidence).ConfigureAwait(false);
        var cursor = working.GetProperty("next_cursor").GetInt64();
        var interrupted = await ToolAsync(tools, "terminal_interrupt", new { session_id = id }, evidence).ConfigureAwait(false);
        Require(interrupted.GetProperty("session").GetProperty("state").GetString() == "Running", "the session stays open after an interrupt");
        var after = await ToolAsync(tools, "terminal_wait", new { session_id = id, until = "text", text = "ready> ", timeout_seconds = 15 }, evidence).ConfigureAwait(false);

        // A wait returns only lines that arrive after it starts. On a busy machine the program can print "interrupted"
        // and the prompt before this wait begins, so the line is read from the cursor taken before the interrupt.
        // The earlier check (the wait's own lines) is kept as evidence only, to show when it would have failed.
        evidence["waitLinesHadIt"] = after.GetProperty("lines").GetString()!.Contains("interrupted", StringComparison.Ordinal);
        var since = await ToolAsync(tools, "terminal_read", new { session_id = id, since = cursor }, evidence).ConfigureAwait(false);
        Require(!since.GetProperty("truncated").GetBoolean(), "the lines since the interrupt are all kept");
        Require(since.GetProperty("lines").GetString()!.Contains("interrupted", StringComparison.Ordinal), "the running command stopped on Ctrl+C");
        Require(host.Find(accountA, id)!.State == TerminalSessionState.Running, "the program is still running");
        await ToolAsync(tools, "terminal_close", new { session_id = id }, evidence).ConfigureAwait(false);
    }

    private async Task CloseWithChildAsync(JsonObject evidence)
    {
        var outsider = Track(host.Open(accountB, new TerminalLaunch { Name = "outsider", Program = "/bin/sleep", Arguments = new[] { "120" }, WorkingDirectory = folder }));
        var session = Open(accountA, "child");
        var started = await session.WaitAsync(TerminalWaitFor.Text, "waiting> ", Wait).ConfigureAwait(false);
        var child = int.Parse(session.ReadText().Lines.Single(l => l.Text.StartsWith("child=", StringComparison.Ordinal)).Text["child=".Length..], System.Globalization.CultureInfo.InvariantCulture);
        var leader = session.Info.ProcessId!.Value;
        Started.Add(child);
        Require(IsAlive(child) && IsAlive(leader), "the program and its child run");
        var tools = new TerminalToolHandler(host, accountA);
        var closed = await ToolAsync(tools, "terminal_close", new { session_id = session.Id }, evidence).ConfigureAwait(false);
        await Eventually(() => !IsAlive(child) && !IsAlive(leader), "the program and its child ended").ConfigureAwait(false);
        evidence["child"] = child;
        evidence["leader"] = leader;
        evidence["outsiderAlive"] = IsAlive(outsider.Info.ProcessId!.Value);
        Require(IsAlive(outsider.Info.ProcessId!.Value) && outsider.State == TerminalSessionState.Running, "a process outside the session lives on");
        Require(closed.GetProperty("session").GetProperty("state").GetString() == "Closed" && closed.GetProperty("screen").GetString()!.Contains("waiting>", StringComparison.Ordinal), "the final read keeps the last screen");
        var info = session.Info;
        evidence["observedSignal"] = info.Signal;
        evidence["observedExitCode"] = info.ExitCode;
        await outsider.CloseAsync().ConfigureAwait(false);
    }

    private async Task TwoSessionsAsync(JsonObject evidence)
    {
        var first = Open(accountA, "prompt");
        var second = Open(accountA, "live");
        Require(first.Id != second.Id, "each session has its own id");
        await first.WaitAsync(TerminalWaitFor.Text, "Your name? ", Wait).ConfigureAwait(false);
        await second.WaitAsync(TerminalWaitFor.Exit, null, Wait).ConfigureAwait(false);
        evidence["first"] = first.Id + " " + first.State;
        evidence["second"] = second.Id + " " + second.State;
        Require(first.State == TerminalSessionState.Running && second.State == TerminalSessionState.Exited, "one waits while the other ended");
        Require(!first.ReadText().Screen.Any(l => l.Contains("tick", StringComparison.Ordinal)), "their screens stay apart");
        first.TypeFromOwner("Two\r");
        await first.WaitAsync(TerminalWaitFor.Exit, null, Wait).ConfigureAwait(false);
    }

    private async Task DeniedAcrossAccountsAsync(JsonObject evidence)
    {
        var mine = new TerminalToolHandler(host, accountA);
        var theirs = new TerminalToolHandler(host, accountB);
        var id = (await ToolAsync(mine, "terminal_open", new { program = "/bin/bash", arguments = new[] { script, "prompt" } }, evidence).ConfigureAwait(false)).GetProperty("session_id").GetString()!;
        var list = await theirs.ExecuteToolAsync(new ToolCall { Id = "b-list", Name = "terminal_list", ArgumentsJson = "{}" }).ConfigureAwait(false);
        Require(!list.Content.Contains(id, StringComparison.Ordinal), "the other account's list does not show it");
        foreach (var tool in new[] { "terminal_read", "terminal_type", "terminal_wait", "terminal_interrupt", "terminal_close" })
        {
            var result = await theirs.ExecuteToolAsync(new ToolCall { Id = "b-" + tool, Name = tool, ArgumentsJson = JsonSerializer.Serialize(new { session_id = id, text = "x", until = "exit" }) }).ConfigureAwait(false);
            evidence[tool] = result.Content;
            Require(!result.IsSuccess && result.Content.Contains("No terminal session", StringComparison.Ordinal), tool + " refused for the other account");
        }

        Require(host.Find(accountA, id)!.State == TerminalSessionState.Running, "the owner's session is untouched");
        await host.Find(accountA, id)!.CloseAsync().ConfigureAwait(false);
    }

    private async Task SecretFilteringAsync(JsonObject evidence)
    {
        var tools = new TerminalToolHandler(host, accountA);
        var results = new List<string>();
        var opened = await ToolAsync(tools, "terminal_open", new { program = "/bin/bash", arguments = new[] { script, "secret", "launch-secret-value" } }, evidence).ConfigureAwait(false);
        var id = opened.GetProperty("session_id").GetString()!;
        results.Add(opened.GetRawText());
        results.Add((await ToolAsync(tools, "terminal_wait", new { session_id = id, until = "text", text = "done>", timeout_seconds = 15 }, evidence).ConfigureAwait(false)).GetRawText());
        var read = await ToolAsync(tools, "terminal_read", new { session_id = id }, evidence).ConfigureAwait(false);
        results.Add(read.GetRawText());
        results.Add((await ToolAsync(tools, "terminal_close", new { session_id = id }, evidence).ConfigureAwait(false)).GetRawText());
        var everything = string.Join('\n', results.Concat(log));
        foreach (var secret in new[] { "sk-proj-AbCdEf", "hunter2", "abcdefghijklmnopqrstuvwxyz012345", "ghp_0123", "launch-secret-value" })
        {
            Require(!everything.Contains(secret, StringComparison.Ordinal), "hidden from the model and the log: " + secret[..4] + "…");
        }

        Require(read.GetProperty("lines").GetString()!.Contains(SecretFilter.Mask, StringComparison.Ordinal), "masked lines are shown");
        Require(!everything.Contains('\u001B'), "no raw terminal byte in any result");
        evidence["logLines"] = log.Count;
    }

    private async Task OwnerTakesOverAsync(JsonObject evidence)
    {
        var tools = new TerminalToolHandler(host, accountA);
        var id = (await ToolAsync(tools, "terminal_open", new { program = "/bin/bash", arguments = new[] { script, "prompt" } }, evidence).ConfigureAwait(false)).GetProperty("session_id").GetString()!;
        var session = host.Find(accountA, id)!;
        await session.WaitAsync(TerminalWaitFor.Text, "Your name? ", Wait).ConfigureAwait(false);
        var asking = new TaskCompletionSource();
        var release = new TaskCompletionSource<TerminalDecision>();
        var tokenCancelled = false;
        decide = async (request, token) =>
        {
            if (request.Operation != TerminalOperation.Type)
            {
                return TerminalDecision.Approve();
            }

            asking.TrySetResult();
            var decision = await release.Task.ConfigureAwait(false);
            tokenCancelled = token.IsCancellationRequested;
            return decision;
        };
        try
        {
            var pending = tools.ExecuteToolAsync(new ToolCall { Id = "agent-type", Name = "terminal_type", ArgumentsJson = JsonSerializer.Serialize(new { session_id = id, text = "AgentName", keys = new[] { "Return" } }) });
            await asking.Task.ConfigureAwait(false);
            session.TypeFromOwner("Owner\r");
            release.SetResult(TerminalDecision.Approve());
            var result = await pending.ConfigureAwait(false);
            evidence["agentResult"] = result.Content;
            Require(!result.IsSuccess && result.Content.Contains("dropped", StringComparison.Ordinal), "the agent's pending input was dropped");
            Require(tokenCancelled, "the approval screen was told the request went stale");
            await session.WaitAsync(TerminalWaitFor.Exit, null, Wait).ConfigureAwait(false);
            var text = session.ReadText();
            Require(text.Lines.Any(l => l.Text == "Hello, Owner!"), "the owner's answer reached the program");
            Require(!text.Lines.Any(l => l.Text.Contains("AgentName", StringComparison.Ordinal)), "nothing of the agent's was sent");
        }
        finally
        {
            decide = (_, _) => ValueTask.FromResult(TerminalDecision.Approve());
        }
    }

    private static async Task Eventually(Func<bool> condition, string what)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(50).ConfigureAwait(false);
        }

        throw new TimeoutException("Timed out: " + what);
    }

    private sealed class Authorizer : ITerminalAuthorizer
    {
        private readonly Proof proof;

        public Authorizer(Proof proof) => this.proof = proof;

        public ValueTask<TerminalDecision> AuthorizeAsync(TerminalRequest request, CancellationToken cancellationToken)
        {
            lock (proof.requests)
            {
                proof.requests.Add(request);
            }

            return proof.decide(request, cancellationToken);
        }
    }

    private sealed class ListLogger : Microsoft.Extensions.Logging.ILogger
    {
        private readonly List<string> lines;

        public ListLogger(List<string> lines) => this.lines = lines;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (lines)
            {
                lines.Add(formatter(state, exception));
            }
        }
    }
}
