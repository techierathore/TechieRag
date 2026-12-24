using System.Runtime.InteropServices;

namespace TechieRag.Media.Interop;

/// <summary>
/// The flat entry point of the carried stable-diffusion.cpp (<c>native/sd/techierag_sd.cpp</c>, built into
/// <c>libtechierag_sd.dylib</c>).
/// </summary>
internal static class SdNative
{
    private const string Library = "techierag_sd";

    /// <summary>Loads the model file, makes one picture and writes it as PNG.</summary>
    /// <returns>0 on success; otherwise the error buffer holds the engine's message.</returns>
    [DllImport(Library, EntryPoint = "trsd_txt2img", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int TextToImage(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string modelPath,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string prompt,
        int width,
        int height,
        int steps,
        float guidanceScale,
        long seed,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string outputPath,
        NativeProgress progress,
        byte[] error,
        int errorSize);
}
