using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace TechieRag.Terminals.Pty;

/// <summary>
/// The Windows pseudoterminal (REQ-FN-075): the in-box ConPTY (<c>CreatePseudoConsole</c>, Windows 10 1809 and
/// later). The program starts suspended inside a job object that kills only its own tree when the session closes.
/// The output pipe is read to its end while <c>ClosePseudoConsole</c> runs, because ConPTY flushes its last frame on
/// close and blocks until someone reads it. Built on every system; run only on Windows (checked on the laptop).
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsPseudoTerminal : IPseudoTerminalBackend
{
    /// <inheritdoc />
    public IPseudoTerminalProcess Start(PseudoTerminalStart start) => WindowsPseudoTerminalProcess.Start(start);
}

/// <summary>One program on one ConPTY.</summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsPseudoTerminalProcess : IPseudoTerminalProcess
{
    private readonly IntPtr console;
    private readonly SafeFileHandle input;
    private readonly SafeFileHandle output;
    private readonly IntPtr process;
    private readonly IntPtr job;
    private readonly FileStream writer;
    private readonly TaskCompletionSource<ProcessExit> exited = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ManualResetEventSlim readerDone = new(false);
    // Input goes through a bounded queue to a writer thread: an anonymous pipe has no non-blocking write, and a
    // blocking write must never run under a session lock or hold up closing (REQ-FN-078). Queued agent input is
    // checked again right before delivery (REQ-NFR-008).
    private readonly InputOutbox outbox;
    private bool readerStarted;
    private int closed;

    private WindowsPseudoTerminalProcess(IntPtr console, SafeFileHandle input, SafeFileHandle output, IntPtr process, IntPtr job, int processId)
    {
        this.console = console;
        this.input = input;
        this.output = output;
        this.process = process;
        this.job = job;
        ProcessId = processId;
        writer = new FileStream(input, FileAccess.Write, 1, false);
        outbox = new InputOutbox(64 * 1024, chunk =>
        {
            // Blocking, on the outbox thread only, with no lock held: closing the pseudoconsole breaks the pipe.
            writer.Write(chunk);
            writer.Flush();
        }, $"techierag-terminal-write-{processId}");
        var waiter = new Thread(WaitForExit) { IsBackground = true, Name = $"techierag-terminal-wait-{processId}" };
        waiter.Start();
    }

    /// <inheritdoc />
    public int ProcessId { get; }

    /// <inheritdoc />
    public Task<ProcessExit> Exited => exited.Task;

    /// <summary>Starts the program on a new ConPTY.</summary>
    /// <param name="start">What to start.</param>
    /// <returns>The running process.</returns>
    public static WindowsPseudoTerminalProcess Start(PseudoTerminalStart start)
    {
        if (!Native.CreatePipe(out var consoleInput, out var ourInput, IntPtr.Zero, 0) ||
            !Native.CreatePipe(out var ourOutput, out var consoleOutput, IntPtr.Zero, 0))
        {
            throw new TerminalStartException($"Windows could not create the terminal pipes ({new Win32Exception().Message}).");
        }

        var size = new Coord { X = (short)start.Columns, Y = (short)start.Rows };
        var result = Native.CreatePseudoConsole(size, consoleInput, consoleOutput, 0, out var console);
        consoleInput.Dispose();
        consoleOutput.Dispose();
        if (result != 0)
        {
            throw new TerminalStartException($"Windows could not create a pseudoconsole (HRESULT 0x{result:X8}); ConPTY needs Windows 10 1809 or later.");
        }

        var attributeSize = IntPtr.Zero;
        Native.InitializeProcThreadAttributeList(IntPtr.Zero, 1, 0, ref attributeSize);
        var attributes = Marshal.AllocHGlobal(attributeSize);
        var environment = Marshal.StringToHGlobalUni(string.Concat(start.Environment.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase).Select(pair => $"{pair.Key}={pair.Value}\0")) + "\0");
        try
        {
            if (!Native.InitializeProcThreadAttributeList(attributes, 1, 0, ref attributeSize) ||
                !Native.UpdateProcThreadAttribute(attributes, 0, (IntPtr)Native.ProcThreadAttributePseudoConsole, console, (IntPtr)IntPtr.Size, IntPtr.Zero, IntPtr.Zero))
            {
                throw new TerminalStartException($"Windows refused the pseudoconsole attribute ({new Win32Exception().Message}).");
            }

            var startup = new StartupInfoEx();
            startup.StartupInfo.Cb = Marshal.SizeOf<StartupInfoEx>();
            startup.AttributeList = attributes;
            var commandLine = new StringBuilder(CommandLine.Join(start.Program, start.Arguments));
            if (!Native.CreateProcess(start.Program, commandLine, IntPtr.Zero, IntPtr.Zero, false,
                    Native.ExtendedStartupInfoPresent | Native.CreateUnicodeEnvironment | Native.CreateSuspended,
                    environment, start.WorkingDirectory, ref startup, out var information))
            {
                var error = new Win32Exception();
                Native.ClosePseudoConsole(console);
                throw new TerminalStartException($"The program '{start.Program}' could not start: {error.Message} (error {error.NativeErrorCode}).");
            }

            // The child is still suspended: it runs only once it sits in a kill-on-close job. Any failure ends it and
            // fails the start (REQ-FN-075).
            var steps = new JobSteps(information, console, ourInput, ourOutput);
            ChildContainment.Contain(steps);
            Native.CloseHandle(information.Thread);
            return new WindowsPseudoTerminalProcess(console, ourInput, ourOutput, information.Process, steps.Job, information.ProcessId);
        }
        finally
        {
            Native.DeleteProcThreadAttributeList(attributes);
            Marshal.FreeHGlobal(attributes);
            Marshal.FreeHGlobal(environment);
        }
    }

    /// <summary>The containment steps on the real system calls.</summary>
    private sealed class JobSteps : IChildContainment
    {
        private readonly ProcessInformation information;
        private readonly IntPtr console;
        private readonly SafeFileHandle input;
        private readonly SafeFileHandle output;

        public JobSteps(ProcessInformation information, IntPtr console, SafeFileHandle input, SafeFileHandle output)
        {
            this.information = information;
            this.console = console;
            this.input = input;
            this.output = output;
        }

        public IntPtr Job { get; private set; }

        public bool CreateJob()
        {
            Job = Native.CreateJobObject(IntPtr.Zero, null);
            return Job != IntPtr.Zero;
        }

        public bool ConfigureJob()
        {
            var limits = new JobObjectExtendedLimitInformation { BasicLimitInformation = new JobObjectBasicLimitInformation { LimitFlags = Native.JobObjectLimitKillOnJobClose } };
            return Native.SetInformationJobObject(Job, Native.JobObjectExtendedLimitInformationClass, ref limits, Marshal.SizeOf<JobObjectExtendedLimitInformation>());
        }

        public bool AssignToJob() => Native.AssignProcessToJobObject(Job, information.Process);

        public bool Resume() => Native.ResumeThread(information.Thread) != uint.MaxValue;

        public void EndChild()
        {
            Native.TerminateProcess(information.Process, 1);
            Native.CloseHandle(information.Thread);
            Native.CloseHandle(information.Process);
            if (Job != IntPtr.Zero)
            {
                Native.CloseHandle(Job);
            }

            Native.ClosePseudoConsole(console);
            input.Dispose();
            output.Dispose();
        }

        public string LastError() => new Win32Exception().Message;
    }

    /// <inheritdoc />
    public void StartReading(ReadOnlySpanAction onOutput, Action onEnd)
    {
        if (readerStarted)
        {
            throw new InvalidOperationException("The terminal is already being read.");
        }

        readerStarted = true;
        var reader = new Thread(() =>
        {
            var buffer = new byte[8192];
            try
            {
                using var stream = new FileStream(output, FileAccess.Read, 1, false);
                int count;
                while ((count = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    onOutput(buffer.AsSpan(0, count));
                }
            }
            catch (IOException)
            {
                // The pipe broke: the pseudoconsole is gone.
            }
            catch (ObjectDisposedException)
            {
                // Closed while reading.
            }
            finally
            {
                readerDone.Set();
                onEnd();
            }
        })
        { IsBackground = true, Name = $"techierag-terminal-read-{ProcessId}" };
        reader.Start();
    }

    /// <inheritdoc />
    public void Write(ReadOnlySpan<byte> data)
    {
        var offset = 0;
        while (offset < data.Length)
        {
            var taken = TryWrite(data[offset..]);
            offset += taken;
            if (taken == 0)
            {
                Thread.Sleep(5);
            }
        }
    }

    /// <inheritdoc />
    public void DiscardAgentInput() => outbox.DiscardAgentInput();

    /// <inheritdoc />
    public int TryWrite(ReadOnlySpan<byte> data, IAgentDelivery? agent = null)
    {
        if (Volatile.Read(ref closed) != 0)
        {
            throw new ObjectDisposedException(nameof(WindowsPseudoTerminalProcess), "The terminal is closed.");
        }

        return outbox.TryEnqueue(data, agent);
    }

    /// <inheritdoc />
    public void Resize(int columns, int rows)
    {
        var result = Native.ResizePseudoConsole(console, new Coord { X = (short)columns, Y = (short)rows });
        if (result != 0)
        {
            throw new IOException($"Resizing the pseudoconsole failed (HRESULT 0x{result:X8}).");
        }
    }

    /// <inheritdoc />
    public TerminalInputMode ReadInputMode() => new(null, null);

    /// <inheritdoc />
    public async Task TerminateAsync(TimeSpan grace)
    {
        if (Volatile.Read(ref closed) != 0)
        {
            return;
        }

        // Closing the pseudoconsole asks the console programs to end (CTRL_CLOSE_EVENT); the job ends the rest of
        // this session's tree, and only it.
        var closing = Task.Run(ClosePseudoConsoleDraining);
        await Task.WhenAny(exited.Task, Task.Delay(grace)).ConfigureAwait(false);
        Native.TerminateJobObject(job, 1);
        await Task.WhenAny(closing, Task.Delay(TimeSpan.FromSeconds(5))).ConfigureAwait(false);
        Release();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (Volatile.Read(ref closed) == 0)
        {
            TerminateAsync(TimeSpan.FromMilliseconds(500)).GetAwaiter().GetResult();
        }

        readerDone.Dispose();
    }

    private void ClosePseudoConsoleDraining()
    {
        // The reader thread keeps draining the output pipe while this call blocks; without it, it never returns.
        Native.ClosePseudoConsole(console);
    }

    private void Release()
    {
        if (Interlocked.Exchange(ref closed, 1) != 0)
        {
            return;
        }

        // The pseudoconsole is already closed, so a delivery in progress has ended with a broken pipe.
        outbox.Dispose();
        writer.Dispose();
        input.Dispose();

        if (readerStarted)
        {
            readerDone.Wait(TimeSpan.FromSeconds(2));
        }

        output.Dispose();
        Native.CloseHandle(job);
    }

    private void WaitForExit()
    {
        Native.WaitForSingleObject(process, uint.MaxValue);
        exited.TrySetResult(Native.GetExitCodeProcess(process, out var code) ? new ProcessExit(unchecked((int)code), null) : new ProcessExit(null, null));
        Native.CloseHandle(process);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Coord
    {
        public short X;
        public short Y;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int Cb;
        public string? Reserved;
        public string? Desktop;
        public string? Title;
        public int X;
        public int Y;
        public int XSize;
        public int YSize;
        public int XCountChars;
        public int YCountChars;
        public int FillAttribute;
        public int Flags;
        public short ShowWindow;
        public short Reserved2;
        public IntPtr Reserved2Pointer;
        public IntPtr StdInput;
        public IntPtr StdOutput;
        public IntPtr StdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct StartupInfoEx
    {
        public StartupInfo StartupInfo;
        public IntPtr AttributeList;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public IntPtr Process;
        public IntPtr Thread;
        public int ProcessId;
        public int ThreadId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectBasicLimitInformation
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectExtendedLimitInformation
    {
        public JobObjectBasicLimitInformation BasicLimitInformation;
        public IoCounters IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    private static class Native
    {
        public const uint ExtendedStartupInfoPresent = 0x00080000;
        public const uint CreateUnicodeEnvironment = 0x00000400;
        public const uint CreateSuspended = 0x00000004;
        public const int ProcThreadAttributePseudoConsole = 0x00020016;
        public const uint JobObjectLimitKillOnJobClose = 0x00002000;
        public const int JobObjectExtendedLimitInformationClass = 9;

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CreatePipe(out SafeFileHandle readPipe, out SafeFileHandle writePipe, IntPtr attributes, int size);

        [DllImport("kernel32.dll")]
        public static extern int CreatePseudoConsole(Coord size, SafeFileHandle input, SafeFileHandle output, uint flags, out IntPtr console);

        [DllImport("kernel32.dll")]
        public static extern int ResizePseudoConsole(IntPtr console, Coord size);

        [DllImport("kernel32.dll")]
        public static extern void ClosePseudoConsole(IntPtr console);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool InitializeProcThreadAttributeList(IntPtr list, int count, int flags, ref IntPtr size);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool UpdateProcThreadAttribute(IntPtr list, uint flags, IntPtr attribute, IntPtr value, IntPtr size, IntPtr previous, IntPtr returnSize);

        [DllImport("kernel32.dll")]
        public static extern void DeleteProcThreadAttributeList(IntPtr list);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "CreateProcessW")]
        public static extern bool CreateProcess(string application, StringBuilder commandLine, IntPtr processAttributes, IntPtr threadAttributes,
            bool inheritHandles, uint flags, IntPtr environment, string directory, ref StartupInfoEx startup, out ProcessInformation information);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode, EntryPoint = "CreateJobObjectW")]
        public static extern IntPtr CreateJobObject(IntPtr attributes, string? name);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool SetInformationJobObject(IntPtr job, int informationClass, ref JobObjectExtendedLimitInformation information, int length);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool TerminateJobObject(IntPtr job, uint exitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern uint ResumeThread(IntPtr thread);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool TerminateProcess(IntPtr process, uint exitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern uint WaitForSingleObject(IntPtr handle, uint milliseconds);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool GetExitCodeProcess(IntPtr process, out uint exitCode);

        [DllImport("kernel32.dll", SetLastError = true)]
        public static extern bool CloseHandle(IntPtr handle);
    }
}

/// <summary>Joins a program and its arguments into one Windows command line, quoting each argument so that the
/// program's own parser (CommandLineToArgvW rules) gets back exactly the arguments given.</summary>
internal static class CommandLine
{
    /// <summary>Builds the command line.</summary>
    /// <param name="program">The program path.</param>
    /// <param name="arguments">The arguments, one each.</param>
    /// <returns>The quoted command line.</returns>
    public static string Join(string program, IEnumerable<string> arguments) =>
        string.Join(' ', new[] { program }.Concat(arguments).Select(Quote));

    /// <summary>Quotes one argument.</summary>
    /// <param name="argument">The argument.</param>
    /// <returns>The argument as it must appear on the command line.</returns>
    public static string Quote(string argument)
    {
        if (argument.Length > 0 && argument.IndexOfAny(new[] { ' ', '\t', '\n', '\v', '"' }) < 0)
        {
            return argument;
        }

        var quoted = new StringBuilder("\"");
        var backslashes = 0;
        foreach (var character in argument)
        {
            if (character == '\\')
            {
                backslashes++;
                continue;
            }

            quoted.Append('\\', character == '"' ? (backslashes * 2) + 1 : backslashes);
            backslashes = 0;
            quoted.Append(character);
        }

        quoted.Append('\\', backslashes * 2).Append('"');
        return quoted.ToString();
    }
}
