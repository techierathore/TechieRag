using Xunit;

namespace TechieRag.Local.Tests;

/// <summary>
/// The Mac's free-memory reading behind the check before a model loads (REQ-RAG-060 / BRD-99,
/// Sevak TR-RAG-068).
/// </summary>
public sealed class MacAvailableMemoryTests
{
    /// <summary>
    /// With a fake reader reporting Sevak's Mac (about 5 GB free on 36 GB, 16 KB pages), the reading is
    /// free plus inactive pages times the page size, not the machine's whole memory.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-060 MacReadingIsFreePlusInactivePages")]
    public void MacReadingIsFreePlusInactivePages() =>
        Assert.Equal(300_000L * 16_384, AvailableMemory.FromMacPages(() => (100_000, 200_000, 16_384)));

    /// <summary>A kernel that gives nothing means unknown, so the load is not judged on a made-up figure.</summary>
    [Fact(DisplayName = "REQ-RAG-060 MacUnreadableIsUnknown")]
    public void MacUnreadableIsUnknown() => Assert.Null(AvailableMemory.FromMacPages(() => null));

    /// <summary>A model that needs more than the Mac's free pages is refused, naming the shortfall.</summary>
    [Fact(DisplayName = "REQ-RAG-060 MacShortfallRefusesTheLoad")]
    public void MacShortfallRefusesTheLoad()
    {
        var gate = new MemoryGate(() => AvailableMemory.FromMacPages(() => (100_000, 200_000, 16_384)));

        var error = Assert.Throws<LocalModelMemoryException>(() => gate.Ensure("phi-3-mini-4k-instruct", 6_000_000_000));

        Assert.Equal(6_000_000_000 - (300_000L * 16_384), error.ShortfallBytes);
    }

    /// <summary>
    /// On a real Mac the reading is positive and below the machine's memory, which the kernel, its wired
    /// pages and the running programs always hold part of.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-060 MacReadingIsBelowTotalMemory")]
    public void MacReadingIsBelowTotalMemory()
    {
        if (!OperatingSystem.IsMacOS()) return;

        var reading = AvailableMemory.Read();

        Assert.InRange(reading!.Value, 1, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes - 1);
    }
}
