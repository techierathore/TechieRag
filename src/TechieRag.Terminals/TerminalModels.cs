using Microsoft.Extensions.Logging;

namespace TechieRag.Terminals;

/// <summary>
/// Who a session belongs to: the signed-in account and the project or workspace, both supplied by the host app and
/// never by the model (REQ-FN-080). A host lists, reads and controls only sessions it opened in the same scope.
/// </summary>
public sealed record TerminalScope
{
    /// <summary>Creates a scope.</summary>
    /// <param name="accountId">The host's account id.</param>
    /// <param name="workspaceId">The host's project or workspace id.</param>
    /// <exception cref="ArgumentException">When either is empty.</exception>
    public TerminalScope(string accountId, string workspaceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accountId);
        ArgumentException.ThrowIfNullOrWhiteSpace(workspaceId);
        AccountId = accountId;
        WorkspaceId = workspaceId;
    }

    /// <summary>The account id.</summary>
    public string AccountId { get; }

    /// <summary>The project or workspace id.</summary>
    public string WorkspaceId { get; }
}

/// <summary>Where a session stands (REQ-FN-076). Only exit codes actually observed are reported.</summary>
public enum TerminalSessionState
{
    /// <summary>The program runs. A shell stays running while the commands typed into it come and go.</summary>
    Running,

    /// <summary>The launched program ended by itself; <see cref="TerminalSessionInfo.ExitCode"/> or
    /// <see cref="TerminalSessionInfo.Signal"/> holds what the system reported.</summary>
    Exited,

    /// <summary>The program never started; <see cref="TerminalSessionInfo.Failure"/> says why. No exit code exists.</summary>
    FailedToStart,

    /// <summary>The host closed the session; an exit code is shown only if the system reported one.</summary>
    Closed,
}

/// <summary>What the host knows about one session.</summary>
/// <param name="Id">The unique id, never reused; separate from <paramref name="Name"/>.</param>
/// <param name="Name">The label given at launch; several sessions may share one.</param>
/// <param name="Program">The program as resolved to a file.</param>
/// <param name="Arguments">The arguments, each on its own.</param>
/// <param name="WorkingDirectory">The folder it started in. Not a sandbox.</param>
/// <param name="Columns">Terminal width.</param>
/// <param name="Rows">Terminal height.</param>
/// <param name="ProcessId">The launched process id, when it started.</param>
/// <param name="StartedAt">When the launch was made.</param>
/// <param name="LastOutputAt">When the last output arrived, if any.</param>
/// <param name="State">The state.</param>
/// <param name="ExitCode">The exit code, only when observed.</param>
/// <param name="Signal">The signal that ended the program, only when observed.</param>
/// <param name="EndedAt">When the program ended or the session closed.</param>
/// <param name="Failure">Why it failed to start.</param>
public sealed record TerminalSessionInfo(
    string Id,
    string Name,
    string Program,
    IReadOnlyList<string> Arguments,
    string WorkingDirectory,
    int Columns,
    int Rows,
    int? ProcessId,
    DateTimeOffset StartedAt,
    DateTimeOffset? LastOutputAt,
    TerminalSessionState State,
    int? ExitCode,
    int? Signal,
    DateTimeOffset? EndedAt,
    string? Failure)
{
    /// <summary>Bytes of approved agent input a backend took but has not delivered yet (Windows queues input); they
    /// are delivered only while the approval holds.</summary>
    public int PendingAgentBytes { get; init; }
}

/// <summary>What to launch: one executable and its arguments, never a command line for a shell to split.</summary>
public sealed class TerminalLaunch
{
    /// <summary>A label for the owner and the model; not unique.</summary>
    public string Name { get; init; } = "terminal";

    /// <summary>The executable: a path, or a name looked up on the session's PATH.</summary>
    public required string Program { get; init; }

    /// <summary>The arguments, each passed as it is.</summary>
    public IReadOnlyList<string> Arguments { get; init; } = Array.Empty<string>();

    /// <summary>The working folder. It must exist. It does not limit what the program can reach.</summary>
    public required string WorkingDirectory { get; init; }

    /// <summary>Width in cells; the host's default when null.</summary>
    public int? Columns { get; init; }

