using System.Runtime.InteropServices;
using System.Text;

namespace TechieRag.Terminals.Pty;

/// <summary>
/// The macOS and Mac Catalyst pseudoterminal (REQ-FN-074): <c>openpty</c> makes the terminal pair, and
/// <c>posix_spawn</c> with <c>POSIX_SPAWN_SETSID</c> starts the program as the leader of a new session whose first
/// opened file is the terminal, which makes it the program's controlling terminal (so <c>/dev/tty</c> opens,
/// Ctrl+C reaches the foreground job and the size change signal is delivered). Nothing forks managed code and no
/// native library ships: every call is the system's own, so a Catalyst app takes it as it is.
/// </summary>
internal sealed class UnixPseudoTerminal : IPseudoTerminalBackend
{
    /// <inheritdoc />
    public IPseudoTerminalProcess Start(PseudoTerminalStart start) => UnixPseudoTerminalProcess.Start(start);
}

/// <summary>One program on one macOS pseudoterminal.</summary>
internal sealed class UnixPseudoTerminalProcess : IPseudoTerminalProcess
{
    private readonly int master;
    private readonly int terminalDevice;
    private readonly TaskCompletionSource<ProcessExit> exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ManualResetEventSlim readerDone = new(false);
    private readonly object writeGate = new();

    // Held while a process is matched against this session's terminal and signalled, and while the terminal is
    // closed: once closed, its device number can belong to another session's new terminal, so it proves nothing.
    private readonly object terminalGate = new();
    private volatile bool closing;
    private volatile bool stopReading;
    private bool readerStarted;
    private int closed;

    private readonly ProcessIdentity? leader;
    private readonly int sessionId;
    private readonly uint userId = UnixProcesses.CurrentUserId();

    private UnixPseudoTerminalProcess(int master, int processId, int terminalDevice)
    {
        this.master = master;
        ProcessId = processId;
        this.terminalDevice = terminalDevice;
        leader = UnixProcesses.Identify(processId);

        // POSIX_SPAWN_SETSID made the program the leader of a new session whose id is its pid.
        sessionId = UnixProcesses.SessionOf(processId) == processId ? processId : -1;
        var waiter = new Thread(WaitForExit) { IsBackground = true, Name = $"techierag-terminal-wait-{processId}" };
        waiter.Start();
    }

    /// <inheritdoc />
    public int ProcessId { get; }

    /// <inheritdoc />
    public Task<ProcessExit> Exited => exited.Task;

