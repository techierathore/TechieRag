using System.Runtime.InteropServices;

namespace TechieRag.Terminals.Pty;

/// <summary>Who a process is at one moment: enough to tell it from a later process that reuses its pid.</summary>
/// <param name="Pid">The process id.</param>
/// <param name="Parent">The parent's process id.</param>
/// <param name="UserId">The effective user id.</param>
/// <param name="TerminalDevice">The controlling terminal's device number, or -1 for none.</param>
/// <param name="StartSeconds">The start time, seconds part.</param>
/// <param name="StartMicroseconds">The start time, microseconds part.</param>
internal sealed record ProcessIdentity(int Pid, int Parent, uint UserId, int TerminalDevice, ulong StartSeconds, ulong StartMicroseconds);

/// <summary>macOS process facts from libSystem (<c>proc_pidinfo</c>, <c>proc_listpids</c>), for deciding which processes
/// belong to a terminal session (REQ-FN-078).</summary>
internal static unsafe class UnixProcesses
{
    // sys/proc_info.h: PROC_TTY_ONLY 3 (4 is PROC_UID_ONLY), PROC_PPID_ONLY 6, PROC_PIDTBSDINFO 3. struct proc_bsdinfo is
    // 136 bytes: pbi_ppid at 16, pbi_uid at 20, e_tdev at 108, pbi_start_tvsec at 120, pbi_start_tvusec at 128.
    private const uint ProcTtyOnly = 3;
    private const uint ProcUidOnly = 4;
    private const uint ProcParentOnly = 6;
    private const int ProcPidTbsdInfo = 3;
    private const int BsdInfoSize = 136;
    private const int NoDevice = -1;
    private const string System = "/usr/lib/libSystem.B.dylib";

    /// <summary>The user id this app runs as.</summary>
    /// <returns>The effective user id.</returns>
    public static uint CurrentUserId() => GetEffectiveUserId();

    /// <summary>Reads who a process is now.</summary>
    /// <param name="pid">The process id.</param>
    /// <returns>Its identity, or null when no such process can be read.</returns>
    public static ProcessIdentity? Identify(int pid)
    {
        if (pid <= 0)
        {
            return null;
        }

        var info = stackalloc byte[BsdInfoSize];
        if (ProcPidInfo(pid, ProcPidTbsdInfo, 0, info, BsdInfoSize) != BsdInfoSize)
        {
            return null;
        }

        var device = *(uint*)(info + 108);
        return new ProcessIdentity(
            *(int*)(info + 12),
            *(int*)(info + 16),
            *(uint*)(info + 20),
            device == uint.MaxValue ? NoDevice : (int)device,
            *(ulong*)(info + 120),
            *(ulong*)(info + 128));
    }

    /// <summary>Whether the process found earlier is still the one with that pid (same start time).</summary>
    /// <param name="identity">What was found.</param>
    /// <returns>True when it is still there and the same process.</returns>
    public static bool IsStill(ProcessIdentity identity)
    {
        var now = Identify(identity.Pid);
        return now is not null && now.StartSeconds == identity.StartSeconds && now.StartMicroseconds == identity.StartMicroseconds;
    }

    /// <summary>The direct children of a process.</summary>
    /// <param name="pid">The parent.</param>
    /// <returns>Their pids.</returns>
    public static List<int> Children(int pid) => List(ProcParentOnly, (uint)pid);

    /// <summary>The processes whose controlling terminal is the given device.</summary>
    /// <param name="device">The terminal's device number.</param>
    /// <returns>Their pids.</returns>
    public static List<int> OnTerminal(int device) => device < 0 ? new List<int>() : List(ProcTtyOnly, (uint)device);

    /// <summary>The session a process belongs to (<c>getsid</c>). A session id is the pid of the process that made the
    /// session, and macOS gives no new process that pid while the session still has members, so it outlives the
    /// session's first process: the proof that a process left behind is still the session's.</summary>
    /// <param name="pid">The process.</param>
    /// <returns>The session id, or -1.</returns>
    public static int SessionOf(int pid) => pid > 0 ? GetSessionId(pid) : -1;

    /// <summary>This user's processes in the given session.</summary>
    /// <param name="sessionId">The session id.</param>
    /// <returns>Their pids.</returns>
    public static List<int> InSession(int sessionId) =>
        sessionId <= 0 ? new List<int>() : List(ProcUidOnly, CurrentUserId()).Where(pid => GetSessionId(pid) == sessionId).ToList();

    private static List<int> List(uint type, uint typeInfo)
    {
        var buffer = new int[4096];
        fixed (int* pointer = buffer)
        {
            var result = ProcListPids(type, typeInfo, pointer, buffer.Length * sizeof(int));
            if (result <= 0)
            {
                return new List<int>();
            }

            // proc_listpids answers in bytes.
            return buffer.Take(Math.Min(result / sizeof(int), buffer.Length)).Where(pid => pid > 0).ToList();
        }
    }

    [DllImport(System, EntryPoint = "proc_pidinfo", SetLastError = true)]
    private static extern int ProcPidInfo(int pid, int flavor, ulong arg, byte* buffer, int bufferSize);

    [DllImport(System, EntryPoint = "proc_listpids", SetLastError = true)]
    private static extern int ProcListPids(uint type, uint typeInfo, int* buffer, int bufferSize);

    [DllImport(System, EntryPoint = "getsid", SetLastError = true)]
    private static extern int GetSessionId(int pid);

    [DllImport(System, EntryPoint = "geteuid")]
    private static extern uint GetEffectiveUserId();
}
