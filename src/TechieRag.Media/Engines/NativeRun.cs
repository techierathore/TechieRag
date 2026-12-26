using System.Diagnostics;
using System.Runtime.InteropServices;
using TechieRag.Media.Interop;

namespace TechieRag.Media.Engines;

/// <summary>What both built-in generators share: the platform answer and one native run at a time.</summary>
internal static class NativeRun
{
    /// <summary>The platform both engines are packaged for.</summary>
    internal const string Platform = "macOS on Apple Silicon (Metal)";

    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

    /// <summary>Gets whether this is macOS on Apple Silicon.</summary>
    internal static bool IsAppleSilicon() =>
        OperatingSystem.IsMacOS() && RuntimeInformation.ProcessArchitecture == Architecture.Arm64;

    /// <summary>Makes the output's folder and gives its full path.</summary>
    internal static string PrepareOutput(string outputPath)
    {
        var output = Path.GetFullPath(outputPath);
        Directory.CreateDirectory(Path.GetDirectoryName(output)!);
        return output;
    }

    /// <summary>Runs one native generation on its own thread, after any other, reporting progress.</summary>
    internal static async Task<MediaResult> RunAsync(
        Func<NativeProgress, (int Code, string Error)> run,
        string output,
        string what,
        IProgress<MediaProgress>? progress,
        CancellationToken cancellationToken)
    {
        await OneAtATime.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            NativeProgress callback = (phase, completed, total) =>
            {
                progress?.Report(new MediaProgress(Marshal.PtrToStringUTF8(phase) ?? string.Empty, completed, total));
                return cancellationToken.IsCancellationRequested ? 1 : 0;
            };
            var watch = Stopwatch.StartNew();
            (int Code, string Error) result;
            try
            {
                result = await Task.Factory.StartNew(() => run(callback), cancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default)
                    .ConfigureAwait(false);
            }
            catch (DllNotFoundException exception)
            {
                throw new MediaGenerationException($"The native {what} library is not built for this platform: {exception.Message}", exception);
            }
            finally
            {
                GC.KeepAlive(callback);
            }

            watch.Stop();
            cancellationToken.ThrowIfCancellationRequested();
            if (result.Code != 0 || !File.Exists(output))
            {
                throw new MediaGenerationException($"The {what} engine failed ({result.Code}): {result.Error}");
            }

            return new MediaResult(output, watch.Elapsed);
        }
        finally
        {
            OneAtATime.Release();
        }
    }
}