    /// <summary>Starts the program; throws <see cref="TerminalStartException"/> with the system's reason on failure.</summary>
    /// <param name="start">What to start.</param>
    /// <returns>The running process.</returns>
    public static unsafe UnixPseudoTerminalProcess Start(PseudoTerminalStart start)
    {
        var size = new WinSize { Rows = (ushort)start.Rows, Columns = (ushort)start.Columns };
        int master;
        int slave;
        var name = new byte[128];
        fixed (byte* namePointer = name)
        {
            if (Native.OpenPty(&master, &slave, namePointer, IntPtr.Zero, &size) != 0)
            {
                throw new TerminalStartException($"The system could not create a pseudoterminal ({Marshal.GetLastPInvokeErrorMessage()}).");
            }
        }

        var slaveName = Encoding.UTF8.GetString(name, 0, Array.IndexOf(name, (byte)0));
        var device = Native.DeviceOf(slaveName);
        var arguments = new List<string>(start.Arguments.Count + 1) { start.Program };
        arguments.AddRange(start.Arguments);
        var argv = NativeStrings.Allocate(arguments);
        var envp = NativeStrings.Allocate(start.Environment.Select(pair => $"{pair.Key}={pair.Value}").ToList());
        var program = Marshal.StringToCoTaskMemUTF8(start.Program);
        var path = Marshal.StringToCoTaskMemUTF8(slaveName);
        var folder = Marshal.StringToCoTaskMemUTF8(start.WorkingDirectory);
        IntPtr actions = IntPtr.Zero;
        IntPtr attributes = IntPtr.Zero;
        try
        {
            Check(Native.FileActionsInit(&actions), "prepare the start");
            Check(Native.AttrInit(&attributes), "prepare the start");

            // The new session has no controlling terminal; the first terminal its leader opens without O_NOCTTY
            // becomes it. Descriptor 0 is that open; 1 and 2 copy it. POSIX_SPAWN_CLOEXEC_DEFAULT closes every other
            // descriptor of this app, so the program inherits nothing but its terminal.
            Check(Native.FileActionsAddChdir(&actions, folder), "set the working folder");
            Check(Native.FileActionsAddOpen(&actions, 0, path, Native.ORdWr, 0), "open the terminal");
            Check(Native.FileActionsAddDup2(&actions, 0, 1), "connect the output");
            Check(Native.FileActionsAddDup2(&actions, 0, 2), "connect the errors");
            uint noSignals = 0;
            var allSignals = uint.MaxValue;
            Check(Native.AttrSetSigMask(&attributes, &noSignals), "clear the signal mask");
            Check(Native.AttrSetSigDefault(&attributes, &allSignals), "reset the signals");
            Check(Native.AttrSetFlags(&attributes, (short)(Native.PosixSpawnSetSid | Native.PosixSpawnSetSigMask | Native.PosixSpawnSetSigDef | Native.PosixSpawnCloExecDefault)), "set the start flags");

            int pid;
            var result = Native.PosixSpawn(&pid, program, &actions, &attributes, argv, envp);
            if (result != 0)
            {
                Native.Close(master);
                throw new TerminalStartException($"The program '{start.Program}' could not start: {Marshal.GetPInvokeErrorMessage(result)} (error {result}).");
            }

            // Writes never block: agent input is checked and started in one step while output processing waits, which
            // must not hang on a full terminal. Blocking writers loop on EAGAIN instead.
            var on = 1;
            Native.SetNonBlocking(master, &on);
            return new UnixPseudoTerminalProcess(master, pid, device);
        }
        catch (TerminalStartException)
        {
            throw;
        }
        catch (Exception failure)
        {
            Native.Close(master);
            throw new TerminalStartException($"The program '{start.Program}' could not start: {failure.Message}", failure);
        }
        finally
        {
            // This app's copy of the slave is closed so the program's exit is seen as the end of output.
            Native.Close(slave);
            if (actions != IntPtr.Zero)
            {
                Native.FileActionsDestroy(&actions);
            }

            if (attributes != IntPtr.Zero)
            {
                Native.AttrDestroy(&attributes);
            }

            NativeStrings.Free(argv, arguments.Count);
            NativeStrings.Free(envp, start.Environment.Count);
            Marshal.FreeCoTaskMem(program);
            Marshal.FreeCoTaskMem(path);
            Marshal.FreeCoTaskMem(folder);
        }

        static void Check(int result, string step)
        {
            if (result != 0)
            {
                throw new TerminalStartException($"The system refused to {step}: {Marshal.GetPInvokeErrorMessage(result)}.");
            }
        }
    }

    /// <inheritdoc />
    public void StartReading(ReadOnlySpanAction onOutput, Action onEnd)
    {
        if (readerStarted)
        {
            throw new InvalidOperationException("The terminal is already being read.");
        }

        readerStarted = true;
        var reader = new Thread(() => ReadLoop(onOutput, onEnd)) { IsBackground = true, Name = $"techierag-terminal-read-{ProcessId}" };
        reader.Start();
    }

