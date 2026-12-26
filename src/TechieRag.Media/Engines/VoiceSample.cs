using System.Diagnostics;
using TechieRag.Media.Interop;

namespace TechieRag.Media.Engines;

/// <summary>Measures a voice sample the way the H3 engine reads it: decoded by FFmpeg to 32 kHz.</summary>
internal static class VoiceSample
{
    private const int Rate = 32000;

    /// <summary>Gets a sound file's length in seconds, reading no further than a little past <paramref name="stopAfterSeconds"/>.</summary>
    /// <returns>The length; 0 when FFmpeg reads no sound from the file.</returns>
    internal static double Seconds(string path, double stopAfterSeconds)
    {
        var start = new ProcessStartInfo(NativeEnvironment.FindProgram("H3_FFMPEG", "ffmpeg"))
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        string[] arguments =
        [
            "-v", "error", "-nostdin", "-i", Path.GetFullPath(path), "-vn", "-ac", "1", "-ar", "32000",
            "-t", (stopAfterSeconds + 1).ToString(System.Globalization.CultureInfo.InvariantCulture), "-f", "s16le", "pipe:1",
        ];
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        process.ErrorDataReceived += (_, _) => { };
        process.BeginErrorReadLine();
        var buffer = new byte[65536];
        long bytes = 0;
        int read;
        while ((read = process.StandardOutput.BaseStream.Read(buffer, 0, buffer.Length)) > 0)
        {
            bytes += read;
        }

        process.WaitForExit();
        return process.ExitCode == 0 ? bytes / 2.0 / Rate : 0;
    }
}
