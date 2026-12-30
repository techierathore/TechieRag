using System.Diagnostics;
using System.Text.Json;
using TechieRag.Models;
using Xunit;

namespace TechieRag.Terminals.Tests;

/// <summary>
/// The five weak spots of the second review of TechieRag.Terminals (29 December 2026): a full terminal never holds the
/// owner, close or output back; the rest of a partial write is checked again; private key bodies and hyphen-led
/// password values stay hidden; an endless line is bounded.
/// </summary>
public sealed class SecondReviewTests
{
    private static readonly TerminalScope Scope = new("account-a", "workspace-1");

    /// <summary>Weak spot 1: while the terminal takes no input, the owner's typing returns at once and cancels the
    /// agent's pending input, which reports that nothing was sent.</summary>
    [Fact(DisplayName = "REQ-NFR-008 OwnerWinsWhileTerminalIsFull")]
    public async Task OwnerWinsWhileTerminalIsFull()
    {
        var (host, fake) = Fake(new TerminalOptions { InputWriteLimit = TimeSpan.FromSeconds(5) });
        await using var _ = host;
        fake.Emit("Your name? ");
        fake.Accept = _ => 0;
        var typing = Task.Run(() => Tools(host).ExecuteToolAsync(Call("terminal_type", new { session_id = SessionId(host), text = "Agent", keys = new[] { "Return" } })));
        await Task.Delay(300);
        var owner = Stopwatch.StartNew();
        await Task.Run(() => host.List(Scope).Single().TypeFromOwner("o"));
        Assert.True(owner.Elapsed < TimeSpan.FromSeconds(1), $"the owner waited {owner.Elapsed}");
        var result = await typing.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.False(result.IsSuccess);
        Assert.Contains("owner", result.Content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("nothing was sent", result.Content, StringComparison.Ordinal);
        Assert.Empty(fake.Written);
    }

    /// <summary>Weak spot 1: the rest of a partial write faces the same checks and a time limit; when it is dropped,
    /// the result says exactly how much was sent.</summary>
    [Fact(DisplayName = "REQ-NFR-008 RestOfPartialWriteIsCheckedAgain")]
    public async Task RestOfPartialWriteIsCheckedAgain()
    {
        // The owner types after the first four bytes.
        var (host, fake) = Fake(new TerminalOptions { InputWriteLimit = TimeSpan.FromSeconds(5) });
        await using (host)
        {
            fake.Emit("Your name? ");
            var calls = 0;
            fake.Accept = _ => ++calls == 1 ? 4 : 0;
            var typing = Task.Run(() => Tools(host).ExecuteToolAsync(Call("terminal_type", new { session_id = SessionId(host), text = "Agent007", keys = new[] { "Return" } })));
            await TestProgram.EventuallyAsync(() => calls > 1, "the rest is being offered");
            host.List(Scope).Single().TypeFromOwner("x");
            var result = await typing.WaitAsync(TimeSpan.FromSeconds(2));
            Assert.False(result.IsSuccess);
            Assert.Contains("4 of 9 bytes", result.Content, StringComparison.Ordinal);
            Assert.Contains("owner typed", result.Content, StringComparison.Ordinal);
            Assert.Equal("Agen", fake.Written[0]);
        }

        // A password prompt (echo off) appears after the first four bytes.
        (host, fake) = Fake(new TerminalOptions { InputWriteLimit = TimeSpan.FromSeconds(5) });
        await using (host)
        {
            fake.Emit("Your name? ");
            var calls = 0;
            fake.Accept = _ =>
            {
                if (++calls == 1)
                {
                    return 4;
                }

                fake.Mode = new Pty.TerminalInputMode(false, true);
                return 0;
            };
            var result = await Tools(host).ExecuteToolAsync(Call("terminal_type", new { session_id = SessionId(host), text = "Agent007", keys = new[] { "Return" } })).WaitAsync(TimeSpan.FromSeconds(2));
            Assert.False(result.IsSuccess);
            Assert.Contains("4 of 9 bytes", result.Content, StringComparison.Ordinal);
            Assert.Contains("password", result.Content, StringComparison.Ordinal);
            Assert.Single(fake.Written);
        }

        // The terminal never takes the rest: dropped at the limit.
        (host, fake) = Fake(new TerminalOptions { InputWriteLimit = TimeSpan.FromMilliseconds(400) });
        await using (host)
        {
            fake.Emit("Your name? ");
            var calls = 0;
            fake.Accept = _ => ++calls == 1 ? 4 : 0;
            var result = await Tools(host).ExecuteToolAsync(Call("terminal_type", new { session_id = SessionId(host), text = "Agent007", keys = new[] { "Return" } })).WaitAsync(TimeSpan.FromSeconds(2));
            Assert.False(result.IsSuccess);
            Assert.Contains("4 of 9 bytes", result.Content, StringComparison.Ordinal);
        }
    }

    /// <summary>Weak spot 2, on the Mac: a program that reads no input, with the terminal's input full; the owner's
    /// typing, a read while the program asks the terminal a question, and close all return within a second.</summary>
    [MacTerminalFact(DisplayName = "REQ-FN-078 FullTerminalNeverBlocksCloseOrOwner")]
    public async Task FullTerminalNeverBlocksCloseOrOwner()
    {
        await using var host = new TerminalHost(new TerminalOptions { Enabled = true, CloseGrace = TimeSpan.FromMilliseconds(300) });
        var session = host.Open(Scope, new TerminalLaunch
        {
            Program = "/bin/bash",
            Arguments = new[] { "-c", "stty -icanon; echo ready; sleep 1.5; printf '\\033[6n'; exec sleep 600" },
            WorkingDirectory = Path.GetTempPath(),
        });
        await session.WaitAsync(TerminalWaitFor.Text, "ready", TimeSpan.FromSeconds(10));
        var pid = session.Info.ProcessId!.Value;
        var identity = Pty.UnixProcesses.Identify(pid);
        try
        {
            var big = new string('a', 256 * 1024);
            await Within(() => session.TypeFromOwner(big), "the owner's first typing");
            await Within(() => session.TypeFromOwner("more"), "the owner's typing into a full terminal");
            await Task.Delay(2000);
            await Within(() => session.ReadText(), "a read after the program asked the terminal a question");
            await Within(() => session.CloseAsync().GetAwaiter().GetResult(), "close", seconds: 1 + 0.3);
        }
        finally
        {
            // Only the very process launched here: a reused pid has another start time.
            if (identity is not null && Pty.UnixProcesses.IsStill(identity))
            {
                Process.GetProcessById(pid).Kill();
            }
        }
    }

    /// <summary>Weak spot 3: the body of a private key is hidden in the screen and the history even when its BEGIN line
    /// scrolled away or lies before the cursor read.</summary>
    [Fact(DisplayName = "REQ-NFR-009 PrivateKeyBodyIsHidden")]
    public async Task PrivateKeyBodyIsHidden()
    {
        var (host, fake) = Fake(new TerminalOptions(), rows: 6);
        await using var _ = host;
        var body = Enumerable.Range(0, 10).Select(i => $"MIIEvQIBADANBgkqhkiG9w0BAQEFAASC{i:00}tail").ToList();
        fake.Emit("start\r\n-----BEGIN PRIVATE KEY-----\r\n");
        var tools = Tools(host);
        var cursor = JsonDocument.Parse((await tools.ExecuteToolAsync(Call("terminal_read", new { session_id = SessionId(host) }))).Content).RootElement.GetProperty("next_cursor").GetInt64();
        fake.Emit(string.Join("\r\n", body) + "\r\nZm9v\r\n-----END PRIVATE KEY-----\r\nok> ");
        foreach (var since in new[] { 0L, cursor })
        {
            var root = JsonDocument.Parse((await tools.ExecuteToolAsync(Call("terminal_read", new { session_id = SessionId(host), since }))).Content).RootElement;
            foreach (var field in new[] { "lines", "screen" })
            {
                var text = root.GetProperty(field).GetString()!;
                Assert.DoesNotContain("MIIEvQIBADAN", text, StringComparison.Ordinal);
                Assert.DoesNotContain("Zm9v", text, StringComparison.Ordinal);
            }

            Assert.DoesNotContain("BEGIN PRIVATE KEY", root.GetProperty("screen").GetString()!, StringComparison.Ordinal);
            Assert.Contains("ok>", root.GetProperty("screen").GetString()!, StringComparison.Ordinal);
        }
    }

    /// <summary>Weak spot 3: a password value that begins with a hyphen is hidden as an argument, in text and in logs.</summary>
    [Fact(DisplayName = "REQ-NFR-009 HyphenPasswordValueIsHidden")]
    public async Task HyphenPasswordValueIsHidden()
    {
        var filter = new SecretFilter();
        Assert.Equal(new[] { "--password", SecretFilter.Mask }, filter.FilterArguments(new[] { "--password", "-Hunter2x" }));
        Assert.DoesNotContain("-Hunter2x", filter.Filter("mysql --password -Hunter2x db"), StringComparison.Ordinal);
        var log = new List<string>();
        var backend = new FakeBackend();
        await using var host = new TerminalHost(new TerminalOptions
        {
            Enabled = true, Authorizer = new RecordingAuthorizer(), DefaultWorkingDirectory = Path.GetTempPath(), Logger = new LineLogger(log),
        }, backend);
        var opened = await Tools(host).ExecuteToolAsync(Call("terminal_open", new { program = "/bin/bash", arguments = new[] { "-c", "true", "--password", "-Hunter2x" } }));
        Assert.DoesNotContain("-Hunter2x", opened.Content + string.Join('\n', log), StringComparison.Ordinal);
    }

    /// <summary>Weak spot 4: output without a newline is kept to a bounded line, and the cut is reported in it.</summary>
    [Fact(DisplayName = "REQ-FN-077 EndlessLineIsBounded")]
    public async Task EndlessLineIsBounded()
    {
        var (host, fake) = Fake(new TerminalOptions { LineCharacters = 1000 }, columns: 20);
        await using var _ = host;
        fake.Emit(new string('x', 5000) + "END\r\n");
        var line = host.List(Scope).Single().ReadText().Lines.Single().Text;
        Assert.True(line.Length < 1100, $"the line kept {line.Length} characters");
        Assert.EndsWith("END", line, StringComparison.Ordinal);
        Assert.Contains("characters cut", line, StringComparison.Ordinal);
    }

    private static async Task Within(Action action, string what, double seconds = 1)
    {
        var watch = Stopwatch.StartNew();
        var task = Task.Run(action);
        var finished = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(seconds + 5)));
        Assert.True(finished == task, $"{what} did not return");
        await task;
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(seconds), $"{what} took {watch.Elapsed}");
    }

    private static (TerminalHost Host, FakeProcess Fake) Fake(TerminalOptions shape, int columns = 80, int rows = 24)
    {
        var backend = new FakeBackend();
        var host = new TerminalHost(new TerminalOptions
        {
            Enabled = true,
            Authorizer = new RecordingAuthorizer(),
            DefaultWorkingDirectory = Path.GetTempPath(),
            InputWriteLimit = shape.InputWriteLimit,
            LineCharacters = shape.LineCharacters,
        }, backend);
        host.Open(Scope, new TerminalLaunch { Name = "fake", Program = "/bin/bash", WorkingDirectory = Path.GetTempPath(), Columns = columns, Rows = rows });
        return (host, backend.Started[0]);
    }

    private static string SessionId(TerminalHost host) => host.List(Scope).Single().Id;

    private static TerminalToolHandler Tools(TerminalHost host) => new(host, Scope);

    private static ToolCall Call(string name, object arguments) =>
        new() { Id = "call-" + Guid.NewGuid().ToString("N")[..6], Name = name, ArgumentsJson = JsonSerializer.Serialize(arguments) };

    private sealed class LineLogger : Microsoft.Extensions.Logging.ILogger
    {
        private readonly List<string> lines;

        public LineLogger(List<string> lines) => this.lines = lines;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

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