    /// <summary>Height in cells; the host's default when null.</summary>
    public int? Rows { get; init; }

    /// <summary>Variables added to or replacing the app's environment for this program.</summary>
    public IReadOnlyDictionary<string, string>? Environment { get; init; }
}

/// <summary>A key the agent or the owner can send besides text (REQ-FN-078).</summary>
public enum TerminalKey
{
    /// <summary>Return (carriage return).</summary>
    Return,

    /// <summary>Escape.</summary>
    Escape,

    /// <summary>Up arrow.</summary>
    Up,

    /// <summary>Down arrow.</summary>
    Down,

    /// <summary>Right arrow.</summary>
    Right,

    /// <summary>Left arrow.</summary>
    Left,

    /// <summary>Ctrl+C.</summary>
    CtrlC,

    /// <summary>Tab.</summary>
    Tab,

    /// <summary>Backspace.</summary>
    Backspace,
}

/// <summary>The operations the host approves, one request each (REQ-NFR-008).</summary>
public enum TerminalOperation
{
    /// <summary>Launch a program.</summary>
    Open,

    /// <summary>List this scope's sessions.</summary>
    List,

    /// <summary>Read a session's screen and lines.</summary>
    Read,

    /// <summary>Send text or keys.</summary>
    Type,

    /// <summary>Wait for exit, output or text.</summary>
    Wait,

    /// <summary>Send Ctrl+C.</summary>
    Interrupt,

    /// <summary>Close the session and its processes.</summary>
    Close,
}

/// <summary>One operation as the owner must see it before it happens: the exact program, arguments and folder of a
/// launch, or the exact text and keys of input.</summary>
public sealed class TerminalRequest
{
    /// <summary>The operation.</summary>
    public required TerminalOperation Operation { get; init; }

    /// <summary>The scope the host gave.</summary>
    public required TerminalScope Scope { get; init; }

    /// <summary>The session concerned, for every operation but Open and List.</summary>
    public TerminalSessionInfo? Session { get; init; }

    /// <summary>For Open: the label.</summary>
    public string? Name { get; init; }

    /// <summary>For Open: the program as resolved to a file.</summary>
    public string? Program { get; init; }

    /// <summary>For Open: the arguments, each on its own.</summary>
    public IReadOnlyList<string>? Arguments { get; init; }

    /// <summary>For Open: the folder.</summary>
    public string? WorkingDirectory { get; init; }

    /// <summary>For Type: the exact text, before any keys.</summary>
    public string? Text { get; init; }

    /// <summary>For Type: the keys, after the text, in order.</summary>
    public IReadOnlyList<TerminalKey>? Keys { get; init; }

    /// <summary>For Type: the screen lines the input answers, for the owner to read.</summary>
    public IReadOnlyList<string>? PromptLines { get; init; }

    /// <summary>One plain sentence of what will happen, for the approval screen.</summary>
    public required string Summary { get; init; }
}

/// <summary>The host's answer to a <see cref="TerminalRequest"/>.</summary>
/// <param name="Approved">Whether the operation may go ahead.</param>
/// <param name="Reason">Why not, in the owner's words or the host's, when refused.</param>
public sealed record TerminalDecision(bool Approved, string? Reason = null)
{
    /// <summary>Approves.</summary>
    /// <returns>An approval.</returns>
    public static TerminalDecision Approve() => new(true);

    /// <summary>Refuses.</summary>
    /// <param name="reason">Why.</param>
    /// <returns>A refusal.</returns>
    public static TerminalDecision Deny(string reason) => new(false, reason);
}

/// <summary>
/// The host's approval of every operation before it acts (REQ-NFR-008): Chatur and Sevak show their approval screens
/// here. The token is cancelled when the request goes stale (the owner typed, or the prompt changed): close the
/// screen, the input is dropped and the agent must ask again.
/// </summary>
public interface ITerminalAuthorizer
{
    /// <summary>Decides one request.</summary>
    /// <param name="request">What would happen, exactly.</param>
    /// <param name="cancellationToken">Cancelled when the request is no longer current.</param>
    /// <returns>The decision.</returns>
    ValueTask<TerminalDecision> AuthorizeAsync(TerminalRequest request, CancellationToken cancellationToken);
}

