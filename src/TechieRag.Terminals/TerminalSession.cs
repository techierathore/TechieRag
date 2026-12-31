using System.Text;
using Microsoft.Extensions.Logging;
using TechieRag.Terminals.Pty;
using TechieRag.Terminals.Screen;

namespace TechieRag.Terminals;

/// <summary>What a wait ends on (REQ-FN-079).</summary>
public enum TerminalWaitFor
{
    /// <summary>The launched program ends.</summary>
    Exit,

    /// <summary>Any new output.</summary>
    Output,

    /// <summary>A given text appears on the screen or in a completed line.</summary>
    Text,
}

/// <summary>Why a wait ended.</summary>
public enum TerminalWaitOutcome
{
    /// <summary>The program ended (or the session closed).</summary>
    Exited,

    /// <summary>New output arrived.</summary>
    Output,

    /// <summary>The text appeared.</summary>
    TextFound,

    /// <summary>The time limit passed; the session is untouched.</summary>
    TimedOut,
}

/// <summary>One completed line of output with its number.</summary>
/// <param name="Number">The line number, from 1, never reused in a session.</param>
/// <param name="Text">The plain text.</param>
public sealed record TerminalLine(long Number, string Text);

/// <summary>A plain-text read (REQ-FN-077): the completed lines after a cursor and the current screen.</summary>
/// <param name="Session">The session as it stands.</param>
/// <param name="Lines">Completed lines after the cursor, oldest first.</param>
/// <param name="NextCursor">Pass this as the cursor of the next read.</param>
/// <param name="Truncated">True when lines after the cursor had already left the bounded history.</param>
/// <param name="FirstAvailableLine">The oldest line number still kept.</param>
/// <param name="Screen">The screen rows as plain text.</param>
/// <param name="CursorRow">The cursor row.</param>
/// <param name="CursorColumn">The cursor column.</param>
/// <param name="AlternateScreen">Whether a full-screen program owns the screen.</param>
/// <param name="Title">The window title the program set.</param>
/// <param name="Prompt">Evidence of a possible wait for input.</param>
public sealed record TerminalText(
    TerminalSessionInfo Session,
    IReadOnlyList<TerminalLine> Lines,
    long NextCursor,
    bool Truncated,
    long FirstAvailableLine,
    IReadOnlyList<string> Screen,
    int CursorRow,
    int CursorColumn,
    bool AlternateScreen,
    string? Title,
    TerminalPrompt Prompt)
{
    /// <summary>For each screen row, whether its text carries on in the next row (the program wrote past the edge).</summary>
    public IReadOnlyList<bool> ScreenWraps { get; init; } = Array.Empty<bool>();

    /// <summary>The screen width in cells.</summary>
    public int Columns { get; init; }
}

/// <summary>Raw output for the host's local terminal window; never for the model.</summary>
/// <param name="Sequence">The chunk's number, from 1.</param>
/// <param name="Data">The bytes as the program wrote them.</param>
public sealed record TerminalChunk(long Sequence, byte[] Data);

/// <summary>Raw chunks after a sequence number, for the local window to catch up.</summary>
/// <param name="Chunks">The chunks.</param>
/// <param name="NextSequence">Pass this to the next call.</param>
/// <param name="Truncated">True when chunks after the given number had left the bounded history.</param>
public sealed record TerminalRawRead(IReadOnlyList<TerminalChunk> Chunks, long NextSequence, bool Truncated);

/// <summary>The end of a wait.</summary>
/// <param name="Outcome">Why it ended.</param>
/// <param name="Text">The read at that moment.</param>
public sealed record TerminalWaitResult(TerminalWaitOutcome Outcome, TerminalText Text);

/// <summary>
/// One program in one pseudoterminal, kept by the host across chat turns (REQ-FN-076). The host's window shows the
/// raw bytes (<see cref="OutputReceived"/>, <see cref="ReadRaw"/>); the model gets plain text through the tools only.
/// </summary>
public sealed class TerminalSession : IAsyncDisposable
{
    private readonly object gate = new();

    // Taken before gate by every writer of input (owner, agent, interrupt), so input is written in one order and the
    // agent's check-and-write is one step against owner input. Output processing takes gate only.
    private readonly object inputGate = new();
    private readonly TerminalOptions options;
    private readonly SecretFilter filter;
    private readonly LinkedList<TerminalChunk> history = new();
    private readonly LinkedList<TerminalLine> transcript = new();
    private readonly TerminalScreen? screen;
    private IPseudoTerminalProcess? process;
    private TaskCompletionSource changed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    // The agent input in progress, from its ticket (before approval) to its last byte delivered; null when none.
    private AgentInput? currentAgentInput;
    private long rawSequence;
    private long historyBytes;
    private long lineNumber;
    // Every owner action in this session: typing, paste, the owner's Ctrl+C, resize, close.
    private long ownerActions;
    private string promptFingerprint = string.Empty;

    // The shell command line as the agent's own input left it; null once it cannot be known (owner typing, history,
    // completion or cursor keys). A shell starts on an empty line.
    private string? agentLine = string.Empty;
    private readonly StringBuilder wrappedLine = new();

