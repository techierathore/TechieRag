using System.Diagnostics;
using System.Text.Json;
using TechieRag.Models;
using TechieRag.Terminals.Pty;
using Xunit;

namespace TechieRag.Terminals.Tests;

/// <summary>
/// The eight faults found in review on 2026-12-29 (owner-findings TechieRag, terminals): each test failed before its
/// repair. Faults 1 and 8 run real programs on macOS; the rest use a fake pseudoterminal so the timing is exact.
/// </summary>
public sealed class SafetyRepairTests
{
    private static readonly TerminalScope Scope = new("account-a", "workspace-1");
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    /// <summary>Fault 1: a grandchild that left its parent but kept the session's terminal (and ignores the hang-up)
    /// is ended by close; a program of the same user outside the session lives on.</summary>
    [MacTerminalFact(DisplayName = "REQ-FN-078 CloseEndsGrandchildThatLeftItsParent")]
    public async Task CloseEndsGrandchildThatLeftItsParent()
    {
        await using var host = new TerminalHost(new TerminalOptions { Enabled = true, CloseGrace = TimeSpan.FromMilliseconds(500) });
        using var outsider = Process.Start("/bin/sleep", "60");
        var orphan = 0;
        ProcessIdentity? orphanIdentity = null;
        try
        {
            var session = host.Open(Scope, TestProgram.Launch("orphan"));
            await session.WaitAsync(TerminalWaitFor.Text, "waiting> ", Wait);
            var line = session.ReadText().Lines.Single(l => l.Text.StartsWith("orphan=", StringComparison.Ordinal)).Text;
            orphan = int.Parse(line["orphan=".Length..], System.Globalization.CultureInfo.InvariantCulture);
            orphanIdentity = UnixProcesses.Identify(orphan);
            Assert.True(TestProgram.IsAlive(orphan));
            Assert.DoesNotContain(orphan, Descendants(session.Info.ProcessId!.Value));
            await session.CloseAsync();
            await TestProgram.EventuallyAsync(() => !TestProgram.IsAlive(orphan), "the grandchild on the session's terminal ended");
            Assert.True(TestProgram.IsAlive(outsider.Id), "a program of the same user outside the session lives on");
        }
        finally
        {
            outsider.Kill();
            // Only the very process found above: a reused pid has another start time.
            if (orphanIdentity is not null && UnixProcesses.IsStill(orphanIdentity))
            {
                Process.GetProcessById(orphan).Kill();
            }
        }
    }

    /// <summary>Fault 1: a process is signalled only while it is still the one that was found: same pid and same start
    /// time (a reused pid has another start time).</summary>
    [MacTerminalFact(DisplayName = "REQ-FN-078 SignalNeedsTheSameProcessStillThere")]
    public void SignalNeedsTheSameProcessStillThere()
    {
        var me = UnixProcesses.Identify(Environment.ProcessId);
        Assert.NotNull(me);
        Assert.Equal(Environment.ProcessId, me!.Pid);
        Assert.Equal(UnixProcesses.CurrentUserId(), me.UserId);
        Assert.True(UnixProcesses.IsStill(me));
        Assert.False(UnixProcesses.IsStill(me with { StartMicroseconds = me.StartMicroseconds + 1 }));
        Assert.Null(UnixProcesses.Identify(int.MaxValue - 7));
    }

    /// <summary>Fault 2: owner typing that arrives while approved agent input is being written goes after it, never
    /// between the check and the write.</summary>
    [Fact(DisplayName = "REQ-NFR-008 OwnerTypingDuringAgentWriteGoesAfterIt")]
    public async Task OwnerTypingDuringAgentWriteGoesAfterIt()
    {
        var (host, backend) = FakeHost();
        await using var _ = host;
        var session = host.Open(Scope, FakeLaunch());
        var fake = backend.Started[0];
        fake.Emit("Your name? ");
        var fired = false;
        fake.DuringWrite = text =>
        {
            if (text == "Agent\r" && !fired)
            {
                fired = true;
                Task.Run(() => session.TypeFromOwner("Owner\r")).Wait(TimeSpan.FromMilliseconds(500));
            }
        };
        var result = await Tools(host).ExecuteToolAsync(Call("terminal_type", new { session_id = session.Id, text = "Agent", keys = new[] { "Return" } }));
        Assert.True(result.IsSuccess, result.Content);
        await TestProgram.EventuallyAsync(() => fake.Written.Count == 2, "both inputs written");
        Assert.Equal(new[] { "Agent\r", "Owner\r" }, fake.Written);
    }

