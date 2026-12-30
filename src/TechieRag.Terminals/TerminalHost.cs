using System.Collections;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using TechieRag.Terminals.Pty;

namespace TechieRag.Terminals;

/// <summary>A session event with the session it came from.</summary>
/// <typeparam name="T">The payload.</typeparam>
/// <param name="Session">The session.</param>
/// <param name="Value">The payload.</param>
public sealed record TerminalEvent<T>(TerminalSession Session, T Value);

/// <summary>
/// Keeps an app's terminal sessions alive across chat turns (REQ-FN-076) and tells the app about output, ends and
/// possible requests for input (REQ-FN-079). One host per app; the host app owns it, not the model. Sessions are
/// only ever created here: nothing attaches to an existing process by id or window title.
/// </summary>
public sealed class TerminalHost : IAsyncDisposable
{
    private readonly ConcurrentDictionary<string, TerminalSession> sessions = new(StringComparer.Ordinal);
    private readonly IPseudoTerminalBackend? backend;

    /// <summary>Creates the host.</summary>
    /// <param name="options">The settings; off by default.</param>
    public TerminalHost(TerminalOptions? options = null)
        : this(options ?? new TerminalOptions(), null)
    {
    }

    internal TerminalHost(TerminalOptions options, IPseudoTerminalBackend? backend)
    {
        Options = options;
        this.backend = backend;
        Filter = new SecretFilter(options.KnownSecrets, options.SecretPatterns);
    }

    /// <summary>A session was opened (including one that failed to start).</summary>
    public event EventHandler<TerminalSession>? SessionOpened;

    /// <summary>Raw output arrived, for the local window.</summary>
    public event EventHandler<TerminalEvent<TerminalChunk>>? OutputReceived;

    /// <summary>A session's screen shows a possible request for input; show the lines to the owner.</summary>
    public event EventHandler<TerminalEvent<TerminalPrompt>>? PossibleInputRequest;

    /// <summary>A session's program ended or the session closed.</summary>
    public event EventHandler<TerminalEvent<TerminalSessionInfo>>? SessionEnded;

    /// <summary>The owner typed into a session; pending agent input was dropped.</summary>
    public event EventHandler<TerminalSession>? OwnerTookOver;

    /// <summary>The settings.</summary>
    public TerminalOptions Options { get; }

    /// <summary>The filter applied to everything bound for the model or the log.</summary>
    public SecretFilter Filter { get; }

    /// <summary>Launches a program in a new session. A program that cannot start gives a session in
    /// <see cref="TerminalSessionState.FailedToStart"/> rather than an exception, so the failure can be listed.</summary>
    /// <param name="scope">The account and workspace, from the host.</param>
    /// <param name="launch">What to launch.</param>
    /// <returns>The session.</returns>
    /// <exception cref="InvalidOperationException">When the scope already holds the most sessions allowed.</exception>
    public TerminalSession Open(TerminalScope scope, TerminalLaunch launch)
    {
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(launch);
        if (List(scope).Count(s => s.State == TerminalSessionState.Running) >= Options.MaxSessionsPerScope)
        {
            throw new InvalidOperationException($"This workspace already has {Options.MaxSessionsPerScope} running terminal sessions; close one first.");
        }

        var environment = BuildEnvironment(launch.Environment);
        var program = ResolveProgram(launch.Program, launch.WorkingDirectory, environment, out var notFound);
        var session = new TerminalSession(NewId(), scope, string.IsNullOrWhiteSpace(launch.Name) ? "terminal" : launch.Name.Trim(), program,
            launch.Arguments.ToList(), launch.WorkingDirectory, launch.Columns ?? Options.DefaultColumns, launch.Rows ?? Options.DefaultRows, Options, Filter);
        sessions[session.Id] = session;
        session.OutputReceived += (_, chunk) => OutputReceived?.Invoke(this, new TerminalEvent<TerminalChunk>(session, chunk));
        session.PossibleInputRequest += (_, prompt) => PossibleInputRequest?.Invoke(this, new TerminalEvent<TerminalPrompt>(session, prompt));
        session.Ended += (_, info) => SessionEnded?.Invoke(this, new TerminalEvent<TerminalSessionInfo>(session, info));
        session.OwnerTookOver += (_, _) => OwnerTookOver?.Invoke(this, session);

        if (!Directory.Exists(launch.WorkingDirectory))
        {
            session.Fail($"The working folder '{launch.WorkingDirectory}' does not exist.");
        }
        else if (notFound is not null)
        {
            session.Fail(notFound);
        }
        else
        {
            session.Start(backend ?? PseudoTerminalBackends.ForThisMachine(), environment);
        }

        SessionOpened?.Invoke(this, session);
        return session;
    }

