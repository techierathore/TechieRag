using System.Runtime.InteropServices;

namespace TechieRag.Media.Interop;

/// <summary>The progress callback both native engines call; a nonzero return asks the engine to stop.</summary>
/// <param name="phase">The engine's stage name (UTF-8).</param>
/// <param name="completed">Steps done.</param>
/// <param name="total">Steps in the stage.</param>
/// <returns>0 to go on, 1 to cancel.</returns>
[UnmanagedFunctionPointer(CallingConvention.Cdecl)]
internal delegate int NativeProgress(IntPtr phase, int completed, int total);