/// <summary>Refuses everything; the default, so nothing runs until a host wires its own approval.</summary>
public sealed class DenyAllTerminalAuthorizer : ITerminalAuthorizer
{
    /// <inheritdoc />
    public ValueTask<TerminalDecision> AuthorizeAsync(TerminalRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult(TerminalDecision.Deny("No approval screen is connected, so terminal operations are refused."));
}

/// <summary>The host's restrictions, applied before the owner is asked and again inside an interactive shell.</summary>
public sealed class TerminalPolicy
{
    /// <summary>Program names or paths the agent may launch; null allows any program the owner approves.</summary>
    public IReadOnlyCollection<string>? AllowedPrograms { get; init; }

    /// <summary>Patterns (regular expressions, case ignored) the agent's typed text must not match: in a shell they
    /// stop a command line, in any program a reply.</summary>
    public IReadOnlyCollection<string> DeniedInputPatterns { get; init; } = Array.Empty<string>();

    /// <summary>Programs treated as interactive shells: each line the agent types is a command and its first word
    /// must pass <see cref="AllowedPrograms"/> too.</summary>
    public IReadOnlyCollection<string> ShellPrograms { get; init; } = new[] { "sh", "bash", "zsh", "fish", "dash", "ksh", "tcsh", "csh", "pwsh", "powershell", "cmd" };
}

/// <summary>How the host sets the package up. Off by default (REQ-NFR-008).</summary>
public sealed class TerminalOptions
{
    /// <summary>Whether the tools are offered at all. False by default: no tool is listed and every call is refused.</summary>
    public bool Enabled { get; init; }

    /// <summary>The approval screen; refuses everything when not set.</summary>
    public ITerminalAuthorizer Authorizer { get; init; } = new DenyAllTerminalAuthorizer();

    /// <summary>The host's restrictions.</summary>
    public TerminalPolicy Policy { get; init; } = new();

    /// <summary>The folder used when the agent names none; null makes the folder required.</summary>
    public string? DefaultWorkingDirectory { get; init; }

    /// <summary>Default width.</summary>
    public int DefaultColumns { get; init; } = 120;

    /// <summary>Default height.</summary>
    public int DefaultRows { get; init; } = 32;

    /// <summary>Bytes of raw output kept per session for the local window.</summary>
    public int HistoryBytes { get; init; } = 1024 * 1024;

    /// <summary>Completed lines kept per session for reads from a cursor.</summary>
    public int TranscriptLines { get; init; } = 5000;

    /// <summary>Longest line kept from output that wraps without a newline; the start of a longer line is cut, and
    /// the line says how many characters were cut.</summary>
    public int LineCharacters { get; init; } = 64 * 1024;

    /// <summary>How long approved agent input may wait for a full terminal to take it; what is not taken by then is
    /// dropped, and the result says how much was sent.</summary>
    public TimeSpan InputWriteLimit { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Most sessions one scope may hold open at once.</summary>
    public int MaxSessionsPerScope { get; init; } = 8;

    /// <summary>Whether the package answers terminal queries (cursor position, device attributes) itself. Leave it
    /// on unless the host's own terminal window answers them, or programs that ask will wait forever.</summary>
    public bool AnswerTerminalQueries { get; init; } = true;

    /// <summary>Variables added to every program's environment (after the app's own and before the launch's).</summary>
    public IReadOnlyDictionary<string, string>? Environment { get; init; }

    /// <summary>Exact strings the host knows are secret (its keys and tokens); hidden from every model-bound result.</summary>
    public IReadOnlyCollection<string> KnownSecrets { get; init; } = Array.Empty<string>();

    /// <summary>Extra secret patterns (regular expressions) the host adds to the built-in ones.</summary>
    public IReadOnlyCollection<string> SecretPatterns { get; init; } = Array.Empty<string>();

    /// <summary>Where the package logs; every line is filtered for secrets first.</summary>
    public ILogger? Logger { get; init; }

    /// <summary>How long a closing session waits for its programs to end before forcing them.</summary>
    public TimeSpan CloseGrace { get; init; } = TimeSpan.FromSeconds(2);
}