    /// <inheritdoc />
    public unsafe void Write(ReadOnlySpan<byte> data)
    {
        lock (writeGate)
        {
            if (Volatile.Read(ref closed) != 0)
            {
                throw new ObjectDisposedException(nameof(UnixPseudoTerminalProcess), "The terminal is closed.");
            }

            fixed (byte* pointer = data)
            {
                var offset = 0;
                while (offset < data.Length)
                {
                    var written = Native.Write(master, pointer + offset, (nint)(data.Length - offset));
                    if (written < 0)
                    {
                        var error = Marshal.GetLastPInvokeError();
                        if (error == Native.EIntr || error == Native.EAgain)
                        {
                            // The terminal is full: wait for the program to read, unless the session is closing.
                            if (closing)
                            {
                                throw new IOException("The terminal is closing; the rest of the input was not written.");
                            }

                            Thread.Sleep(5);
                            continue;
                        }

                        throw new IOException($"Writing to the terminal failed: {Marshal.GetPInvokeErrorMessage(error)}.");
                    }

                    offset += (int)written;
                }
            }
        }
    }

    /// <inheritdoc />
    public void DiscardAgentInput()
    {
        // Nothing waits here: a write is taken by the terminal at once or not at all.
    }

    /// <inheritdoc />
    public unsafe int TryWrite(ReadOnlySpan<byte> data, IAgentDelivery? agent = null)
    {
        lock (writeGate)
        {
            if (Volatile.Read(ref closed) != 0)
            {
                throw new ObjectDisposedException(nameof(UnixPseudoTerminalProcess), "The terminal is closed.");
            }

            // The terminal takes the bytes now or not at all, so this is immediately before delivery.
            if (agent is not null && !agent.StillApproved())
            {
                return 0;
            }

            fixed (byte* pointer = data)
            {
                while (true)
                {
                    var written = Native.Write(master, pointer, data.Length);
                    if (written >= 0)
                    {
                        if (written > 0)
                        {
                            agent?.Delivered((int)written);
                        }

                        return (int)written;
                    }

                    var error = Marshal.GetLastPInvokeError();
                    if (error == Native.EIntr)
                    {
                        continue;
                    }

                    if (error == Native.EAgain)
                    {
                        return 0;
                    }

                    throw new IOException($"Writing to the terminal failed: {Marshal.GetPInvokeErrorMessage(error)}.");
                }
            }
        }
    }

    /// <inheritdoc />
    public unsafe void Resize(int columns, int rows)
    {
        var size = new WinSize { Rows = (ushort)rows, Columns = (ushort)columns };
        if (Native.SetWindowSize(master, &size) != 0)
        {
            throw new IOException($"Resizing the terminal failed: {Marshal.GetLastPInvokeErrorMessage()}.");
        }
    }

    /// <inheritdoc />
    public TerminalInputMode ReadInputMode()
    {
        if (Volatile.Read(ref closed) != 0)
        {
            return new TerminalInputMode(null, null);
        }

        var flags = Native.LocalFlags(master);
        return flags is null
            ? new TerminalInputMode(null, null)
            : new TerminalInputMode((flags.Value & Native.Echo) != 0, (flags.Value & Native.ICanon) != 0);
    }

    /// <inheritdoc />
    public async Task TerminateAsync(TimeSpan grace)
    {
        if (Volatile.Read(ref closed) != 0)
        {
            return;
        }

        // Only this session's processes: the launched process and its descendants, and anything whose controlling
        // terminal is this terminal, all of this user. Each is identified by pid AND start time, and is proven to belong
        // to the session again immediately before every signal, so a reused pid or a process that left is never hit.
        var owned = FindOwned();
        Signal(owned, Native.SigHup);
        Signal(owned, Native.SigCont);

        var deadline = DateTime.UtcNow + grace;
        while (DateTime.UtcNow < deadline && owned.Any(o => IsAlive(o.Identity)))
        {
            await Task.Delay(50).ConfigureAwait(false);
        }

        var remaining = FindOwned();
        foreach (var earlier in owned.Where(o => remaining.All(r => r.Identity.Pid != o.Identity.Pid)))
        {
            remaining.Add(earlier);
        }

        Signal(remaining, Native.SigKill);
        await Task.WhenAny(exited.Task, Task.Delay(TimeSpan.FromSeconds(2))).ConfigureAwait(false);
        CloseTerminal();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Volatile.Read(ref closed) == 0 && !exited.Task.IsCompleted)
        {
            TerminateAsync(TimeSpan.FromMilliseconds(500)).GetAwaiter().GetResult();
        }

