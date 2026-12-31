using System.Text;
using TechieRag.Terminals.Pty;

namespace TechieRag.Terminals.Tests;

/// <summary>A pseudoterminal without a program, for checks that need exact control over when output arrives and
/// when input is written.</summary>
internal sealed class FakeBackend : IPseudoTerminalBackend
{
    /// <summary>The processes started, in order.</summary>
    public List<FakeProcess> Started { get; } = new();

    /// <inheritdoc />
    public IPseudoTerminalProcess Start(PseudoTerminalStart start)
    {
        var process = new FakeProcess(start);
        Started.Add(process);
        return process;
    }
}

/// <summary>One fake program: output is pushed by the test, input is recorded with who sent it.</summary>
internal sealed class FakeProcess : IPseudoTerminalProcess
{
    private readonly TaskCompletionSource<ProcessExit> exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private ReadOnlySpanAction? onOutput;

    /// <summary>Initializes a new instance of the <see cref="FakeProcess"/> class.</summary>
    /// <param name="start">What was asked to start.</param>
    public FakeProcess(PseudoTerminalStart start) => Start = start;

    /// <summary>What was asked to start.</summary>
    public PseudoTerminalStart Start { get; }

    /// <summary>Everything written, as text, in order.</summary>
    public List<string> Written { get; } = new();

    /// <summary>The terminal mode the program has set.</summary>
    public TerminalInputMode Mode { get; set; } = new(true, true);

    /// <summary>Runs inside every write, before it is recorded; gets the text being written.</summary>
    public Action<string>? DuringWrite { get; set; }

    /// <inheritdoc />
    public int ProcessId => 4242;

    /// <inheritdoc />
    public Task<ProcessExit> Exited => exited.Task;

    /// <summary>The program prints this.</summary>
    /// <param name="text">The output.</param>
    public void Emit(string text) => onOutput!(Encoding.UTF8.GetBytes(text));

    /// <summary>The program prints these bytes, split wherever the test likes.</summary>
    /// <param name="bytes">The output.</param>
    public void EmitBytes(byte[] bytes) => onOutput!(bytes);

    /// <inheritdoc />
    public void StartReading(ReadOnlySpanAction onOutput, Action onEnd) => this.onOutput = onOutput;

    /// <inheritdoc />
    public void Write(ReadOnlySpan<byte> data) => Record(Encoding.UTF8.GetString(data));

    /// <summary>How many of the offered bytes a non-blocking write takes (a full terminal takes 0); null takes all.</summary>
    public Func<int, int>? Accept { get; set; }

    /// <summary>The agent inputs given, in order.</summary>
    public List<IAgentDelivery> Agents { get; } = new();

    /// <summary>When true, input is only queued (as on Windows) until <see cref="DeliverQueued"/>.</summary>
    public bool Queue { get; set; }

    private readonly List<(string Text, IAgentDelivery? Agent)> queued = new();

    /// <summary>Delivers queued input as the Windows outbox does: agent input only while its approval holds.</summary>
    public void DeliverQueued()
    {
        foreach (var (text, agent) in queued.ToList())
        {
            if (agent is null || agent.StillApproved())
            {
                Record(text);
                agent?.Delivered(Encoding.UTF8.GetByteCount(text));
            }
        }

        queued.Clear();
    }

    /// <summary>How many times agent input was discarded.</summary>
    public int Discards { get; private set; }

    /// <inheritdoc />
    public void DiscardAgentInput()
    {
        Discards++;
        queued.RemoveAll(item => item.Agent is not null);
    }

    /// <inheritdoc />
    public int TryWrite(ReadOnlySpan<byte> data, IAgentDelivery? agent = null)
    {
        if (agent is not null && !Agents.Contains(agent))
        {
            Agents.Add(agent);
        }

        if (Queue)
        {
            queued.Add((Encoding.UTF8.GetString(data), agent));
            return data.Length;
        }

        if (agent is not null && !agent.StillApproved())
        {
            return 0;
        }

        var taken = Math.Min(data.Length, Accept?.Invoke(data.Length) ?? data.Length);
        if (taken > 0)
        {
            Record(Encoding.UTF8.GetString(data[..taken]));
            agent?.Delivered(taken);
        }

        return taken;
    }

    /// <inheritdoc />
    public void Resize(int columns, int rows)
    {
    }

    /// <inheritdoc />
    public TerminalInputMode ReadInputMode() => Mode;

    /// <inheritdoc />
    public Task TerminateAsync(TimeSpan grace)
    {
        exited.TrySetResult(new ProcessExit(null, 1));
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void Dispose()
    {
    }

    private void Record(string text)
    {
        DuringWrite?.Invoke(text);
        lock (Written)
        {
            Written.Add(text);
        }
    }
}
