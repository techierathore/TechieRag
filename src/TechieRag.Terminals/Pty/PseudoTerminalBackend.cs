namespace TechieRag.Terminals.Pty;

/// <summary>What a backend needs to start one program in a pseudoterminal (REQ-FN-074, REQ-FN-075).</summary>
/// <param name="Program">The resolved path of the executable; never a command line.</param>
/// <param name="Arguments">Each argument on its own; no shell joins or splits them.</param>
/// <param name="WorkingDirectory">The folder the program starts in. A folder is not a sandbox.</param>
/// <param name="Environment">The complete environment of the program.</param>
/// <param name="Columns">Terminal width in cells.</param>
/// <param name="Rows">Terminal height in cells.</param>
internal sealed record PseudoTerminalStart(
    string Program,
    IReadOnlyList<string> Arguments,
    string WorkingDirectory,
    IReadOnlyDictionary<string, string> Environment,
    int Columns,
    int Rows);

/// <summary>How the launched process ended, as the operating system reported it. Nothing is guessed.</summary>
/// <param name="ExitCode">The exit code, when the process exited normally and the code was observed.</param>
/// <param name="Signal">The signal that ended the process, when one did.</param>
internal readonly record struct ProcessExit(int? ExitCode, int? Signal);

/// <summary>The terminal's line mode as the program set it; <see langword="null"/> members are unknown.</summary>
/// <param name="Echo">Whether typed characters are echoed (off at a password prompt and in full-screen programs).</param>
/// <param name="Canonical">Whether input is read a line at a time.</param>
internal readonly record struct TerminalInputMode(bool? Echo, bool? Canonical)
{
    /// <summary>Echo off while the line discipline still reads whole lines: the shape of a password prompt.</summary>
    public bool LooksLikeHiddenEntry => Echo == false && Canonical == true;
}

/// <summary>One platform's pseudoterminal: macOS (openpty, posix_spawn) or Windows (ConPTY).</summary>
internal interface IPseudoTerminalBackend
{
    /// <summary>Starts the program. Throws <see cref="TerminalStartException"/> when it cannot start.</summary>
    /// <param name="start">What to start.</param>
    /// <returns>The running process with its terminal.</returns>
    IPseudoTerminalProcess Start(PseudoTerminalStart start);
}

/// <summary>A program running in a pseudoterminal that this package created. Never one attached by id or title.</summary>
internal interface IPseudoTerminalProcess : IDisposable
{
    /// <summary>The operating system's id of the launched process.</summary>
    int ProcessId { get; }

    /// <summary>Completes when the launched process ends, with what was observed.</summary>
    Task<ProcessExit> Exited { get; }

    /// <summary>Starts the reading thread. Output arrives in order; <paramref name="onEnd"/> runs once after the last byte.</summary>
    /// <param name="onOutput">Receives each read; the span is valid only during the call.</param>
    /// <param name="onEnd">Runs when the terminal has no more output.</param>
    void StartReading(ReadOnlySpanAction onOutput, Action onEnd);

    /// <summary>Writes bytes to the program's terminal input.</summary>
    /// <param name="data">The bytes, already encoded.</param>
    void Write(ReadOnlySpan<byte> data);

    /// <summary>Writes as much as the terminal takes now without waiting; the caller writes the rest.</summary>
    /// <param name="data">The bytes.</param>
    /// <param name="agent">For agent input: every backend asks <see cref="IAgentDelivery.StillApproved"/>
    /// immediately before it delivers bytes of it (dropping them when it says no) and reports what it delivered.</param>
    /// <returns>How many bytes were taken (delivered, or queued for delivery); 0 when the terminal is full or the
    /// approval no longer holds.</returns>
    int TryWrite(ReadOnlySpan<byte> data, IAgentDelivery? agent = null);

    /// <summary>Drops agent input that was taken but not yet delivered (the owner took over). Owner input stays.</summary>
    void DiscardAgentInput();

    /// <summary>Changes the terminal size; the program is told by the operating system.</summary>
    /// <param name="columns">Width in cells.</param>
    /// <param name="rows">Height in cells.</param>
    void Resize(int columns, int rows);

    /// <summary>Reads the terminal's line mode where the platform allows it.</summary>
    /// <returns>The mode; members are null where unknown.</returns>
    TerminalInputMode ReadInputMode();

    /// <summary>Ends the launched process and every process of its own (its children, and processes on this terminal),
    /// politely first and by force after <paramref name="grace"/>, then drains and closes the terminal.</summary>
    /// <param name="grace">How long to wait before forcing.</param>
    /// <returns>Completes when the processes are gone and the terminal is closed.</returns>
    Task TerminateAsync(TimeSpan grace);
}

/// <summary>Receives a span of bytes.</summary>
/// <param name="data">The bytes, valid only during the call.</param>
internal delegate void ReadOnlySpanAction(ReadOnlySpan<byte> data);

/// <summary>Raised when a program cannot be started; the session records it as a failure to start.</summary>
public sealed class TerminalStartException : Exception
{
    /// <summary>Creates the exception.</summary>
    /// <param name="message">What failed, in plain words.</param>
    public TerminalStartException(string message) : base(message)
    {
    }

    /// <summary>Creates the exception with its cause.</summary>
    /// <param name="message">What failed, in plain words.</param>
    /// <param name="inner">The cause.</param>
    public TerminalStartException(string message, Exception inner) : base(message, inner)
    {
    }

    /// <summary>Creates the exception with no message.</summary>
    public TerminalStartException()
    {
    }
}

/// <summary>Picks the backend for the operating system this process runs on.</summary>
internal static class PseudoTerminalBackends
{
    /// <summary>The backend for this machine.</summary>
    /// <returns>macOS (including Mac Catalyst) or Windows.</returns>
    /// <exception cref="PlatformNotSupportedException">On any other system.</exception>
    public static IPseudoTerminalBackend ForThisMachine()
    {
        if (OperatingSystem.IsWindows())
        {
            return new WindowsPseudoTerminal();
        }

        if (OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst())
        {
            return new UnixPseudoTerminal();
        }

        throw new PlatformNotSupportedException("TechieRag.Terminals runs on macOS, Mac Catalyst and Windows.");
    }
}

/// <summary>Agent input as a backend sees it: the one approval check, asked immediately before delivery, and the
/// report of what was delivered (only delivered bytes count as the program's echo of the input).</summary>
internal interface IAgentDelivery
{
    /// <summary>Whether the approval still holds right now.</summary>
    /// <returns>True when the bytes may be delivered.</returns>
    bool StillApproved();

    /// <summary>Reports bytes that reached the program.</summary>
    /// <param name="count">How many.</param>
    void Delivered(int count);
}
