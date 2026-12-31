using System.Text.Json;
using TechieRag.Models;
using TechieRag.Terminals.Pty;
using Xunit;

namespace TechieRag.Terminals.Tests;

/// <summary>
/// The third review of TechieRag.Terminals (29 December 2026): nothing is sent after its approval went stale (the rest
/// of a partial write, queued Windows input, an approved Ctrl+C), every model-bound string passes one filter that knows
/// the session's private key blocks, and answers to terminal queries wait for room instead of vanishing.
/// </summary>
public sealed class ThirdReviewTests
{
    private static readonly TerminalScope Scope = new("account-a", "workspace-1");

    /// <summary>Gap 1: after part of an input went in, a changed ordinary prompt (not the echo of the part sent) drops
    /// the rest, and the result says how much was sent; the echo itself lets the rest through.</summary>
    [Fact(DisplayName = "REQ-NFR-008 RestStopsWhenOrdinaryPromptChanges")]
    public async Task RestStopsWhenOrdinaryPromptChanges()
    {
        var (host, fake, _) = Fake();
        await using (host)
        {
            fake.Emit("Your name? ");
            var calls = 0;
            fake.Accept = _ => ++calls switch
            {
                1 => 4,
                2 => EmitAndRefuse(fake, "\r\nYour age? "),
                _ => int.MaxValue,
            };
            var result = await Type(host, "Agent007");
            Assert.False(result.IsSuccess);
            Assert.Contains("4 of 9 bytes", result.Content, StringComparison.Ordinal);
            Assert.Contains("prompt changed", result.Content, StringComparison.Ordinal);
            Assert.Single(fake.Written);
        }

        (host, fake, _) = Fake();
        await using (host)
        {
            fake.Emit("Your name? ");
            var calls = 0;
            fake.Accept = _ => ++calls switch
            {
                1 => 4,
                2 => EmitAndRefuse(fake, "Agen"),
                _ => int.MaxValue,
            };
            var result = await Type(host, "Agent007");
            Assert.True(result.IsSuccess, result.Content);
            Assert.Equal("Agen|t007\r", string.Join('|', fake.Written));
        }
    }

    /// <summary>Gap 2: a full-screen program shows a private key whose BEGIN line then scrolls away, with the cursor on a
    /// body line. No field of any of the seven tools shows a body line (each line is shorter than the plain base64
    /// rule catches): one filter, fed by the session's key-block state, covers every model-bound string.</summary>
    [Fact(DisplayName = "REQ-NFR-009 EveryToolFieldHidesKeyLines")]
    public async Task EveryToolFieldHidesKeyLines()
    {
        var body = new[] { "QmFzZTY0Qm9keUxpbmVPbmUx", "QmFzZTY0Qm9keUxpbmVUd28y", "QmFzZTY0Qm9keUxpbmVUaHJl", "QmFzZTY0Qm9keUxpbmVGb3Vy", "QmFzZTY0Qm9keUxpbmVGaXZl", "QmFzZTY0Qm9keUxpbmVTaXgy" };
        var (host, fake, log) = Fake(rows: 6, columns: 40);
        await using var _ = host;
        var tools = new TerminalToolHandler(host, Scope);
        var id = host.List(Scope).Single().Id;
        // One emission: the BEGIN line has scrolled off the screen before any scan of the screen could see it.
        fake.Emit($"\u001B[?1049h\u001B[H-----BEGIN PRIVATE KEY-----\r\n{body[0]}\r\n{body[1]}\r\n{body[2]}\r\n{body[3]}\r\n{body[4]}\r\n{body[5]}");
        var results = new List<ToolResult>
        {
            await tools.ExecuteToolAsync(Call("terminal_open", new { program = "/bin/bash", arguments = new[] { "-c", body[0] } })),
            await tools.ExecuteToolAsync(Call("terminal_list", new { })),
            await tools.ExecuteToolAsync(Call("terminal_read", new { session_id = id })),
            await tools.ExecuteToolAsync(Call("terminal_wait", new { session_id = id, until = "text", text = "QmFz", timeout_seconds = 1 })),
            await tools.ExecuteToolAsync(Call("terminal_type", new { session_id = id, text = "q" })),
            await tools.ExecuteToolAsync(Call("terminal_interrupt", new { session_id = id })),
            await tools.ExecuteToolAsync(Call("terminal_close", new { session_id = id })),
        };
        var read = JsonDocument.Parse(results[2].Content).RootElement;
        Assert.Contains("prompt_line", results[2].Content, StringComparison.Ordinal);
        Assert.True(read.GetProperty("full_screen_program").GetBoolean());
        foreach (var result in results)
        {
            foreach (var line in body)
            {
                Assert.DoesNotContain(line, result.Content + result.ErrorMessage, StringComparison.Ordinal);
            }
        }

        foreach (var line in body)
        {
            Assert.DoesNotContain(line, string.Join('\n', log), StringComparison.Ordinal);
        }
    }

