using System.Globalization;
using System.Runtime.InteropServices;

namespace TechieRag.Local;

/// <summary>
/// Reads how much memory the process can still take on this platform (REQ-RAG-060 / BRD-99).
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><description><b>Linux and Android:</b> <c>MemAvailable</c> from <c>/proc/meminfo</c>.</description></item>
/// <item><description><b>Windows:</b> <c>GlobalMemoryStatusEx</c> available physical memory.</description></item>
/// <item><description><b>iOS:</b> <c>os_proc_available_memory()</c>, the amount the app can allocate
/// before the system ends it — the number that matters on a phone. It reports 0 when the process has no
/// limit (the simulator); the runtime's estimate below is used then.</description></item>
/// <item><description><b>Mac Catalyst and macOS:</b> <c>host_statistics64(HOST_VM_INFO64)</c>, the free,
/// speculative and inactive pages times the page size (Sevak TR-RAG-068).</description></item>
/// <item><description><b>Anything else:</b> the memory the .NET runtime reports as available to the process minus
/// what the process already uses; an estimate.</description></item>
/// </list>
/// Returns null when nothing could be read, and the gate then lets the load proceed.
/// <para>Public since REQ-RAG-125 (Sevak TR-RAG-047), so a host can compare it with
/// <see cref="LocalModel.EstimateRequiredMemoryBytes"/> before offering a download; it is the reading the
/// load itself checks.</para>
/// </remarks>
public static class AvailableMemory
{
    private const string SystemLibrary = "/usr/lib/libSystem.dylib";
    private const int HostVmInfo64 = 4;

    // Positions, in 32-bit words, inside vm_statistics64. The kernel fills as many words as it is offered,
    // so a buffer larger than any published revision of the structure is safe.
    private const int FreePagesWord = 0;
    private const int InactivePagesWord = 2;
    private const int VmStatisticsWords = 64;

    /// <summary>Reads the available memory in bytes, or null when it cannot be read.</summary>
    /// <returns>Bytes, or null.</returns>
    public static long? Read()
    {
        try
        {
            if (OperatingSystem.IsLinux() || OperatingSystem.IsAndroid())
            {
                return ReadProcMeminfo();
            }

            if (OperatingSystem.IsWindows())
            {
                return ReadWindows();
            }

            // Catalyst also answers true to IsIOS, so the Mac is asked first.
            if (OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst())
            {
                return FromMacPages(ReadMacPages);
            }

            if (OperatingSystem.IsIOS())
            {
                return FromIosLimit((ulong)OsProcAvailableMemory(), ReadRuntimeEstimate);
            }

            return ReadRuntimeEstimate();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or DllNotFoundException or EntryPointNotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// Interprets <c>os_proc_available_memory()</c>: it returns 0 when the process has no memory limit
    /// (the iOS simulator, seen 2026-09-25 on iOS 26.1), which means "not reported", not "nothing free";
    /// the runtime's estimate is used then.
    /// </summary>
    /// <param name="reported">What <c>os_proc_available_memory()</c> returned.</param>
    /// <param name="fallback">The estimate used when nothing was reported.</param>
    /// <returns>Bytes, or what the fallback returns.</returns>
    internal static long? FromIosLimit(ulong reported, Func<long?> fallback) =>
        reported == 0 ? fallback() : (long)reported;

    /// <summary>
    /// Turns the Mac's page counts into the bytes that can be taken now. The kernel's free count already
    /// holds the speculative pages (<c>vm_stat</c> prints the two apart), so free plus inactive is
    /// vm_stat's free, speculative and inactive.
    /// </summary>
    /// <param name="readPages">Returns the free and inactive page counts and the page size, or null when
    /// the kernel gave nothing.</param>
    /// <returns>Bytes, or null.</returns>
    internal static long? FromMacPages(Func<(uint FreePages, uint InactivePages, ulong PageSize)?> readPages) =>
        readPages() is { } pages
            ? (long)(((ulong)pages.FreePages + pages.InactivePages) * pages.PageSize)
            : null;

    private static (uint FreePages, uint InactivePages, ulong PageSize)? ReadMacPages()
    {
        var host = MachHostSelf();
        var statistics = new int[VmStatisticsWords];
        var count = (uint)statistics.Length;
        if (HostStatistics64(host, HostVmInfo64, statistics, ref count) != 0 || HostPageSize(host, out var pageSize) != 0)
        {
            return null;
        }

        return ((uint)statistics[FreePagesWord], (uint)statistics[InactivePagesWord], pageSize);
    }

    private static long? ReadRuntimeEstimate()
    {
        var info = GC.GetGCMemoryInfo();
        return Math.Max(0, info.TotalAvailableMemoryBytes - Environment.WorkingSet);
    }

    /// <summary>Parses the <c>MemAvailable</c> line of <c>/proc/meminfo</c>.</summary>
    /// <param name="meminfo">The file's text.</param>
    /// <returns>Bytes, or null when the line is missing.</returns>
    internal static long? ParseMemAvailable(string meminfo)
    {
        foreach (var line in meminfo.Split('\n'))
        {
            if (!line.StartsWith("MemAvailable:", StringComparison.Ordinal))
            {
                continue;
            }

            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 2 && long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out var kilobytes)
                ? kilobytes * 1024
                : null;
        }

        return null;
    }

    private static long? ReadProcMeminfo() =>
        File.Exists("/proc/meminfo") ? ParseMemAvailable(File.ReadAllText("/proc/meminfo")) : null;

    private static long? ReadWindows()
    {
        var status = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
        return GlobalMemoryStatusEx(ref status) ? (long)status.AvailablePhysical : null;
    }

    [DllImport("kernel32.dll", EntryPoint = "GlobalMemoryStatusEx", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx buffer);

    [DllImport(SystemLibrary, EntryPoint = "os_proc_available_memory")]
    private static extern nuint OsProcAvailableMemory();

    [DllImport(SystemLibrary, EntryPoint = "mach_host_self")]
    private static extern uint MachHostSelf();

    [DllImport(SystemLibrary, EntryPoint = "host_statistics64")]
    private static extern int HostStatistics64(uint host, int flavor, [Out] int[] statistics, ref uint count);

    [DllImport(SystemLibrary, EntryPoint = "host_page_size")]
    private static extern int HostPageSize(uint host, out nuint pageSize);

    /// <summary>The Win32 <c>MEMORYSTATUSEX</c> structure.</summary>
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length;
        public uint MemoryLoad;
        public ulong TotalPhysical;
        public ulong AvailablePhysical;
        public ulong TotalPageFile;
        public ulong AvailablePageFile;
        public ulong TotalVirtual;
        public ulong AvailableVirtual;
        public ulong AvailableExtendedVirtual;
    }
}
