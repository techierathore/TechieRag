using System.Runtime.InteropServices;
using System.Text;

namespace TechieRag.Media.Interop;

/// <summary>
/// The flat entry point of the carried H3 engine (<c>native/h3/techierag_h3.c</c>, built into
/// <c>libtechierag_h3.dylib</c>).
/// </summary>
internal static class H3Native
{
    private const string Library = "techierag_h3";

    /// <summary>Loads the model folder, generates one clip, writes the MP4 and frees everything.</summary>
    /// <returns>0 on success; otherwise the error buffer holds the engine's message.</returns>
    [DllImport(Library, EntryPoint = "trh3_generate", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int Generate(
        [MarshalAs(UnmanagedType.LPUTF8Str)] string modelDirectory,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string prompt,
        int width,
        int height,
        int frames,
        int steps,
        ulong seed,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string outputPath,
        IntPtr[] images,
        int imageCount,
        IntPtr[] audios,
        int audioCount,
        int lowMemory,
        NativeProgress progress,
        byte[] error,
        int errorSize);

    /// <summary>Checks a model folder's layout, safetensors headers and the Metal device without mapping weights.</summary>
    /// <returns>0 when the folder can make a talking clip; otherwise the error buffer says why.</returns>
    [DllImport(Library, EntryPoint = "trh3_check", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int Check([MarshalAs(UnmanagedType.LPUTF8Str)] string modelDirectory, byte[] error, int errorSize);

    /// <summary>Reads a NUL-terminated UTF-8 buffer.</summary>
    /// <param name="buffer">The buffer.</param>
    /// <returns>The text before the first NUL.</returns>
    internal static string ReadError(byte[] buffer)
    {
        var end = Array.IndexOf(buffer, (byte)0);
        return Encoding.UTF8.GetString(buffer, 0, end < 0 ? buffer.Length : end);
    }
}