    // The owner's bytes the terminal has not taken yet, oldest first (guarded by inputGate). Never written blocking:
    // a full terminal must not hold the owner, close, output or the agent back.
    private readonly Queue<byte[]> ownerOutbox = new();
    private int ownerOutboxOffset;
    private long ownerOutboxBytes;
    private bool ownerFlushRunning;
    private long wrappedCut;

    // The one entrance filter for private key blocks: reads the raw output before the screen model does.
    private readonly KeyBlockScanner keyScanner;

    // Answers to terminal queries a full terminal could not take yet (guarded by gate), bounded.
    private const int QueryAnswerLimit = 4096;
    private readonly Queue<byte[]> queryAnswers = new();
    private int queryAnswerBytes;
    private bool queryFlushRunning;
    private TerminalPrompt prompt = new(TerminalPromptKind.None, string.Empty, Array.Empty<string>(), string.Empty);
    private TerminalSessionState state;
    private int? processId;
    private int? exitCode;
    private int? signal;
    private DateTimeOffset? lastOutputAt;
    private DateTimeOffset? endedAt;
    private string? failure;
    private bool outputEnded;
    private bool released;
    private int columns;
    private int rows;

    internal TerminalSession(string id, TerminalScope scope, string name, string program, IReadOnlyList<string> arguments,
        string workingDirectory, int columns, int rows, TerminalOptions options, SecretFilter filter)
    {
        Id = id;
        Scope = scope;
        Name = name;
        Program = program;
        Arguments = arguments;
        WorkingDirectory = workingDirectory;
        this.columns = columns;
        this.rows = rows;
        this.options = options;
        this.filter = filter;
        keyScanner = new KeyBlockScanner(filter.AddKeyLine);
        StartedAt = DateTimeOffset.UtcNow;
        screen = new TerminalScreen(columns, rows, options.AnswerTerminalQueries ? ReplyToQuery : null, CommitLine);
    }

    /// <summary>Raw output as it arrives, for the local window only.</summary>
    public event EventHandler<TerminalChunk>? OutputReceived;

    /// <summary>The screen shows a possible request for input; the lines are for the owner.</summary>
    public event EventHandler<TerminalPrompt>? PossibleInputRequest;

    /// <summary>The launched program ended or the session closed.</summary>
    public event EventHandler<TerminalSessionInfo>? Ended;

    /// <summary>The owner typed into the session; pending agent input was dropped.</summary>
    public event EventHandler? OwnerTookOver;

    /// <summary>The unique id.</summary>
    public string Id { get; }

    /// <summary>The label.</summary>
    public string Name { get; }

    /// <summary>The scope that opened it.</summary>
    public TerminalScope Scope { get; }

    /// <summary>The resolved program.</summary>
    public string Program { get; }

    /// <summary>The arguments.</summary>
    public IReadOnlyList<string> Arguments { get; }

    /// <summary>The working folder.</summary>
    public string WorkingDirectory { get; }

    /// <summary>When it was launched.</summary>
    public DateTimeOffset StartedAt { get; }

    /// <summary>The state now.</summary>
    public TerminalSessionState State
    {
        get
        {
            lock (gate)
            {
                return state;
            }
        }
    }

    /// <summary>A snapshot of what is known.</summary>
    public TerminalSessionInfo Info
    {
        get
        {
            lock (gate)
            {
                return InfoLocked();
            }
        }
    }

    /// <summary>The evidence of a possible wait, as of the last output.</summary>
    public TerminalPrompt Prompt
    {
        get
        {
            lock (gate)
            {
                return prompt;
            }
        }
    }

    /// <summary>Raw chunks after <paramref name="afterSequence"/>, for the local window.</summary>
    /// <param name="afterSequence">The last sequence number the window has; 0 for everything kept.</param>
    /// <returns>The chunks and whether some had already left the history.</returns>
    public TerminalRawRead ReadRaw(long afterSequence)
    {
        lock (gate)
        {
            var chunks = history.Where(c => c.Sequence > afterSequence).ToList();
            var oldest = history.First?.Value.Sequence ?? rawSequence + 1;
            return new TerminalRawRead(chunks, rawSequence, afterSequence + 1 < oldest && rawSequence > afterSequence);
        }
    }

    /// <summary>The plain text after a line cursor and the current screen, unfiltered: this is the owner's own view.
    /// The tools filter it before it reaches the model.</summary>
    /// <param name="afterLine">The cursor from the last read; 0 for everything kept.</param>
    /// <param name="maxLines">Most lines returned (the newest are kept).</param>
    /// <returns>The read.</returns>
    public TerminalText ReadText(long afterLine = 0, int maxLines = 200)
    {
        lock (gate)
        {
            return TextLocked(afterLine, maxLines);
        }
    }

    /// <summary>Text the owner typed in the local window; drops any pending agent input (REQ-NFR-008).</summary>
    /// <param name="text">The text, sent as it is.</param>
    public void TypeFromOwner(string text) => SendFromOwner(Encoding.UTF8.GetBytes(text));

    /// <summary>A key the owner pressed in the local window; drops any pending agent input.</summary>
    /// <param name="key">The key.</param>
    public void PressFromOwner(TerminalKey key) => SendFromOwner(Encode(Array.Empty<char>(), new[] { key }));

