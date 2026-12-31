using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace TechieRag.Local.Runtime;

/// <summary>
/// The flat entry points of <c>libtechierag_llama</c>, TechieRag.Local's GGUF engine (llama.cpp built from the pinned
/// archive in <c>native/llama/CMakeLists.txt</c>; REQ-RAG-058 / BRD-97). Every handle is an opaque pointer owned by
/// the native side; every call that can fail returns a negative number and writes its reason into a byte buffer.
/// </summary>
internal static class LlamaNative
{
    /// <summary>The library's name, as the loader probes it (<c>libtechierag_llama.dylib</c>, <c>techierag_llama.dll</c>).</summary>
    internal const string Library = "techierag_llama";

    /// <summary>The entry-point version this binding speaks; a library with another number is refused.</summary>
    internal const int AbiVersion = 2;

    /// <summary>Generation result: a token was produced.</summary>
    internal const int Token = 0;

    /// <summary>Generation result: the context is full.</summary>
    internal const int ContextFull = 1;

    /// <summary>Generation result: cancelled.</summary>
    internal const int Cancelled = 2;

    /// <summary>Generation result: the model's end token.</summary>
    internal const int EndOfText = 3;

    private static readonly Lazy<string?> LoadError = new(TryLoad);

    /// <summary>Gets why the library cannot be used, or null when it loaded and speaks this binding's version.</summary>
    internal static string? UnavailableReason => LoadError.Value;

    [DllImport(Library, EntryPoint = "trl_abi_version", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int AbiVersionOf();

    [DllImport(Library, EntryPoint = "trl_init", CallingConvention = CallingConvention.Cdecl)]
    internal static extern void Init(int quiet);

    [DllImport(Library, EntryPoint = "trl_gpu_offload_supported", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int GpuOffloadSupported();

    [DllImport(Library, EntryPoint = "trl_system_info", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int SystemInfo(byte[] buffer, int length);

    [DllImport(Library, EntryPoint = "trl_model_load", CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr ModelLoad([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int gpuLayers, int vocabOnly, byte[] error, int errorLength);

    [DllImport(Library, EntryPoint = "trl_model_free", CallingConvention = CallingConvention.Cdecl)]
    internal static extern void ModelFree(IntPtr model);

    [DllImport(Library, EntryPoint = "trl_model_shape", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int ModelShape(IntPtr model, out int contextTrain, out int layers, out int embedding, out int heads, out int kvHeads);

    [DllImport(Library, EntryPoint = "trl_tokenize", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int Tokenize(IntPtr model, byte[] text, int textLength, int[]? tokens, int maxTokens, int addSpecial, int parseSpecial);

    [DllImport(Library, EntryPoint = "trl_chat_template", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int ChatTemplate(IntPtr model, IntPtr[] roles, IntPtr[] contents, int count, byte[]? buffer, int length);

    [DllImport(Library, EntryPoint = "trl_session_new", CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr SessionNew(IntPtr model, int contextSize, int threads, byte[] error, int errorLength);

    [DllImport(Library, EntryPoint = "trl_session_free", CallingConvention = CallingConvention.Cdecl)]
    internal static extern void SessionFree(IntPtr session);

    [DllImport(Library, EntryPoint = "trl_lora_load", CallingConvention = CallingConvention.Cdecl)]
    internal static extern IntPtr LoraLoad(IntPtr model, [MarshalAs(UnmanagedType.LPUTF8Str)] string path, byte[] error, int errorLength);

    [DllImport(Library, EntryPoint = "trl_lora_apply", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int LoraApply(IntPtr session, IntPtr adapter, float scale);

    [DllImport(Library, EntryPoint = "trl_cancel", CallingConvention = CallingConvention.Cdecl)]
    internal static extern void Cancel(IntPtr session);

    [DllImport(Library, EntryPoint = "trl_generate_begin", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int GenerateBegin(
        IntPtr session,
        int[] tokens,
        int count,
        float temperature,
        float topP,
        int topK,
        long seed,
        float frequencyPenalty,
        float presencePenalty,
        [MarshalAs(UnmanagedType.LPUTF8Str)] string? grammar,
        byte[] error,
        int errorLength);

    [DllImport(Library, EntryPoint = "trl_generate_next", CallingConvention = CallingConvention.Cdecl)]
    internal static extern int GenerateNext(IntPtr session, byte[] piece, int pieceCapacity, out int pieceLength);

    /// <summary>Reads the UTF-8 text a native call wrote into a buffer, up to its terminating zero.</summary>
    /// <param name="buffer">The buffer.</param>
    /// <returns>The text.</returns>
    internal static string ReadText(byte[] buffer)
    {
        var end = Array.IndexOf(buffer, (byte)0);
        return Encoding.UTF8.GetString(buffer, 0, end < 0 ? buffer.Length : end);
    }

    /// <summary>Gets the back ends and processor features llama.cpp reports, for logs and the proof record.</summary>
    /// <returns>The line, or the reason the library is unavailable.</returns>
    internal static string DescribeSystem()
    {
        if (UnavailableReason is { } reason)
        {
            return reason;
        }

        var buffer = new byte[4096];
        SystemInfo(buffer, buffer.Length);
        return ReadText(buffer);
    }

    private static string? TryLoad()
    {
        try
        {
            NativeLibrary.SetDllImportResolver(typeof(LlamaNative).Assembly, Resolve);
        }
        catch (InvalidOperationException)
        {
            // A resolver is already set for this assembly (a host or a test set one); the default probing applies.
        }

        try
        {
            var version = AbiVersionOf();
            if (version != AbiVersion)
            {
                return $"libtechierag_llama speaks entry-point version {version}; this TechieRag.Local needs {AbiVersion}.";
            }

            Init(quiet: 1);
            return null;
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException)
        {
            return "The GGUF engine of TechieRag.Local (libtechierag_llama) is not in this package for this platform, or could not be loaded: "
                + exception.Message;
        }
    }

    private static IntPtr Resolve(string name, Assembly assembly, DllImportSearchPath? searchPath)
    {
        if (!string.Equals(name, Library, StringComparison.Ordinal))
        {
            return IntPtr.Zero;
        }

        // A program that references the package gets the library from runtimes/<rid>/native through its deps file; one that
        // references the project, or a bundle that flattens files, has it beside the program. Both are tried before the default.
        var fileName = OperatingSystem.IsWindows() ? Library + ".dll" : OperatingSystem.IsMacOS() || OperatingSystem.IsMacCatalyst() ? "lib" + Library + ".dylib" : "lib" + Library + ".so";
        var rid = RuntimeInformation.RuntimeIdentifier;
        foreach (var candidate in new[]
                 {
                     Path.Combine(AppContext.BaseDirectory, fileName),
                     Path.Combine(AppContext.BaseDirectory, "runtimes", rid, "native", fileName),
                     Path.Combine(Path.GetDirectoryName(assembly.Location) ?? AppContext.BaseDirectory, fileName)
                 })
        {
            if (File.Exists(candidate) && NativeLibrary.TryLoad(candidate, out var handle))
            {
                return handle;
            }
        }

        return NativeLibrary.TryLoad(name, assembly, searchPath, out var fallback) ? fallback : IntPtr.Zero;
    }
}