    /// <summary>Fault 2: output that arrives while approved agent input is being written is taken after the write; the
    /// input never answers a prompt that appeared after the check.</summary>
    [Fact(DisplayName = "REQ-NFR-008 OutputDuringAgentWriteComesAfterIt")]
    public async Task OutputDuringAgentWriteComesAfterIt()
    {
        var (host, backend) = FakeHost();
        await using var _ = host;
        var session = host.Open(Scope, FakeLaunch());
        var fake = backend.Started[0];
        fake.Emit("Your name? ");
        TerminalPromptKind? kindAtWrite = null;
        fake.DuringWrite = text =>
        {
            if (text == "Agent\r" && kindAtWrite is null)
            {
                Task.Run(() => fake.Emit("\r\nAllow deleting every file? [y/N] ")).Wait(TimeSpan.FromMilliseconds(500));
                kindAtWrite = session.Prompt.Kind;
            }
        };
        var result = await Tools(host).ExecuteToolAsync(Call("terminal_type", new { session_id = session.Id, text = "Agent", keys = new[] { "Return" } }));
        Assert.True(result.IsSuccess, result.Content);
        Assert.Equal(TerminalPromptKind.Question, kindAtWrite);
        await TestProgram.EventuallyAsync(() => session.Prompt.Kind == TerminalPromptKind.Permission, "the later output was taken");
    }

    /// <summary>Fault 3: a changed question above the same prompt line, while approval is pending, drops the input.</summary>
    [Fact(DisplayName = "REQ-NFR-008 ChangedQuestionAboveSamePromptDropsInput")]
    public async Task ChangedQuestionAboveSamePromptDropsInput()
    {
        FakeProcess? fake = null;
        var authorizer = new RecordingAuthorizer((request, _) =>
        {
            if (request.Operation == TerminalOperation.Type)
            {
                // Save the cursor, rewrite the line above, put the cursor back: the prompt line itself is unchanged.
                fake!.Emit("\u001B7\u001B[1;1H\u001B[2KPick a file to delete\u001B8");
            }

            return ValueTask.FromResult(TerminalDecision.Approve());
        });
        var (host, backend) = FakeHost(authorizer);
        await using var _ = host;
        var session = host.Open(Scope, FakeLaunch());
        fake = backend.Started[0];
        fake.Emit("\u001B[2J\u001B[HPick a file to open\r\nfile> ");
        var result = await Tools(host).ExecuteToolAsync(Call("terminal_type", new { session_id = session.Id, text = "notes.txt", keys = new[] { "Return" } }));
        Assert.False(result.IsSuccess);
        Assert.Contains("dropped", result.Content, StringComparison.Ordinal);
        Assert.Empty(fake.Written);
    }

    /// <summary>Fault 3: the prompt's fingerprint covers the lines above the cursor and the kind of prompt.</summary>
    [Fact(DisplayName = "REQ-NFR-008 FingerprintCoversQuestionAndKind")]
    public void FingerprintCoversQuestionAndKind()
    {
        var open = PromptDetector.Detect(new[] { "Pick a file to open", "file>" }, 1, new TerminalInputMode(true, true));
        var delete = PromptDetector.Detect(new[] { "Pick a file to delete", "file>" }, 1, new TerminalInputMode(true, true));
        var hidden = PromptDetector.Detect(new[] { "Pick a file to open", "file>" }, 1, new TerminalInputMode(false, true));
        Assert.NotEqual(open.Fingerprint, delete.Fingerprint);
        Assert.NotEqual(TerminalPromptKind.Secret, open.Kind);
        Assert.Equal(TerminalPromptKind.Secret, hidden.Kind);
        Assert.NotEqual(open.Fingerprint, hidden.Fingerprint);
    }