        CloseTerminal();
        readerDone.Dispose();
    }

    private bool IsAlive(ProcessIdentity identity) =>
        identity.Pid == ProcessId ? !exited.Task.IsCompleted : UnixProcesses.IsStill(identity);

    /// <summary>The session's processes now, deepest descendants first so a parent is still there when its child is
    /// checked.</summary>
    private List<OwnedProcess> FindOwned()
    {
        lock (terminalGate)
        {
            return FindOwnedLocked();
        }
    }

    private List<OwnedProcess> FindOwnedLocked()
    {
        var found = new List<OwnedProcess>();
        var leaderAlive = !exited.Task.IsCompleted && leader is not null && UnixProcesses.IsStill(leader);
        var terminalOpen = Volatile.Read(ref closed) == 0;
        var seen = new HashSet<int> { Environment.ProcessId };
        if (leaderAlive)
        {
            var level = new List<ProcessIdentity> { leader! };
            var tree = new List<List<ProcessIdentity>> { level };
            seen.Add(leader!.Pid);
            while (level.Count > 0 && seen.Count < 4096)
            {
                var next = new List<ProcessIdentity>();
                foreach (var parent in level)
                {
                    foreach (var pid in UnixProcesses.Children(parent.Pid))
                    {
                        var child = UnixProcesses.Identify(pid);
                        if (child is not null && child.Parent == parent.Pid && child.UserId == userId && seen.Add(pid))
                        {
                            next.Add(child);
                        }
                    }
                }

                tree.Add(next);
                level = next;
            }

            for (var depth = tree.Count - 1; depth >= 0; depth--)
            {
                found.AddRange(tree[depth].Select(identity => new OwnedProcess(identity, ByDescent: true)));
            }
        }

        foreach (var pid in terminalOpen ? UnixProcesses.OnTerminal(terminalDevice) : new List<int>())
        {
            var identity = UnixProcesses.Identify(pid);
            if (identity is not null && identity.TerminalDevice == terminalDevice && identity.UserId == userId && seen.Add(pid))
            {
                found.Insert(0, new OwnedProcess(identity, ByDescent: false));
            }
        }

        // Members of the session that are neither descendants nor on the terminal any more: once the session's first
        // process ends, the terminal is taken from the session, but the session id stays. New members are taken only
        // while the first process is alive (so the id cannot have been reused); members found earlier keep their proof
        // through their own pid and start time.
        foreach (var pid in leaderAlive ? UnixProcesses.InSession(sessionId) : new List<int>())
        {
            var identity = UnixProcesses.Identify(pid);
            if (identity is not null && identity.UserId == userId && seen.Add(pid))
            {
                found.Insert(0, new OwnedProcess(identity, ByDescent: false));
            }
        }

        return found;
    }

    /// <summary>Signals each process that is, at this moment, still the same process and still the session's: on this
    /// terminal, in this session, the launched process, or a child of a process of the session that is still there.</summary>
    private void Signal(IReadOnlyList<OwnedProcess> owned, int signal)
    {
        lock (terminalGate)
        {
            SignalLocked(owned, signal);
        }
    }

    private void SignalLocked(IReadOnlyList<OwnedProcess> owned, int signal)
    {
        var terminalOpen = Volatile.Read(ref closed) == 0;
        var byPid = owned.ToDictionary(o => o.Identity.Pid, o => o.Identity);
        foreach (var process in owned)
        {
            var now = UnixProcesses.Identify(process.Identity.Pid);
            if (now is null || now.StartSeconds != process.Identity.StartSeconds || now.StartMicroseconds != process.Identity.StartMicroseconds ||
                now.UserId != userId)
            {
                continue;
            }

            var onTerminal = terminalOpen && terminalDevice >= 0 && now.TerminalDevice == terminalDevice;
            var inSession = sessionId > 0 && UnixProcesses.SessionOf(now.Pid) == sessionId;
            var isLeader = leader is not null && now.Pid == leader.Pid && !exited.Task.IsCompleted;
            var childOfSession = byPid.TryGetValue(now.Parent, out var parent) && UnixProcesses.IsStill(parent);
            if (onTerminal || inSession || isLeader || childOfSession)
            {
                Native.Kill(now.Pid, signal);
            }
        }
    }

    private void CloseTerminal()
    {
        if (Interlocked.Exchange(ref closed, 1) != 0)
        {
            return;
        }

        closing = true;
        stopReading = true;
        if (readerStarted)
        {
            readerDone.Wait(TimeSpan.FromSeconds(2));
        }

        // Not while a process is being matched to this terminal and signalled (terminalGate), nor mid-write.
        lock (terminalGate)
        {
            lock (writeGate)
            {
                Native.Close(master);
            }
        }
    }

    private unsafe void ReadLoop(ReadOnlySpanAction onOutput, Action onEnd)
    {
        var buffer = new byte[8192];
        try
        {
            fixed (byte* pointer = buffer)
            {
                while (true)
                {
                    var poll = new PollFd { Descriptor = master, Events = Native.PollIn };
                    var ready = Native.Poll(&poll, 1, 100);
                    if (ready < 0)
                    {
                        if (Marshal.GetLastPInvokeError() == Native.EIntr)
                        {
                            continue;
                        }

                        break;
                    }

                    if (ready == 0)
                    {
                        // Nothing to read. A stop asked while idle ends the loop; a stop with output waiting drains
                        // it first (the last screen is kept for the final read).
                        if (stopReading)
                        {
                            break;
                        }

                        continue;
                    }

                    var count = Native.Read(master, pointer, buffer.Length);
                    if (count > 0)
                    {
                        onOutput(new ReadOnlySpan<byte>(pointer, (int)count));
                        continue;
                    }

                    if (count < 0 && Marshal.GetLastPInvokeError() is Native.EIntr or Native.EAgain)
                    {
                        continue;
                    }

                    // 0 or EIO: every holder of the terminal's other end has gone.
                    break;
                }
            }
        }
        finally
        {
            readerDone.Set();
            onEnd();
        }
    }

    private void WaitForExit()
    {
        while (true)
        {
            var result = Native.WaitPid(ProcessId, out var status, 0);
            if (result == ProcessId)
            {
                var signal = status & 0x7f;
                if (signal == 0x7f)
                {
                    continue;
                }

                exited.TrySetResult(signal == 0 ? new ProcessExit((status >> 8) & 0xff, null) : new ProcessExit(null, signal));
                return;
            }

            var error = Marshal.GetLastPInvokeError();
            if (result < 0 && error == Native.EIntr)
            {
                continue;
            }

            // ECHILD: something else in this process reaped the child, so its status was never seen. Report the end
            // with no code rather than invent one; wait for the process to vanish first.
            while (Native.Kill(ProcessId, 0) == 0)
            {
                Thread.Sleep(50);
            }

            exited.TrySetResult(new ProcessExit(null, null));
            return;
        }
    }

    private sealed record OwnedProcess(ProcessIdentity Identity, bool ByDescent);

    [StructLayout(LayoutKind.Sequential)]
    private struct WinSize
    {
        public ushort Rows;
        public ushort Columns;
        public ushort PixelWidth;
        public ushort PixelHeight;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PollFd
    {
        public int Descriptor;
        public short Events;
        public short ReturnedEvents;
    }

    /// <summary>The system calls, all from libSystem (present in every macOS and Mac Catalyst process).</summary>
    private static unsafe class Native
    {
        public const int ORdWr = 0x0002;
        public const int PosixSpawnSetSigDef = 0x0004;
        public const int PosixSpawnSetSigMask = 0x0008;
        public const int PosixSpawnSetSid = 0x0400;
        public const int PosixSpawnCloExecDefault = 0x4000;
        public const int EIntr = 4;
        public const int EAgain = 35;
        public const int SigHup = 1;
        public const int SigKill = 9;
        public const int SigCont = 19;
        public const short PollIn = 0x0001;
        public const ulong Echo = 0x00000008;
        public const ulong ICanon = 0x00000100;
        private const string System = "/usr/lib/libSystem.B.dylib";
        private const ulong TiocSWinSz = 0x80087467;
        private const ulong FionBio = 0x8004667E;

        [DllImport(System, EntryPoint = "openpty", SetLastError = true)]
        public static extern int OpenPty(int* master, int* slave, byte* name, IntPtr termios, WinSize* size);

        [DllImport(System, EntryPoint = "posix_spawn")]
        public static extern int PosixSpawn(int* pid, IntPtr path, IntPtr* fileActions, IntPtr* attributes, IntPtr argv, IntPtr envp);

        [DllImport(System, EntryPoint = "posix_spawn_file_actions_init")]
        public static extern int FileActionsInit(IntPtr* actions);

        [DllImport(System, EntryPoint = "posix_spawn_file_actions_destroy")]
        public static extern int FileActionsDestroy(IntPtr* actions);

        [DllImport(System, EntryPoint = "posix_spawn_file_actions_addopen")]
        public static extern int FileActionsAddOpen(IntPtr* actions, int descriptor, IntPtr path, int flags, ushort mode);

        [DllImport(System, EntryPoint = "posix_spawn_file_actions_adddup2")]
        public static extern int FileActionsAddDup2(IntPtr* actions, int descriptor, int copy);

        [DllImport(System, EntryPoint = "posix_spawn_file_actions_addchdir_np")]
        public static extern int FileActionsAddChdir(IntPtr* actions, IntPtr path);

        [DllImport(System, EntryPoint = "posix_spawnattr_init")]
        public static extern int AttrInit(IntPtr* attributes);

        [DllImport(System, EntryPoint = "posix_spawnattr_destroy")]
        public static extern int AttrDestroy(IntPtr* attributes);

        [DllImport(System, EntryPoint = "posix_spawnattr_setflags")]
        public static extern int AttrSetFlags(IntPtr* attributes, short flags);

        [DllImport(System, EntryPoint = "posix_spawnattr_setsigmask")]
        public static extern int AttrSetSigMask(IntPtr* attributes, uint* mask);

        [DllImport(System, EntryPoint = "posix_spawnattr_setsigdefault")]
        public static extern int AttrSetSigDefault(IntPtr* attributes, uint* signals);

        [DllImport(System, EntryPoint = "read", SetLastError = true)]
        public static extern nint Read(int descriptor, byte* buffer, nint count);

        [DllImport(System, EntryPoint = "write", SetLastError = true)]
        public static extern nint Write(int descriptor, byte* buffer, nint count);

        [DllImport(System, EntryPoint = "close", SetLastError = true)]
        public static extern int Close(int descriptor);

        [DllImport(System, EntryPoint = "poll", SetLastError = true)]
        public static extern int Poll(PollFd* descriptors, uint count, int timeoutMilliseconds);

        [DllImport(System, EntryPoint = "waitpid", SetLastError = true)]
        public static extern int WaitPid(int pid, out int status, int options);

        [DllImport(System, EntryPoint = "kill", SetLastError = true)]
        public static extern int Kill(int pid, int signal);

        [DllImport(System, EntryPoint = "tcgetattr", SetLastError = true)]
        private static extern int TcGetAttr(int descriptor, byte* termios);


        [DllImport(System, EntryPoint = "stat", SetLastError = true)]
        private static extern int StatArm64(IntPtr path, byte* buffer);

        [DllImport(System, EntryPoint = "stat$INODE64", SetLastError = true)]
        private static extern int StatX64(IntPtr path, byte* buffer);

        // ioctl is variadic. On Apple arm64 a variadic argument travels on the stack while named ones use x0 to x7,
        // so the size pointer is passed after six unused register arguments; on x64 it is the plain third argument.
        [DllImport(System, EntryPoint = "ioctl", SetLastError = true)]
        private static extern int IoctlArm64(int descriptor, ulong request, nint x2, nint x3, nint x4, nint x5, nint x6, nint x7, WinSize* size);

        [DllImport(System, EntryPoint = "ioctl", SetLastError = true)]
        private static extern int IoctlX64(int descriptor, ulong request, WinSize* size);

        [DllImport(System, EntryPoint = "ioctl", SetLastError = true)]
        private static extern int IoctlIntArm64(int descriptor, ulong request, nint x2, nint x3, nint x4, nint x5, nint x6, nint x7, int* value);

        [DllImport(System, EntryPoint = "ioctl", SetLastError = true)]
        private static extern int IoctlIntX64(int descriptor, ulong request, int* value);

        /// <summary>FIONBIO: non-blocking reads and writes on the descriptor (ioctl is variadic; see SetWindowSize).</summary>
        public static int SetNonBlocking(int descriptor, int* on) => RuntimeInformation.ProcessArchitecture == Architecture.Arm64
            ? IoctlIntArm64(descriptor, FionBio, 0, 0, 0, 0, 0, 0, on)
            : IoctlIntX64(descriptor, FionBio, on);

        public static int SetWindowSize(int descriptor, WinSize* size) => RuntimeInformation.ProcessArchitecture == Architecture.Arm64
            ? IoctlArm64(descriptor, TiocSWinSz, 0, 0, 0, 0, 0, 0, size)
            : IoctlX64(descriptor, TiocSWinSz, size);

        /// <summary>The terminal's local flags (c_lflag, the fourth 8-byte field of the macOS termios).</summary>
        public static ulong? LocalFlags(int descriptor)
        {
            var termios = stackalloc byte[128];
            return TcGetAttr(descriptor, termios) == 0 ? *(ulong*)(termios + 24) : null;
        }

        /// <summary>The device number of a terminal file (st_rdev, at byte 24 of the 64-bit-inode stat).</summary>
        public static int DeviceOf(string path)
        {
            var buffer = stackalloc byte[256];
            var name = Marshal.StringToCoTaskMemUTF8(path);
            try
            {
                var result = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? StatArm64(name, buffer) : StatX64(name, buffer);
                return result == 0 ? *(int*)(buffer + 24) : -1;
            }
            finally
            {
                Marshal.FreeCoTaskMem(name);
            }
        }

    }
}

/// <summary>NUL-terminated arrays of UTF-8 strings for argv and envp.</summary>
internal static class NativeStrings
{
    /// <summary>Allocates the array; free it with <see cref="Free"/>.</summary>
    /// <param name="values">The strings.</param>
    /// <returns>The array's address.</returns>
    public static IntPtr Allocate(IReadOnlyList<string> values)
    {
        var array = Marshal.AllocCoTaskMem(IntPtr.Size * (values.Count + 1));
        for (var i = 0; i < values.Count; i++)
        {
            Marshal.WriteIntPtr(array, i * IntPtr.Size, Marshal.StringToCoTaskMemUTF8(values[i]));
        }

        Marshal.WriteIntPtr(array, values.Count * IntPtr.Size, IntPtr.Zero);
        return array;
    }

    /// <summary>Frees an array made by <see cref="Allocate"/>.</summary>
    /// <param name="array">The array.</param>
    /// <param name="count">How many strings it holds.</param>
    public static void Free(IntPtr array, int count)
    {
        for (var i = 0; i < count; i++)
        {
            Marshal.FreeCoTaskMem(Marshal.ReadIntPtr(array, i * IntPtr.Size));
        }

        Marshal.FreeCoTaskMem(array);
    }
}
