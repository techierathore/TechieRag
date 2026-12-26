using System.Runtime.InteropServices;

namespace TechieRag.Media.Interop;

/// <summary>
/// Sets the variables the H3 engine reads with <c>getenv</c>. .NET on macOS and Linux keeps
/// <see cref="Environment.SetEnvironmentVariable(string, string)"/> to itself, so native code needs <c>setenv</c>.
/// </summary>
internal static class NativeEnvironment
{
    private static readonly string[] FfmpegFolders = ["/opt/homebrew/bin", "/usr/local/bin", "/usr/bin"];

    /// <summary>
    /// Points the engine at its shader source beside the library, and at FFmpeg and FFprobe when the host has
    /// not named them and they are not where a plain <c>PATH</c> finds them.
    /// </summary>
    /// <exception cref="MediaGenerationException">The shader source is missing or FFmpeg is not installed.</exception>
    internal static void PrepareH3()
    {
        var shader = Path.Combine(AppContext.BaseDirectory, "h3_shaders.metal");
        if (!File.Exists(shader))
        {
            throw new MediaGenerationException($"The H3 shader source is missing: {shader}. Build TechieRag.Media on a Mac.");
        }

        Set("H3_SHADER_PATH", shader);
        foreach (var (variable, program) in new[] { ("H3_FFMPEG", "ffmpeg"), ("H3_FFPROBE", "ffprobe") })
        {
            Set(variable, FindProgram(variable, program));
        }
    }

    /// <summary>Gets FFmpeg or FFprobe: the one a variable names, else the one in the usual folders.</summary>
    /// <param name="variable">The variable that names it.</param>
    /// <param name="program">The program's file name.</param>
    /// <returns>The path.</returns>
    /// <exception cref="MediaGenerationException">It is not installed.</exception>
    internal static string FindProgram(string variable, string program)
    {
        var named = Environment.GetEnvironmentVariable(variable);
        if (!string.IsNullOrEmpty(named))
        {
            return named;
        }

        return FfmpegFolders.Select(f => Path.Combine(f, program)).FirstOrDefault(File.Exists)
            ?? throw new MediaGenerationException($"{program} was not found; the H3 engine reads voices and writes the MP4 through it. Install FFmpeg or set {variable}.");
    }

    private static void Set(string name, string value)
    {
        Environment.SetEnvironmentVariable(name, value);
        if (!OperatingSystem.IsWindows())
        {
            _ = SetEnv(name, value, 1);
        }
    }

    [DllImport("libc", EntryPoint = "setenv")]
    private static extern int SetEnv([MarshalAs(UnmanagedType.LPUTF8Str)] string name, [MarshalAs(UnmanagedType.LPUTF8Str)] string value, int overwrite);
}