    /// <summary>Fault 4: the program the owner approves is the exact file launched, found with the launch's own PATH.</summary>
    [Fact(DisplayName = "REQ-NFR-008 LaunchUsesTheApprovedPath")]
    public async Task LaunchUsesTheApprovedPath()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "approved-path-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        try
        {
            var tool = Path.Combine(folder, "tool-approved-1229");
            File.WriteAllText(tool, "#!/bin/sh\necho hi\n");
            File.SetUnixFileMode(tool, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            var authorizer = new RecordingAuthorizer();
            var backend = new FakeBackend();
            await using var host = new TerminalHost(new TerminalOptions
            {
                Enabled = true, Authorizer = authorizer, DefaultWorkingDirectory = folder,
                Environment = new Dictionary<string, string> { ["PATH"] = folder },
            }, backend);
            var result = await Tools(host).ExecuteToolAsync(Call("terminal_open", new { program = "tool-approved-1229" }));
            Assert.True(result.IsSuccess, result.Content);
            var approved = authorizer.Requests.Single(r => r.Operation == TerminalOperation.Open).Program;
            Assert.Equal(tool, approved);
            Assert.Equal(approved, backend.Started.Single().Start.Program);
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Fault 5: in a restricted shell the whole command line is judged when it runs; a line edited with keys
    /// or recalled from history, or one the owner typed into, cannot be known and is left to the owner.</summary>
    [Fact(DisplayName = "REQ-NFR-008 ShellLineIsJudgedWhole")]
    public async Task ShellLineIsJudgedWhole()
    {
        var (host, backend) = FakeHost(policy: new TerminalPolicy { AllowedPrograms = new[] { "echo" } });
        await using var _ = host;
        var tools = Tools(host);

        async Task<(ToolResult Result, FakeProcess Fake, TerminalSession Session)> Fresh(params object[] calls)
        {
            var session = host.Open(Scope, FakeLaunch());
            var fake = backend.Started[^1];
            fake.Emit("$ ");
            ToolResult last = null!;
            foreach (var call in calls)
            {
                last = await tools.ExecuteToolAsync(Call("terminal_type", call, session.Id));
            }

            return (last, fake, session);
        }

        // Typed in parts: "echo a; " is harmless alone, the Return runs "echo a; rm x".
        var parts = await Fresh(new { text = "echo a; " }, new { text = "rm x", keys = new[] { "Return" } });
        Assert.False(parts.Result.IsSuccess);
        Assert.Equal(new[] { "echo a; " }, parts.Fake.Written);

        // Edited with keys: "echo rm -rf x", nine Lefts and five Backspaces leave "rm -rf x" before the Return.
        var edited = await Fresh(new
        {
            text = "echo rm -rf x",
            keys = Enumerable.Repeat("Left", 9).Concat(Enumerable.Repeat("Backspace", 5)).Append("Return").ToArray(),
        });
        Assert.False(edited.Result.IsSuccess);
        Assert.Empty(edited.Fake.Written);

        // Recalled from history: Up then Return runs a line nobody here has seen.
        var recalled = await Fresh(new { keys = new[] { "Up", "Return" } });
        Assert.False(recalled.Result.IsSuccess);
        Assert.Empty(recalled.Fake.Written);

        // The owner typed into the line: a Return from the agent would run text it has not judged.
        var owner = await Fresh();
        owner.Session.TypeFromOwner("rm -rf x");
        var afterOwner = await tools.ExecuteToolAsync(Call("terminal_type", new { keys = new[] { "Return" } }, owner.Session.Id));
        Assert.False(afterOwner.IsSuccess);
        Assert.Equal(new[] { "rm -rf x" }, owner.Fake.Written);

        // A whole allowed line in parts still runs.
        var allowed = await Fresh(new { text = "echo hi" }, new { keys = new[] { "Return" } });
        Assert.True(allowed.Result.IsSuccess, allowed.Result.Content);
        Assert.Equal(new[] { "echo hi", "\r" }, allowed.Fake.Written);
    }

    /// <summary>Fault 6: a password given as a separate argument after its flag is hidden in every result and log.</summary>
    [Fact(DisplayName = "REQ-NFR-009 SeparateSecretArgumentIsHidden")]
    public async Task SeparateSecretArgumentIsHidden()
    {
        var log = new List<string>();
        var (host, _) = FakeHost(logger: new ListLogger(log));
        await using var _host = host;
        var tools = Tools(host);
        var opened = await tools.ExecuteToolAsync(Call("terminal_open", new
        {
            program = "/bin/bash", arguments = new[] { "-c", "true", "--password", "hunter2-xyz", "--api-key", "abcd1234efgh5678" },
        }));
        Assert.True(opened.IsSuccess, opened.Content);
        var id = JsonDocument.Parse(opened.Content).RootElement.GetProperty("session_id").GetString()!;
        var listed = await tools.ExecuteToolAsync(Call("terminal_list", new { }));
        var closed = await tools.ExecuteToolAsync(Call("terminal_close", new { session_id = id }));
        foreach (var text in new[] { opened.Content, listed.Content, closed.Content, string.Join('\n', log) })
        {
            Assert.DoesNotContain("hunter2-xyz", text, StringComparison.Ordinal);
            Assert.DoesNotContain("abcd1234efgh5678", text, StringComparison.Ordinal);
        }

        Assert.Contains("--password", opened.Content, StringComparison.Ordinal);
    }

    /// <summary>Fault 6: a secret split over wrapped screen rows is hidden in the lines and the screen sent to the model.</summary>
    [Fact(DisplayName = "REQ-NFR-009 WrappedSecretIsHidden")]
    public async Task WrappedSecretIsHidden()
    {
        var (host, backend) = FakeHost();
        await using var _ = host;
        var session = host.Open(Scope, FakeLaunch(columns: 20));
        var fake = backend.Started[0];
        fake.Emit("key: sk-proj-AbCdEf0123456789AbCdEf0123456789\r\nok> ");
        var read = await Tools(host).ExecuteToolAsync(Call("terminal_read", new { session_id = session.Id }));
        var root = JsonDocument.Parse(read.Content).RootElement;
        foreach (var field in new[] { "lines", "screen" })
        {
            var joined = root.GetProperty(field).GetString()!.Replace("\n", string.Empty, StringComparison.Ordinal);
            Assert.DoesNotContain("AbCdEf0123456789", joined, StringComparison.Ordinal);
            Assert.Contains(SecretFilter.Mask, joined, StringComparison.Ordinal);
        }
    }

    /// <summary>Fault 7: on Windows, a job object that cannot be made, configured or given the child fails the start and
    /// ends the suspended child before it ever runs (checked here with stand-in steps; the laptop run is still open).</summary>
    [Fact(DisplayName = "REQ-FN-078 FailedJobEndsTheSuspendedChild")]
    public void FailedJobEndsTheSuspendedChild()
    {
        foreach (var failing in new[] { "create", "configure", "assign", "resume" })
        {
            var steps = new StandInSteps(failing);
            var failure = Assert.Throws<TerminalStartException>(() => ChildContainment.Contain(steps));
            Assert.Contains(failing, failure.Message, StringComparison.OrdinalIgnoreCase);
            Assert.True(steps.Killed, failing + ": the child was ended");
            Assert.Equal(failing == "resume", steps.Resumed);
        }

        var good = new StandInSteps(null);
        ChildContainment.Contain(good);
        Assert.True(good.Resumed);
        Assert.False(good.Killed);
    }

    /// <summary>The cause of the REQ-FN-081 interrupt check failing on a busy machine, made certain: when the program
    /// prints "interrupted" and "ready> " before the next wait begins, as a slow machine allows, that wait finds the
    /// prompt at once and returns only lines after its own start, so "interrupted" is missing from it. The lines are
    /// not lost: a read from the cursor taken before the interrupt holds them. The proof app now checks that read.</summary>
    [MacTerminalFact(DisplayName = "REQ-FN-081 InterruptLinesReadFromCursor")]
    public async Task InterruptLinesReadFromCursor()
    {
        await using var host = new TerminalHost(new TerminalOptions { Enabled = true, Authorizer = new RecordingAuthorizer(), DefaultWorkingDirectory = Path.GetTempPath() });
        var tools = Tools(host);
        var opened = await tools.ExecuteToolAsync(Call("terminal_open", new { program = "/bin/bash", arguments = new[] { TestProgram.Script, "interrupt" } }));
        var id = JsonDocument.Parse(opened.Content).RootElement.GetProperty("session_id").GetString()!;
        var working = await tools.ExecuteToolAsync(Call("terminal_wait", new { until = "text", text = "working", timeout_seconds = 10 }, id));
        var cursor = JsonDocument.Parse(working.Content).RootElement.GetProperty("next_cursor").GetInt64();
        Assert.True((await tools.ExecuteToolAsync(Call("terminal_interrupt", new { }, id))).IsSuccess);

        // The slow machine, made certain: everything is printed before the next wait starts.
        var session = host.Find(Scope, id)!;
        await TestProgram.EventuallyAsync(() => session.ReadText().Screen.Any(row => row.StartsWith("ready>", StringComparison.Ordinal)), "the prompt after the interrupt");
        var after = JsonDocument.Parse((await tools.ExecuteToolAsync(Call("terminal_wait", new { until = "text", text = "ready> ", timeout_seconds = 10 }, id))).Content).RootElement;
        Assert.DoesNotContain("interrupted", after.GetProperty("lines").GetString(), StringComparison.Ordinal);
        var read = JsonDocument.Parse((await tools.ExecuteToolAsync(Call("terminal_read", new { since = cursor }, id))).Content).RootElement;
        Assert.Contains("interrupted", read.GetProperty("lines").GetString(), StringComparison.Ordinal);
        Assert.False(read.GetProperty("truncated").GetBoolean());
        await tools.ExecuteToolAsync(Call("terminal_close", new { }, id));
    }

    private static (TerminalHost Host, FakeBackend Backend) FakeHost(ITerminalAuthorizer? authorizer = null, TerminalPolicy? policy = null,
        Microsoft.Extensions.Logging.ILogger? logger = null)
    {
        var backend = new FakeBackend();
        var host = new TerminalHost(new TerminalOptions
        {
            Enabled = true,
            Authorizer = authorizer ?? new RecordingAuthorizer(),
            Policy = policy ?? new TerminalPolicy(),
            DefaultWorkingDirectory = Path.GetTempPath(),
            Logger = logger,
        }, backend);
        return (host, backend);
    }

    private static TerminalLaunch FakeLaunch(int columns = 80) => new()
    {
        Name = "fake", Program = "/bin/bash", Arguments = Array.Empty<string>(), WorkingDirectory = Path.GetTempPath(), Columns = columns, Rows = 24,
    };

    private static TerminalToolHandler Tools(TerminalHost host) => new(host, Scope);

    private static ToolCall Call(string name, object arguments, string? sessionId = null)
    {
        var json = JsonSerializer.SerializeToNode(arguments)!.AsObject();
        if (sessionId is not null)
        {
            json["session_id"] = sessionId;
        }

        return new ToolCall { Id = "call-" + Guid.NewGuid().ToString("N")[..6], Name = name, ArgumentsJson = json.ToJsonString() };
    }

    private static List<int> Descendants(int pid)
    {
        var found = new List<int>();
        var start = new ProcessStartInfo("/usr/bin/pgrep", $"-P {pid}") { RedirectStandardOutput = true };
        using var process = Process.Start(start)!;
        foreach (var line in process.StandardOutput.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var child = int.Parse(line, System.Globalization.CultureInfo.InvariantCulture);
            found.Add(child);
            found.AddRange(Descendants(child));
        }

        process.WaitForExit();
        return found;
    }

    private sealed class StandInSteps : IChildContainment
    {
        private readonly string? failing;

        public StandInSteps(string? failing) => this.failing = failing;

        public bool Killed { get; private set; }

        public bool Resumed { get; private set; }

        public bool CreateJob() => failing != "create";

        public bool ConfigureJob() => failing != "configure";

        public bool AssignToJob() => failing != "assign";

        public bool Resume()
        {
            Resumed = true;
            return failing != "resume";
        }

        public void EndChild() => Killed = true;

        public string LastError() => "stand-in error";
    }

    private sealed class ListLogger : Microsoft.Extensions.Logging.ILogger
    {
        private readonly List<string> lines;

        public ListLogger(List<string> lines) => this.lines = lines;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            lock (lines)
            {
                lines.Add(formatter(state, exception));
            }
        }
    }
}
