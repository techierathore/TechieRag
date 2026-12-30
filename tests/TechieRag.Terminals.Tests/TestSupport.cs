using System.Diagnostics;
using Xunit;

namespace TechieRag.Terminals.Tests;

/// <summary>A test that starts real pseudoterminals: macOS only. Windows ConPTY is checked on the laptop.</summary>
public sealed class MacTerminalFactAttribute : FactAttribute
{
    /// <summary>Skips the test away from macOS.</summary>
    public MacTerminalFactAttribute()
    {
        if (!OperatingSystem.IsMacOS())
        {
            Skip = "Real pseudoterminal tests run on macOS; Windows ConPTY is checked on the Windows laptop (REQ-FN-075).";
        }
    }
}

/// <summary>The deterministic interactive test program and helpers shared by the tests.</summary>
internal static class TestProgram
{
    /// <summary>The script beside the test assembly.</summary>
    public static string Script { get; } = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "terminal-test-program.sh"));

    /// <summary>A launch of the test program in one mode.</summary>
    public static TerminalLaunch Launch(string mode, params string[] extra) => new()
    {
        Name = "test " + mode,
        Program = "/bin/bash",
        Arguments = new[] { Script, mode }.Concat(extra).ToList(),
        WorkingDirectory = Path.GetTempPath(),
        Columns = 80,
        Rows = 24,
    };

    /// <summary>Whether a process is alive.</summary>
    public static bool IsAlive(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Waits until a condition holds, or fails.</summary>
    public static async Task EventuallyAsync(Func<bool> condition, string what, int seconds = 10)
    {
        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(50);
        }

        Assert.Fail("Timed out waiting for: " + what);
    }
}

/// <summary>A fake approval screen: records every request and answers with a function.</summary>
internal sealed class RecordingAuthorizer : ITerminalAuthorizer
{
    private readonly Func<TerminalRequest, CancellationToken, ValueTask<TerminalDecision>> decide;

    public RecordingAuthorizer(Func<TerminalRequest, CancellationToken, ValueTask<TerminalDecision>>? decide = null)
    {
        this.decide = decide ?? ((_, _) => ValueTask.FromResult(TerminalDecision.Approve()));
    }

    public List<TerminalRequest> Requests { get; } = new();

    public ValueTask<TerminalDecision> AuthorizeAsync(TerminalRequest request, CancellationToken cancellationToken)
    {
        lock (Requests)
        {
            Requests.Add(request);
        }

        return decide(request, cancellationToken);
    }
}
