using System.Diagnostics;
using System.Runtime.InteropServices;
using TechieRag.Media.Interop;

namespace TechieRag.Media.Engines;

/// <summary>What both built-in generators share: the platform answer and one native run at a time.</summary>
internal static class NativeRun
{
    /// <summary>The platform both engines are packaged for.</summary>
    internal const string Platform = "macOS on Apple Silicon (Metal), in a macOS app or a Mac Catalyst app";

    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

    /// <summary>Gets whether this is macOS on Apple Silicon, in a macOS app or a Mac Catalyst app.</summary>
    internal static bool IsAppleSilicon() =>
        IsAppleSilicon(OperatingSystem.IsMacOS(), OperatingSystem.IsMacCatalyst(), RuntimeInformation.ProcessArchitecture);

    /// <summary>
    /// Gets whether a platform reading is macOS on Apple Silicon. REQ-RAG-202 (TrStudio TR-RAG-012): inside a Mac Catalyst
    /// app <see cref="OperatingSystem.IsMacOS"/> is false although the Mac, Metal and the engines' libraries are the same,
    /// so a Mac Catalyst app counts too.
    /// </summary>
    /// <param name="isMacOS">Whether the process is a macOS app.</param>
    /// <param name="isMacCatalyst">Whether the process is a Mac Catalyst app.</param>
    /// <param name="architecture">The process architecture.</param>
    /// <returns><see langword="true"/> when both engines can run.</returns>
    internal static bool IsAppleSilicon(bool isMacOS, bool isMacCatalyst, Architecture architecture) =>
        (isMacOS || isMacCatalyst) && architecture == Architecture.Arm64;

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