    /// <summary>The sessions this scope opened, newest last. Other scopes' sessions are never listed.</summary>
    /// <param name="scope">The account and workspace.</param>
    /// <returns>The sessions.</returns>
    public IReadOnlyList<TerminalSession> List(TerminalScope scope) =>
        sessions.Values.Where(s => s.Scope == scope).OrderBy(s => s.StartedAt).ToList();

    /// <summary>Finds a session by id within the scope; another scope's id is reported as unknown.</summary>
    /// <param name="scope">The account and workspace.</param>
    /// <param name="sessionId">The id.</param>
    /// <returns>The session, or null.</returns>
    public TerminalSession? Find(TerminalScope scope, string sessionId) =>
        sessionId is not null && sessions.TryGetValue(sessionId, out var session) && session.Scope == scope ? session : null;

    /// <summary>Drops an ended session from the list; its last read is gone after this.</summary>
    /// <param name="scope">The account and workspace.</param>
    /// <param name="sessionId">The id.</param>
    /// <returns>Whether it was removed.</returns>
    public bool Forget(TerminalScope scope, string sessionId)
    {
        var session = Find(scope, sessionId);
        return session is not null && session.State != TerminalSessionState.Running && sessions.TryRemove(sessionId, out _);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        await Task.WhenAll(sessions.Values.Select(s => s.CloseAsync())).ConfigureAwait(false);
    }

    internal static string NewId() => "term-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();

    internal static string ResolveProgram(string program, string workingDirectory, IReadOnlyDictionary<string, string> environment, out string? notFound)
    {
        notFound = null;
        if (string.IsNullOrWhiteSpace(program))
        {
            notFound = "No program was named.";
            return string.Empty;
        }

        var windows = OperatingSystem.IsWindows();
        if (program.Contains('/') || (windows && (program.Contains('\\') || program.Contains(':'))))
        {
            var full = Path.IsPathRooted(program) ? program : Path.GetFullPath(Path.Combine(workingDirectory, program));
            if (!IsExecutable(full))
            {
                notFound = $"The program '{full}' does not exist or cannot be run.";
            }

            return full;
        }

        environment.TryGetValue("PATH", out var path);
        var extensions = windows ? (environment.TryGetValue("PATHEXT", out var ext) ? ext : ".EXE;.CMD;.BAT;.COM").Split(';', StringSplitOptions.RemoveEmptyEntries) : new[] { string.Empty };
        foreach (var folder in (path ?? string.Empty).Split(windows ? ';' : ':', StringSplitOptions.RemoveEmptyEntries))
        {
            foreach (var extension in windows && Path.HasExtension(program) ? new[] { string.Empty } : extensions)
            {
                var candidate = Path.Combine(folder, program + extension);
                if (IsExecutable(candidate))
                {
                    return candidate;
                }
            }
        }

        notFound = $"The program '{program}' was not found on the PATH ({path ?? "empty"}).";
        return program;
    }

    private static bool IsExecutable(string path)
    {
        if (!File.Exists(path))
        {
            return false;
        }

        return OperatingSystem.IsWindows()
            || (File.GetUnixFileMode(path) & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0;
    }

    internal Dictionary<string, string> BuildEnvironment(IReadOnlyDictionary<string, string>? launch)
    {
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var environment = new Dictionary<string, string>(comparer);
        foreach (DictionaryEntry entry in System.Environment.GetEnvironmentVariables())
        {
            environment[(string)entry.Key] = (string?)entry.Value ?? string.Empty;
        }

        if (!OperatingSystem.IsWindows())
        {
            environment["TERM"] = "xterm-256color";
            environment.TryAdd("LANG", "en_US.UTF-8");
            environment.TryAdd("PATH", "/usr/bin:/bin:/usr/sbin:/sbin");
        }

        foreach (var pair in Options.Environment ?? new Dictionary<string, string>())
        {
            environment[pair.Key] = pair.Value;
        }

        foreach (var pair in launch ?? new Dictionary<string, string>())
        {
            environment[pair.Key] = pair.Value;
        }

        return environment;
    }
}
