using Xunit;

namespace TechieRag.Terminals.Tests;

/// <summary>
/// REQ-FN-074, REQ-FN-076, REQ-FN-077, REQ-FN-078, REQ-FN-079 / BRD-293, BRD-295 to BRD-298: real sessions on this Mac's
/// pseudoterminal, driven through the host the way Chatur and Sevak drive it, with the deterministic test program.
/// The same cases run inside a Mac Catalyst app in the proof app (REQ-FN-081).
/// </summary>
public sealed class TerminalSessionTests : IAsyncLifetime
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly TerminalScope scope = new("account-a", "workspace-1");
    private readonly TerminalHost host = new(new TerminalOptions { Enabled = true, CloseGrace = TimeSpan.FromSeconds(1) });

    /// <inheritdoc />
    public Task InitializeAsync() => Task.CompletedTask;

    /// <inheritdoc />
    public async Task DisposeAsync() => await host.DisposeAsync();

    /// <summary>The program's own terminal is the pseudoterminal: /dev/tty opens in it.</summary>
    [MacTerminalFact(DisplayName = "REQ-FN-074 ProgramGetsControllingTerminal")]
    public async Task ProgramGetsControllingTerminal()
    {
        var session = host.Open(scope, TestProgram.Launch("tty"));
        var end = await session.WaitAsync(TerminalWaitFor.Exit, null, Wait);
        Assert.Equal(TerminalWaitOutcome.Exited, end.Outcome);
        Assert.Contains(end.Text.Lines, l => l.Text.StartsWith("tty=/dev/ttys", StringComparison.Ordinal));
        Assert.Contains(end.Text.Lines, l => l.Text == "devtty=ok");
    }

    /// <summary>A known exit code is reported as observed, with the end time; the session is Exited, not Closed.</summary>
    [MacTerminalFact(DisplayName = "REQ-FN-076 KnownExitCodeIsReported")]
    public async Task KnownExitCodeIsReported()
    {
        var session = host.Open(scope, TestProgram.Launch("exit", "3"));
        await session.WaitAsync(TerminalWaitFor.Exit, null, Wait);
        await TestProgram.EventuallyAsync(() => session.Info.ExitCode is not null, "exit code");
        var info = session.Info;
        Assert.Equal(TerminalSessionState.Exited, info.State);
        Assert.Equal(3, info.ExitCode);
        Assert.Null(info.Signal);
        Assert.NotNull(info.EndedAt);
        Assert.NotNull(info.ProcessId);
        Assert.NotNull(info.LastOutputAt);
        Assert.Equal(new[] { TestProgram.Script, "exit", "3" }, info.Arguments);
    }

    /// <summary>A missing program and a missing folder fail to start, with the reason and no exit code.</summary>
    [MacTerminalFact(DisplayName = "REQ-FN-076 MissingProgramFailsToStart")]
    public void MissingProgramFailsToStart()
    {
        var missing = host.Open(scope, new TerminalLaunch { Program = "no-such-program-1229", WorkingDirectory = Path.GetTempPath() });
        Assert.Equal(TerminalSessionState.FailedToStart, missing.Info.State);
        Assert.Null(missing.Info.ExitCode);
        Assert.Contains("not found", missing.Info.Failure, StringComparison.Ordinal);
        var noFolder = host.Open(scope, new TerminalLaunch { Program = "/bin/bash", WorkingDirectory = "/no/such/folder/1229" });
        Assert.Equal(TerminalSessionState.FailedToStart, noFolder.Info.State);
        Assert.Contains(missing, host.List(scope));
    }

    /// <summary>A prompt without a newline is seen on the screen and reported to the host with its line; the answer
    /// reaches the program.</summary>
    [MacTerminalFact(DisplayName = "REQ-FN-079 PromptWithoutNewlineIsAnswered")]
    public async Task PromptWithoutNewlineIsAnswered()
    {
        var raised = new List<TerminalPrompt>();
        host.PossibleInputRequest += (_, e) => raised.Add(e.Value);
        var session = host.Open(scope, TestProgram.Launch("prompt"));
        var asked = await session.WaitAsync(TerminalWaitFor.Text, "Your name? ", Wait);
        Assert.Equal(TerminalWaitOutcome.TextFound, asked.Outcome);
        await TestProgram.EventuallyAsync(() => raised.Count > 0, "prompt event");
        Assert.Equal("Your name?", raised[0].CursorLine);
        Assert.True(session.Prompt.IsPossibleWait);
        session.TypeFromOwner("Ravi\r");
        await session.WaitAsync(TerminalWaitFor.Exit, null, Wait);
        Assert.Contains(session.ReadText().Lines, l => l.Text == "Hello, Ravi!");
    }

    /// <summary>Output arrives while the program runs, before it ends, and streams raw to the local window in order.</summary>
    [MacTerminalFact(DisplayName = "REQ-FN-077 LiveOutputStreamsBeforeExit")]
    public async Task LiveOutputStreamsBeforeExit()
    {
        var chunks = new List<long>();
        var session = host.Open(scope, TestProgram.Launch("live"));
        session.OutputReceived += (_, c) => chunks.Add(c.Sequence);
        var first = await session.WaitAsync(TerminalWaitFor.Text, "tick 2", Wait);
        Assert.Equal(TerminalSessionState.Running, first.Text.Session.State);
        await session.WaitAsync(TerminalWaitFor.Exit, null, Wait);
        Assert.Equal(Enumerable.Range(1, 5).Select(i => $"tick {i}"), session.ReadText().Lines.Select(l => l.Text).Where(t => t.StartsWith("tick", StringComparison.Ordinal)));
        Assert.Equal(chunks.OrderBy(s => s), chunks);
        var raw = session.ReadRaw(0);
        Assert.False(raw.Truncated);
        Assert.Contains("tick 5", System.Text.Encoding.UTF8.GetString(raw.Chunks.SelectMany(c => c.Data).ToArray()), StringComparison.Ordinal);
    }

    /// <summary>A full-screen redraw on the alternate screen, with overwrites and a character written in two halves,
    /// reads back as the final frame; leaving restores the main screen.</summary>
    [MacTerminalFact(DisplayName = "REQ-FN-077 FullScreenRedrawReadsFinalFrame")]
    public async Task FullScreenRedrawReadsFinalFrame()
    {
        var session = host.Open(scope, TestProgram.Launch("redraw"));
        var drawn = await session.WaitAsync(TerminalWaitFor.Text, "press q", Wait);
        Assert.True(drawn.Text.AlternateScreen);
        Assert.Equal("| FRAME 3 of 3     |", drawn.Text.Screen[1]);
        Assert.Equal("| done café 漢     |", drawn.Text.Screen[2]);
        Assert.DoesNotContain(drawn.Text.Screen, l => l.Contains("FRAME 1", StringComparison.Ordinal) || l.Contains('\u001B'));
        session.TypeFromOwner("q");
        var end = await session.WaitAsync(TerminalWaitFor.Exit, null, Wait);
        Assert.False(end.Text.AlternateScreen);
        Assert.Contains(session.ReadText().Lines, l => l.Text == "left full screen");
    }

    /// <summary>A resize reaches the program, which prints its new size.</summary>
    [MacTerminalFact(DisplayName = "REQ-FN-078 ResizeReachesProgram")]
    public async Task ResizeReachesProgram()
    {
        var session = host.Open(scope, TestProgram.Launch("size"));
        await session.WaitAsync(TerminalWaitFor.Text, "size 24 80", Wait);
        session.Resize(100, 30);
        var resized = await session.WaitAsync(TerminalWaitFor.Text, "size 30 100", Wait);
        Assert.Equal(TerminalWaitOutcome.TextFound, resized.Outcome);
        Assert.Equal(100, session.Info.Columns);
        session.TypeFromOwner("q");
        await session.WaitAsync(TerminalWaitFor.Exit, null, Wait);
    }

    /// <summary>Interrupting stops the running command and leaves the session live; closing is a separate step.</summary>
    [MacTerminalFact(DisplayName = "REQ-FN-078 InterruptLeavesSessionOpen")]
    public async Task InterruptLeavesSessionOpen()
    {
        var session = host.Open(scope, TestProgram.Launch("interrupt"));
        await session.WaitAsync(TerminalWaitFor.Text, "working", Wait);
        session.Interrupt();
        var after = await session.WaitAsync(TerminalWaitFor.Text, "ready> ", Wait);
        Assert.Equal(TerminalWaitOutcome.TextFound, after.Outcome);
        Assert.Contains(session.ReadText().Lines, l => l.Text.EndsWith("interrupted", StringComparison.Ordinal));
        Assert.Equal(TerminalSessionState.Running, session.State);
        session.TypeFromOwner("x\r");
        await session.WaitAsync(TerminalWaitFor.Exit, null, Wait);
        await TestProgram.EventuallyAsync(() => session.Info.ExitCode == 0, "exit 0 after the interrupt");
    }

    /// <summary>Closing with a child running ends the program and its child only; a process started outside the
    /// session lives on; the last screen and the result stay for a final read; resources are released.</summary>
    [MacTerminalFact(DisplayName = "REQ-FN-078 CloseEndsOnlyOwnedProcesses")]
    public async Task CloseEndsOnlyOwnedProcesses()
    {
        using var outsider = System.Diagnostics.Process.Start("/bin/sleep", "60");
        var session = host.Open(scope, TestProgram.Launch("child"));
        await session.WaitAsync(TerminalWaitFor.Text, "waiting> ", Wait);
        var childLine = session.ReadText().Lines.Single(l => l.Text.StartsWith("child=", StringComparison.Ordinal)).Text;
        var child = int.Parse(childLine["child=".Length..], System.Globalization.CultureInfo.InvariantCulture);
        var leader = session.Info.ProcessId!.Value;
        Assert.True(TestProgram.IsAlive(child));
        await session.CloseAsync();
        await TestProgram.EventuallyAsync(() => !TestProgram.IsAlive(child) && !TestProgram.IsAlive(leader), "session processes ended");
        Assert.True(TestProgram.IsAlive(outsider.Id));
        var final = session.ReadText();
        Assert.Equal(TerminalSessionState.Closed, final.Session.State);
        Assert.Contains("waiting>", final.Screen, StringComparer.Ordinal);
        Assert.NotNull(final.Session.Signal ?? final.Session.ExitCode);
        Assert.Throws<InvalidOperationException>(() => session.TypeFromOwner("late"));
        outsider.Kill();
    }

    /// <summary>Two sessions run at once with their own ids, screens and results; names may repeat.</summary>
    [MacTerminalFact(DisplayName = "REQ-FN-076 TwoSessionsRunAtOnce")]
    public async Task TwoSessionsRunAtOnce()
    {
        var first = host.Open(scope, TestProgram.Launch("prompt"));
        var second = host.Open(scope, TestProgram.Launch("live"));
        Assert.NotEqual(first.Id, second.Id);
        await first.WaitAsync(TerminalWaitFor.Text, "Your name? ", Wait);
        await second.WaitAsync(TerminalWaitFor.Exit, null, Wait);
        Assert.Equal(TerminalSessionState.Running, first.State);
        Assert.Equal(TerminalSessionState.Exited, second.State);
        Assert.DoesNotContain(first.ReadText().Screen, l => l.Contains("tick", StringComparison.Ordinal));
        Assert.Equal(2, host.List(scope).Count);
        first.TypeFromOwner("A\r");
        await first.WaitAsync(TerminalWaitFor.Exit, null, Wait);
    }

    /// <summary>Lines read from a cursor come in order with the next cursor; a cursor older than the bounded history
    /// reports the loss.</summary>
    [MacTerminalFact(DisplayName = "REQ-FN-077 OldCursorReportsTruncation")]
    public async Task OldCursorReportsTruncation()
    {
        await using var small = new TerminalHost(new TerminalOptions { Enabled = true, TranscriptLines = 2, HistoryBytes = 16 });
        var session = small.Open(scope, TestProgram.Launch("live"));
        await session.WaitAsync(TerminalWaitFor.Exit, null, Wait);
        await TestProgram.EventuallyAsync(() => session.ReadText().NextCursor >= 5, "all lines");
        var read = session.ReadText(0);
        Assert.True(read.Truncated);
        Assert.Equal(2, read.Lines.Count);
        var fresh = session.ReadText(read.NextCursor);
        Assert.False(fresh.Truncated);
        Assert.Empty(fresh.Lines);
        Assert.True(session.ReadRaw(0).Truncated);
    }

    /// <summary>A cancelled wait throws for the caller only; the session stays live and answers afterwards.</summary>
    [MacTerminalFact(DisplayName = "REQ-FN-079 CancelledWaitLeavesSessionAlive")]
    public async Task CancelledWaitLeavesSessionAlive()
    {
        var session = host.Open(scope, TestProgram.Launch("prompt"));
        await session.WaitAsync(TerminalWaitFor.Text, "Your name? ", Wait);
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(300));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.WaitAsync(TerminalWaitFor.Exit, null, TimeSpan.FromSeconds(30), cancel.Token));
        Assert.Equal(TerminalSessionState.Running, session.State);
        var timed = await session.WaitAsync(TerminalWaitFor.Output, null, TimeSpan.FromMilliseconds(300));
        Assert.Equal(TerminalWaitOutcome.TimedOut, timed.Outcome);
        session.TypeFromOwner("B\r");
        Assert.Equal(TerminalWaitOutcome.Exited, (await session.WaitAsync(TerminalWaitFor.Exit, null, Wait)).Outcome);
    }
}