    /// <summary>Bytes from the owner's terminal window as they are (the window encodes keys itself).</summary>
    /// <param name="data">The bytes.</param>
    public void SendFromOwner(ReadOnlySpan<byte> data)
    {
        AgentInput? stale;
        lock (inputGate)
        {
            lock (gate)
            {
                stale = OwnerActedLocked("The owner typed into the terminal.");
            }

            stale?.Source.Cancel();
            var running = RequireProcess();

            // Agent input a terminal only queued (Windows) must not reach the program after the owner took over.
            running.DiscardAgentInput();
            if (ownerOutboxBytes + data.Length > options.HistoryBytes)
            {
                throw new InvalidOperationException($"The terminal is not taking input; {ownerOutboxBytes} bytes of the owner's typing are still waiting.");
            }

            ownerOutbox.Enqueue(data.ToArray());
            ownerOutboxBytes += data.Length;
            FlushOwnerLocked(running);
            if (ownerOutboxBytes > 0 && !ownerFlushRunning)
            {
                ownerFlushRunning = true;
                _ = Task.Run(FlushOwnerLaterAsync);
            }
        }

        OwnerTookOver?.Invoke(this, EventArgs.Empty);
        Pulse();
    }

    /// <summary>Gives the terminal as much of the owner's waiting typing as it takes now, never blocking. inputGate is
    /// held by the caller.</summary>
    private void FlushOwnerLocked(IPseudoTerminalProcess running)
    {
        try
        {
            while (ownerOutbox.Count > 0)
            {
                var head = ownerOutbox.Peek();
                var taken = running.TryWrite(head.AsSpan(ownerOutboxOffset));
                if (taken <= 0)
                {
                    return;
                }

                ownerOutboxOffset += taken;
                ownerOutboxBytes -= taken;
                if (ownerOutboxOffset == head.Length)
                {
                    ownerOutbox.Dequeue();
                    ownerOutboxOffset = 0;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            DropOwnerOutboxLocked();
        }
    }

    private void DropOwnerOutboxLocked()
    {
        ownerOutbox.Clear();
        ownerOutboxOffset = 0;
        ownerOutboxBytes = 0;
    }

    private async Task FlushOwnerLaterAsync()
    {
        while (true)
        {
            await Task.Delay(10).ConfigureAwait(false);
            lock (inputGate)
            {
                IPseudoTerminalProcess? running;
                lock (gate)
                {
                    running = state == TerminalSessionState.Running ? process : null;
                }

                if (running is null)
                {
                    DropOwnerOutboxLocked();
                }
                else
                {
                    FlushOwnerLocked(running);
                }

                if (ownerOutboxBytes == 0)
                {
                    ownerFlushRunning = false;
                    return;
                }
            }
        }
    }

    /// <summary>Changes the terminal size; the program is told (REQ-FN-078).</summary>
    /// <param name="newColumns">Width.</param>
    /// <param name="newRows">Height.</param>
    public void Resize(int newColumns, int newRows)
    {
        if (newColumns < 2 || newRows < 2 || newColumns > 1000 || newRows > 1000)
        {
            throw new ArgumentOutOfRangeException(nameof(newColumns), "A terminal is 2 to 1000 cells each way.");
        }

        AgentInput? stale;
        lock (gate)
        {
            RequireProcess().Resize(newColumns, newRows);
            screen!.Resize(newColumns, newRows);
            columns = newColumns;
            rows = newRows;
            stale = OwnerActedLocked("The owner resized the terminal.");
        }

        stale?.Source.Cancel();

        Pulse();
    }

    /// <summary>The owner's Ctrl+C (from the host's window). Like any owner action it ends pending agent input. The
    /// session stays open; whether the program stops is its own choice. The agent's Ctrl+C goes through
    /// <see cref="BeginAgentInput"/> and its approval like any other agent input.</summary>
    public void Interrupt() => SendFromOwner(new byte[] { 3 });

    /// <summary>Records an owner action and ends the agent input in progress; agent input a backend only queued is
    /// discarded. gate is held by the caller; cancel the returned input's token outside the lock.</summary>
    private AgentInput? OwnerActedLocked(string what)
    {
        ownerActions++;
        agentLine = null;
        if (state == TerminalSessionState.Running)
        {
            try
            {
                process?.DiscardAgentInput();
            }
            catch (ObjectDisposedException)
            {
                // Closed meanwhile.
            }
        }

        return EndAgentInputLocked(what);
    }

    /// <summary>Ends the agent input in progress, if any; nothing more of it is delivered. gate is held by the caller.</summary>
    private AgentInput? EndAgentInputLocked(string why)
    {
        var current = currentAgentInput;
        if (current is null)
        {
            return null;
        }

        currentAgentInput = null;
        current.Ended ??= why;
        if (current.Delivered > 0)
        {
            agentLine = null;
        }

        return current;
    }

    /// <summary>Waits for exit, new output or a text, up to a time limit. Cancelling leaves the session alive.</summary>
    /// <param name="until">What to wait for.</param>
    /// <param name="text">The text, for <see cref="TerminalWaitFor.Text"/>.</param>
    /// <param name="timeout">The limit.</param>
    /// <param name="cancellationToken">Cancels the wait only.</param>
    /// <returns>Why it ended and the read at that moment.</returns>
    public async Task<TerminalWaitResult> WaitAsync(TerminalWaitFor until, string? text, TimeSpan timeout, CancellationToken cancellationToken = default)
    {
        if (until == TerminalWaitFor.Text && string.IsNullOrEmpty(text))
        {
            throw new ArgumentException("A wait for text needs the text.", nameof(text));
        }

        long startSequence;
        long startLine;
        lock (gate)
        {
            startSequence = rawSequence;
            startLine = lineNumber;
        }

        var deadline = DateTime.UtcNow + timeout;
        while (true)
        {
            Task pulse;
            lock (gate)
            {
                if (until == TerminalWaitFor.Output && rawSequence > startSequence)
                {
                    return new TerminalWaitResult(TerminalWaitOutcome.Output, TextLocked(startLine, 200));
                }

                if (until == TerminalWaitFor.Text && ContainsLocked(text!, startLine))
                {
                    return new TerminalWaitResult(TerminalWaitOutcome.TextFound, TextLocked(startLine, 200));
                }

                if (state != TerminalSessionState.Running)
                {
                    return new TerminalWaitResult(TerminalWaitOutcome.Exited, TextLocked(startLine, 200));
                }

                pulse = changed.Task;
            }

            var remaining = deadline - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero)
            {
                lock (gate)
                {
                    return new TerminalWaitResult(TerminalWaitOutcome.TimedOut, TextLocked(startLine, 200));
                }
            }

            await Task.WhenAny(pulse, Task.Delay(remaining, cancellationToken)).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
        }
    }

    /// <summary>Closes the session: ends the launched program and its own processes only, releases the terminal, and
    /// keeps the last screen and result for a final read (REQ-FN-078).</summary>
    /// <returns>Completes when everything has ended.</returns>
    public async Task CloseAsync()
    {
        IPseudoTerminalProcess? running;
        AgentInput? stale;
        lock (gate)
        {
            if (state == TerminalSessionState.FailedToStart || released)
            {
                return;
            }

            if (state == TerminalSessionState.Running)
            {
                state = TerminalSessionState.Closed;
                endedAt = DateTimeOffset.UtcNow;
            }

            running = process;
            stale = OwnerActedLocked("The session was closed.");
        }

        stale?.Source.Cancel();

        if (running is not null)
        {
            await running.TerminateAsync(options.CloseGrace).ConfigureAwait(false);
            await Task.WhenAny(running.Exited, Task.Delay(TimeSpan.FromSeconds(1))).ConfigureAwait(false);
            Release(force: true);
        }

        Log("closed");
        Pulse();
        Ended?.Invoke(this, Info);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync() => await CloseAsync().ConfigureAwait(false);

    internal void Start(IPseudoTerminalBackend backend, IReadOnlyDictionary<string, string> environment)
    {
        IPseudoTerminalProcess started;
        try
        {
            started = backend.Start(new PseudoTerminalStart(Program, Arguments, WorkingDirectory, environment, columns, rows));
        }
        catch (Exception exception) when (exception is TerminalStartException or PlatformNotSupportedException or DllNotFoundException or EntryPointNotFoundException)
        {
            Fail(exception.Message);
            return;
        }

        lock (gate)
        {
            process = started;
            processId = started.ProcessId;
            state = TerminalSessionState.Running;
        }

        started.Exited.ContinueWith(task => OnExited(task.Result), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
        started.StartReading(OnOutput, OnOutputEnded);
        Log("opened");
    }

    internal void Fail(string reason)
    {
        lock (gate)
        {
            state = TerminalSessionState.FailedToStart;
            failure = reason;
            endedAt = DateTimeOffset.UtcNow;
            released = true;
        }

        Log("failed to start: " + reason);
        Pulse();
    }

    /// <summary>Opens an agent input: taken before the owner is asked, it holds the evidence the approval rests on.
    /// Any owner action, a changed prompt or a newer agent input ends it.</summary>
    /// <param name="interrupt">True for the agent's Ctrl+C, which may be sent at a password or permission prompt (it
    /// answers nothing) but goes stale like any other input.</param>
    internal AgentInput BeginAgentInput(bool interrupt = false)
    {
        AgentInput? replaced;
        AgentInput input;
        lock (gate)
        {
            replaced = EndAgentInputLocked("A newer agent input replaced this one.");
            input = new AgentInput(this, ownerActions, promptFingerprint, prompt, agentLine, interrupt);
            currentAgentInput = input;
        }

        replaced?.Source.Cancel();
        return input;
    }

    /// <summary>Drops an input that was refused before approval.</summary>
    internal void AbandonAgentInput(AgentInput input)
    {
        lock (gate)
        {
            input.Ended ??= "Refused.";
            if (ReferenceEquals(currentAgentInput, input))
            {
                currentAgentInput = null;
            }
        }
    }

    /// <summary>Sends approved agent input. Every byte passes <see cref="ApprovalHoldsLocked"/> immediately before it
    /// reaches the program: here before each non-blocking write, and in the backend right before delivery (a backend
    /// that queues, as on Windows, asks again when it delivers). Nothing is held while the terminal is full.</summary>
    /// <param name="input">The input, from <see cref="BeginAgentInput"/>.</param>
    /// <param name="text">The text.</param>
    /// <param name="keys">The keys after it.</param>
    /// <param name="lineAfter">The shell command line once all of it is in; null when it cannot be known.</param>
    /// <returns>What was delivered, what still waits in the backend, or why the rest was dropped.</returns>
    internal AgentCommit CommitAgentInput(AgentInput input, IReadOnlyList<char> text, IReadOnlyList<TerminalKey> keys, string? lineAfter)
    {
        var deadline = DateTime.UtcNow + options.InputWriteLimit;
        while (true)
        {
            AgentInput? ended = null;
            lock (inputGate)
            {
                lock (gate)
                {
                    input.Data ??= Encode(text, keys, screen!.ApplicationCursorKeys);
                    input.LineAfter = lineAfter;
                    var reason = ApprovalHoldsLocked(input);
                    if (reason is null)
                    {
                        input.Taken += Math.Max(0, process!.TryWrite(input.Data.AsSpan(input.Taken), input));
                        reason = input.Ended;
                    }

                    if (reason is not null)
                    {
                        input.Ended ??= reason;
                        if (ReferenceEquals(currentAgentInput, input))
                        {
                            ended = EndAgentInputLocked(reason);
                        }
                    }
                    else if (input.Taken == input.Data.Length)
                    {
                        return new AgentCommit(null, input.Delivered, input.Data.Length);
                    }

                    if (input.Ended is not null)
                    {
                        return new AgentCommit(input.Ended, input.Delivered, input.Data.Length);
                    }
                }
            }

            ended?.Source.Cancel();
            if (DateTime.UtcNow > deadline)
            {
                lock (gate)
                {
                    input.Ended ??= $"The terminal took no input for {options.InputWriteLimit.TotalSeconds:0.#} seconds.";
                    ended = ReferenceEquals(currentAgentInput, input) ? EndAgentInputLocked(input.Ended) : null;
                }

                ended?.Source.Cancel();
                return new AgentCommit(input.Ended, input.Delivered, input.Data!.Length);
            }

            Thread.Sleep(5);
        }
    }

    /// <summary>THE approval check for agent input, called immediately before any of its bytes reach the program. The
    /// approval holds only while: this is still the session's current agent input; the owner has done nothing in the
    /// session since it was asked; the program runs; no password, code or permission prompt is up (Ctrl+C excepted);
    /// and the screen is the approved one, or differs from it only by the echo of bytes really delivered.</summary>
    /// <param name="input">The input.</param>
    /// <returns>Null when it holds; otherwise why not.</returns>
    internal string? ApprovalHoldsLocked(AgentInput input)
    {
        if (input.Ended is not null)
        {
            return input.Ended;
        }

        if (!ReferenceEquals(currentAgentInput, input) || input.Source.IsCancellationRequested)
        {
            return "The owner acted in the terminal or the prompt changed while the input was pending.";
        }

        if (ownerActions != input.OwnerActions)
        {
            return "The owner acted in the terminal (typed, pasted, pressed Ctrl+C or resized) after approval.";
        }

        if (state != TerminalSessionState.Running || process is null)
        {
            return "The program is no longer running.";
        }

        if (input.Delivered == 0 && ownerOutboxBytes > 0)
        {
            return "The terminal is still taking the owner's typing.";
        }

        if (input.Delivered == 0 && !string.Equals(agentLine, input.AgentLine, StringComparison.Ordinal))
        {
            return "The command line changed after approval.";
        }

        var mode = process.ReadInputMode();
        var lines = screen!.Lines();
        var now = PromptDetector.Detect(lines, screen.CursorRow, mode);
        if (!input.IsInterrupt && (mode.LooksLikeHiddenEntry || now.OwnerOnly))
        {
            return "The terminal is waiting for a password, code or permission; only the owner may answer it.";
        }

        if (now.Fingerprint != input.Fingerprint && !(input.Delivered > 0 && OnlyEchoLocked(input, lines, mode, now.CursorLine)))
        {
            return "The prompt changed after approval.";
        }

        return null;
    }

    /// <summary>After one step of output: whether the screen now differs from the approved one by more than the echo of
    /// delivered bytes. The first such change ends the approval for good, even if the prompt later returns.</summary>
    private bool ApprovalBrokenByOutputLocked(AgentInput input)
    {
        var mode = process?.ReadInputMode() ?? default;
        var lines = screen!.Lines();
        var now = PromptDetector.Detect(lines, screen.CursorRow, mode);
        return now.Fingerprint != input.Fingerprint && (input.Delivered == 0 || !OnlyEchoLocked(input, lines, mode, now.CursorLine));
    }

    private void MarkKeyLineLocked(bool provisional)
    {
        var keyLine = keyScanner.Partial();
        if (keyLine is not null)
        {
            screen!.MarkSecretAtCursor(keyLine, provisional);
        }

        // At a step boundary the line written so far is judged: marks kept from the end of an earlier chunk (also
        // through a resize) stay for good on a key line and go on any other line.
        if (!provisional && keyScanner.CanJudge)
        {
            screen!.SettleProvisionalSecrets(keep: keyLine is not null);
        }
    }

    /// <summary>Asked by a backend right before it delivers agent bytes.</summary>
    internal bool StillApproved(AgentInput input)
    {
        lock (gate)
        {
            return ApprovalHoldsLocked(input) is null;
        }
    }

    /// <summary>Told by a backend after it delivered agent bytes.</summary>
    internal void Delivered(AgentInput input, int count)
    {
        lock (gate)
        {
            input.Delivered += count;
            if (input.Data is not null && input.Delivered >= input.Data.Length)
            {
                if (ReferenceEquals(currentAgentInput, input))
                {
                    currentAgentInput = null;
                    agentLine = input.LineAfter;
                }
            }
            else
            {
                agentLine = null;
            }
        }
    }

    /// <summary>Whether the screen differs from the approved one only by the echo of a prefix of the delivered bytes on
    /// the cursor line: put the approved cursor line back, and the prompt must be the approved one exactly.</summary>
    private bool OnlyEchoLocked(AgentInput input, IReadOnlyList<string> lines, TerminalInputMode mode, string cursorLine)
    {
        var delivered = Math.Min(input.Delivered, input.Data?.Length ?? 0);
        var typed = new string(Encoding.UTF8.GetString(input.Data!, 0, delivered).TakeWhile(c => !char.IsControl(c)).ToArray());
        static string Squeeze(string value) => value.Replace(" ", string.Empty, StringComparison.Ordinal);
        var approved = input.Prompt.CursorLine;
        if (!Enumerable.Range(0, typed.Length + 1).Any(k => Squeeze(cursorLine) == Squeeze(approved + typed[..k])))
        {
            return false;
        }

        var restored = lines.ToArray();
        if (restored.Length > 0)
        {
            restored[Math.Clamp(screen!.CursorRow, 0, restored.Length - 1)] = approved;
        }

        return PromptDetector.Detect(restored, screen!.CursorRow, mode).Fingerprint == input.Fingerprint;
    }

    internal TerminalInputMode InputMode()
    {
        lock (gate)
        {
            return state == TerminalSessionState.Running && process is not null ? process.ReadInputMode() : new TerminalInputMode(null, null);
        }
    }

    internal static byte[] Encode(IReadOnlyList<char> text, IReadOnlyList<TerminalKey> keys, bool applicationCursor = false)
    {
        var builder = new StringBuilder(new string(text.ToArray()));
        var arrow = applicationCursor ? "\u001BO" : "\u001B[";
        foreach (var key in keys)
        {
            builder.Append(key switch
            {
                TerminalKey.Return => "\r",
                TerminalKey.Escape => "\u001B",
                TerminalKey.Up => arrow + "A",
                TerminalKey.Down => arrow + "B",
                TerminalKey.Right => arrow + "C",
                TerminalKey.Left => arrow + "D",
                TerminalKey.CtrlC => "\u0003",
                TerminalKey.Tab => "\t",
                TerminalKey.Backspace => "\u007F",
                _ => string.Empty,
            });
        }

        return Encoding.UTF8.GetBytes(builder.ToString());
    }

    private IPseudoTerminalProcess RequireProcess()
    {
        lock (gate)
        {
            if (state != TerminalSessionState.Running || process is null)
            {
                throw new InvalidOperationException(state == TerminalSessionState.FailedToStart
                    ? "The program never started."
                    : "The program is no longer running.");
            }

            return process;
        }
    }

    private void OnOutput(ReadOnlySpan<byte> data)
    {
        var chunk = new TerminalChunk(0, data.ToArray());
        TerminalPrompt? raised = null;
        AgentInput? stale = null;
        lock (gate)
        {
            chunk = chunk with { Sequence = ++rawSequence };
            history.AddLast(chunk);
            historyBytes += chunk.Data.Length;
            while (historyBytes > options.HistoryBytes && history.Count > 1)
            {
                historyBytes -= history.First!.Value.Data.Length;
                history.RemoveFirst();
            }

            // The screen is fed in steps, each ending before a line break or escape sequence. Before each such byte
            // the key line drawn so far is marked where it stands, and while agent input is pending the prompt is
            // checked, so neither depends on how the output was cut into chunks.
            var bytes = chunk.Data.AsSpan();
            if (bytes.Length > 0 && KeyBlockScanner.IsBoundary(bytes[0]))
            {
                MarkKeyLineLocked(provisional: false);
            }

            var start = 0;
            for (var i = 1; i <= bytes.Length; i++)
            {
                if (i < bytes.Length && !KeyBlockScanner.IsBoundary(bytes[i]))
                {
                    continue;
                }

                keyScanner.Feed(bytes[start..i]);
                screen.Feed(bytes[start..i]);
                MarkKeyLineLocked(provisional: i == bytes.Length);
                if (currentAgentInput is { } pending && ApprovalBrokenByOutputLocked(pending))
                {
                    stale ??= EndAgentInputLocked("The prompt changed after approval.");
                }

                start = i;
            }

            lastOutputAt = DateTimeOffset.UtcNow;
            var detected = PromptDetector.Detect(screen.Lines(), screen.CursorRow, process?.ReadInputMode() ?? default);
            prompt = detected;
            if (detected.Fingerprint != promptFingerprint)
            {
                promptFingerprint = detected.Fingerprint;


                if (detected.IsPossibleWait)
                {
                    raised = detected;
                }
            }
        }

        stale?.Source.Cancel();
        Pulse();
        OutputReceived?.Invoke(this, chunk);
        if (raised is not null)
        {
            PossibleInputRequest?.Invoke(this, raised);
        }
    }

    private void OnOutputEnded()
    {
        lock (gate)
        {
            outputEnded = true;
        }

        Release(force: false);
        Pulse();
    }

    private void OnExited(ProcessExit exit)
    {
        bool raise;
        lock (gate)
        {
            exitCode = exit.ExitCode;
            signal = exit.Signal;
            raise = state == TerminalSessionState.Running;
            if (raise)
            {
                state = TerminalSessionState.Exited;
                endedAt = DateTimeOffset.UtcNow;
            }
        }

        Release(force: false);
        Pulse();
        if (raise)
        {
            Log($"exited (code {exit.ExitCode?.ToString() ?? "not observed"}, signal {exit.Signal?.ToString() ?? "none"})");
            Ended?.Invoke(this, Info);
        }
    }

    private void Release(bool force)
    {
        IPseudoTerminalProcess? toRelease = null;
        lock (gate)
        {
            if (!released && process is not null && (force || (outputEnded && process.Exited.IsCompleted)))
            {
                released = true;
                toRelease = process;
            }
        }

        // Disposing from the reading thread is safe: the reader has signalled its end before this runs.
        toRelease?.Dispose();
    }

    private void ReplyToQuery(byte[] data)
    {
        // Runs on the reader with gate held: never block. What a full terminal cannot take waits in a small queue, in
        // order; past its limit an answer is dropped, and the drop is logged.
        try
        {
            FlushQueryAnswersLocked();
            var taken = queryAnswers.Count == 0 && process is not null ? process.TryWrite(data) : 0;
            if (taken < data.Length)
            {
                var rest = data[taken..];
                if (queryAnswerBytes + rest.Length > QueryAnswerLimit)
                {
                    Log($"a terminal query answer of {rest.Length} bytes was dropped: the terminal is not taking input and {queryAnswerBytes} bytes of answers already wait");
                    return;
                }

                queryAnswers.Enqueue(rest);
                queryAnswerBytes += rest.Length;
                if (!queryFlushRunning)
                {
                    queryFlushRunning = true;
                    _ = Task.Run(FlushQueryAnswersLaterAsync);
                }
            }
        }
        catch (Exception exception) when (exception is IOException or ObjectDisposedException)
        {
            // The program went away while asking; nothing to answer.
        }
    }

    private void FlushQueryAnswersLocked()
    {
        while (queryAnswers.Count > 0 && process is not null)
        {
            var head = queryAnswers.Peek();
            var taken = process.TryWrite(head);
            if (taken <= 0)
            {
                return;
            }

            queryAnswers.Dequeue();
            queryAnswerBytes -= head.Length;
            if (taken < head.Length)
            {
                // Rare: part of an answer went in; the rest goes first next time.
                var rest = head[taken..];
                var others = queryAnswers.ToArray();
                queryAnswers.Clear();
                queryAnswers.Enqueue(rest);
                foreach (var other in others)
                {
                    queryAnswers.Enqueue(other);
                }

                queryAnswerBytes += rest.Length;
                return;
            }
        }
    }

    private async Task FlushQueryAnswersLaterAsync()
    {
        while (true)
        {
            await Task.Delay(10).ConfigureAwait(false);
            lock (gate)
            {
                try
                {
                    if (state == TerminalSessionState.Running)
                    {
                        FlushQueryAnswersLocked();
                    }
                }
                catch (Exception exception) when (exception is IOException or ObjectDisposedException)
                {
                    // Closed.
                }

                if (state != TerminalSessionState.Running || queryAnswers.Count == 0)
                {
                    queryAnswers.Clear();
                    queryAnswerBytes = 0;
                    queryFlushRunning = false;
                    return;
                }
            }
        }
    }

    private void CommitLine(string line, bool continues)
    {
        // A row the program filled to the edge carries on in the next row: one line of text, so a secret or a word
        // split by the wrap is whole for the filter (REQ-NFR-009).
        if (continues)
        {
            wrappedLine.Append(line);
            var excess = wrappedLine.Length - options.LineCharacters;
            if (excess > 0)
            {
                // Output with no newline: bounded like the history; the line reports the cut.
                wrappedLine.Remove(0, excess);
                wrappedCut += excess;
            }

            return;
        }

        if (wrappedLine.Length > 0)
        {
            line = wrappedLine.Append(line).ToString();
            wrappedLine.Clear();
        }

        if (line.Length > options.LineCharacters)
        {
            wrappedCut += line.Length - options.LineCharacters;
            line = line[^options.LineCharacters..];
        }

        if (wrappedCut > 0)
        {
            line = $"[{wrappedCut} characters cut] " + line;
            wrappedCut = 0;
        }

        transcript.AddLast(new TerminalLine(++lineNumber, line));
        while (transcript.Count > options.TranscriptLines)
        {
            transcript.RemoveFirst();
        }
    }

    private bool ContainsLocked(string text, long afterLine)
    {
        // Screen rows and lines are kept without trailing spaces, so a prompt asked for as "name? " matches "name?".
        var needle = text.TrimEnd();
        if (needle.Length == 0)
        {
            needle = text;
        }

        return transcript.Any(line => line.Number > afterLine && line.Text.Contains(needle, StringComparison.Ordinal))
            || screen!.Lines().Any(line => line.Contains(needle, StringComparison.Ordinal));
    }

    private TerminalText TextLocked(long afterLine, int maxLines)
    {
        var first = transcript.First?.Value.Number ?? lineNumber + 1;
        var lines = transcript.Where(line => line.Number > afterLine).ToList();
        if (lines.Count > maxLines)
        {
            lines = lines.Skip(lines.Count - maxLines).ToList();
        }

        var truncated = lineNumber > afterLine && (afterLine + 1 < first || (lines.Count > 0 && lines[0].Number > afterLine + 1));
        return new TerminalText(InfoLocked(), lines, lineNumber, truncated, first, screen!.Lines(), screen.CursorRow, screen.CursorColumn,
            screen.IsAlternateScreen, screen.Title, prompt) { ScreenWraps = screen.WrappedRows(), Columns = columns };
    }

    private TerminalSessionInfo InfoLocked() => new(Id, Name, Program, Arguments, WorkingDirectory, columns, rows, processId, StartedAt,
        lastOutputAt, state, exitCode, signal, endedAt, failure)
    {
        PendingAgentBytes = currentAgentInput is { Data: not null } pending ? pending.Taken - pending.Delivered : 0,
    };

    private void Pulse()
    {
        TaskCompletionSource previous;
        lock (gate)
        {
            previous = changed;
            changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        }

        previous.TrySetResult();
    }

    private void Log(string what)
    {
        if (options.Logger is { } logger && logger.IsEnabled(LogLevel.Information))
        {
            logger.LogInformation("{Message}", filter.Filter($"Terminal {Id} ({Name}, {Program} {string.Join(' ', filter.FilterArguments(Arguments))}): {what}"));
        }
    }
}

/// <summary>One agent input, from its ticket (taken before the owner is asked) to its last byte delivered. It ends
/// on any owner action, a changed prompt or a newer agent input; once ended, none of it is delivered.</summary>
internal sealed class AgentInput : IAgentDelivery
{
    private readonly TerminalSession session;

    public AgentInput(TerminalSession session, long ownerActions, string fingerprint, TerminalPrompt prompt, string? agentLine, bool isInterrupt)
    {
        this.session = session;
        OwnerActions = ownerActions;
        Fingerprint = fingerprint;
        Prompt = prompt;
        AgentLine = agentLine;
        IsInterrupt = isInterrupt;
    }

    /// <summary>Cancelled when the input ends, so a pending approval screen closes.</summary>
    public CancellationTokenSource Source { get; } = new();

    /// <summary>The owner action count when asked.</summary>
    public long OwnerActions { get; }

    /// <summary>The prompt fingerprint when asked.</summary>
    public string Fingerprint { get; }

    /// <summary>The prompt when asked.</summary>
    public TerminalPrompt Prompt { get; }

    /// <summary>The shell command line when asked; null when unknown.</summary>
    public string? AgentLine { get; }

    /// <summary>True for the agent's Ctrl+C.</summary>
    public bool IsInterrupt { get; }

    /// <summary>The bytes, once encoded.</summary>
    public byte[]? Data { get; set; }

    /// <summary>The command line once all of it is in.</summary>
    public string? LineAfter { get; set; }

    /// <summary>Bytes the backend took (delivered or queued).</summary>
    public int Taken { get; set; }

    /// <summary>Bytes that really reached the program.</summary>
    public int Delivered { get; set; }

    /// <summary>Why it ended; null while it may still be delivered.</summary>
    public string? Ended { get; set; }

    /// <inheritdoc />
    public bool StillApproved() => session.StillApproved(this);

    void IAgentDelivery.Delivered(int count) => session.Delivered(this, count);
}

/// <summary>The outcome of sending agent input.</summary>
/// <param name="Dropped">Why the rest was dropped; null when all of it was taken.</param>
/// <param name="Delivered">Bytes that reached the program.</param>
/// <param name="Total">Bytes of the whole input.</param>
internal sealed record AgentCommit(string? Dropped, int Delivered, int Total)
{
    /// <summary>All taken, but part still waits in the backend (Windows); it is delivered only while the approval holds.</summary>
    public bool Pending => Dropped is null && Delivered < Total;

    /// <summary>The message for the model when something was dropped.</summary>
    public string Message => Delivered == 0
        ? $"{Dropped} The input was dropped and nothing was sent. Read the screen and ask again."
        : $"Only the first {Delivered} of {Total} bytes were sent; the rest was dropped. {Dropped} Read the screen and ask again.";
}