    /// <summary>Gap 3, the Windows queue itself with a stand-in pipe: queued agent input is asked again right before
    /// delivery and dropped when stale; the owner's typing discards waiting agent input but keeps its own; only
    /// delivered bytes are reported as delivered.</summary>
    [Fact(DisplayName = "REQ-NFR-008 OutboxDropsStaleAgentInput")]
    public void OutboxDropsStaleAgentInput()
    {
        var delivered = new List<string>();
        using var gateOpen = new ManualResetEventSlim(false);
        using var outbox = new InputOutbox(1024, chunk =>
        {
            gateOpen.Wait();
            lock (delivered)
            {
                delivered.Add(System.Text.Encoding.UTF8.GetString(chunk));
            }
        }, "outbox-test");
        var stale = new StandIn(true);
        var fresh = new StandIn(true);
        outbox.TryEnqueue("first"u8, null);
        outbox.TryEnqueue("stale"u8, stale);
        outbox.TryEnqueue("owner1"u8, null);
        outbox.TryEnqueue("agent"u8, fresh);
        stale.Approved = false;
        outbox.DiscardAgentInput();
        outbox.TryEnqueue("owner2"u8, null);
        gateOpen.Set();
        SpinWait.SpinUntil(() => { lock (delivered) { return delivered.Count >= 3; } }, TimeSpan.FromSeconds(5));
        Thread.Sleep(200);
        Assert.Equal(new[] { "first", "owner1", "owner2" }, delivered);
        Assert.Equal(0, stale.DeliveredBytes + fresh.DeliveredBytes);

        // Not discarded, but stale at delivery: dropped; the fresh one is delivered and reported.
        var later = new List<string>();
        using var second = new InputOutbox(1024, chunk => { lock (later) { later.Add(System.Text.Encoding.UTF8.GetString(chunk)); } }, "outbox-test-2");
        var no = new StandIn(false);
        var yes = new StandIn(true);
        second.TryEnqueue("no"u8, no);
        second.TryEnqueue("yes"u8, yes);
        SpinWait.SpinUntil(() => yes.DeliveredBytes == 3, TimeSpan.FromSeconds(5));
        Thread.Sleep(100);
        Assert.Equal(new[] { "yes" }, later);
        Assert.Equal(0, no.DeliveredBytes);
    }

    /// <summary>Gap 4: an answer to a terminal query that a full terminal cannot take waits in a small queue and goes
    /// out when there is room; past the queue's limit an answer is dropped and the drop is logged.</summary>
    [Fact(DisplayName = "REQ-FN-078 QueryAnswerWaitsForRoom")]
    public async Task QueryAnswerWaitsForRoom()
    {
        var (host, fake, log) = Fake();
        await using var _ = host;
        fake.Accept = _ => 0;
        fake.Emit("\u001B[6n");
        Assert.Empty(fake.Written);
        fake.Accept = null;
        await TestProgram.EventuallyAsync(() => fake.Written.Any(w => w.StartsWith("\u001B[", StringComparison.Ordinal) && w.EndsWith('R')), "the answer went out once there was room");

        fake.Accept = _ => 0;
        fake.Emit(string.Concat(Enumerable.Repeat("\u001B[6n", 2000)));
        Assert.Contains(log, line => line.Contains("dropped", StringComparison.Ordinal) && line.Contains("query", StringComparison.Ordinal));
    }

    /// <summary>The fourth way, found by looking for anything sent after its approval went stale: an approved Ctrl+C is
    /// not sent when the owner typed while the approval was pending.</summary>
    [Fact(DisplayName = "REQ-NFR-008 StaleInterruptIsNotSent")]
    public async Task StaleInterruptIsNotSent()
    {
        TerminalHost? hostRef = null;
        var backend = new FakeBackend();
        var host = new TerminalHost(new TerminalOptions
        {
            Enabled = true,
            DefaultWorkingDirectory = Path.GetTempPath(),
            Authorizer = new RecordingAuthorizer((request, _) =>
            {
                if (request.Operation == TerminalOperation.Interrupt)
                {
                    hostRef!.List(Scope).Single().TypeFromOwner("o");
                }

                return ValueTask.FromResult(TerminalDecision.Approve());
            }),
        }, backend);
        hostRef = host;
        await using var _ = host;
        host.Open(Scope, new TerminalLaunch { Name = "fake", Program = "/bin/bash", WorkingDirectory = Path.GetTempPath() });
        var result = await new TerminalToolHandler(host, Scope).ExecuteToolAsync(Call("terminal_interrupt", new { session_id = host.List(Scope).Single().Id }));
        Assert.False(result.IsSuccess);
        Assert.Contains("owner", result.Content, StringComparison.Ordinal);
        Assert.Equal(new[] { "o" }, backend.Started[0].Written);
    }

    private sealed class StandIn : IAgentDelivery
    {
        public StandIn(bool approved) => Approved = approved;

        public bool Approved { get; set; }

        public int DeliveredBytes { get; private set; }

        public bool StillApproved() => Approved;

        public void Delivered(int count) => DeliveredBytes += count;
    }

    private static int EmitAndRefuse(FakeProcess fake, string text)
    {
        fake.Emit(text);
        return 0;
    }

    private static Task<ToolResult> Type(TerminalHost host, string text) =>
        Task.Run(() => new TerminalToolHandler(host, Scope).ExecuteToolAsync(Call("terminal_type", new { session_id = host.List(Scope).Single().Id, text, keys = new[] { "Return" } })));

    private static (TerminalHost Host, FakeProcess Fake, List<string> Log) Fake(int columns = 80, int rows = 24)
    {
        var log = new List<string>();
        var backend = new FakeBackend();
        var host = new TerminalHost(new TerminalOptions
        {
            Enabled = true,
            Authorizer = new RecordingAuthorizer(),
            DefaultWorkingDirectory = Path.GetTempPath(),
            Logger = new LineLogger(log),
        }, backend);
        host.Open(Scope, new TerminalLaunch { Name = "fake", Program = "/bin/bash", WorkingDirectory = Path.GetTempPath(), Columns = columns, Rows = rows });
        return (host, backend.Started[0], log);
    }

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
