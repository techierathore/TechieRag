using System.Runtime.InteropServices;
using Xunit;

namespace TechieRag.Media.Tests;

/// <summary>
/// Runs a live picture test only on Apple Silicon macOS with the SD-Turbo files already in the model folder;
/// skips with the reason otherwise, so the suite never downloads 5 GB by itself.
/// </summary>
public sealed class LivePictureFactAttribute : FactAttribute
{
    /// <summary>Sets <see cref="FactAttribute.Skip"/> when the machine or the model is missing.</summary>
    public LivePictureFactAttribute()
    {
        if (!OperatingSystem.IsMacOS() || RuntimeInformation.ProcessArchitecture != Architecture.Arm64)
        {
            Skip = "Live picture test runs on Apple Silicon macOS only.";
        }
        else if (!File.Exists(Path.Combine(new MediaGenerator().GetModelDirectory(MediaModel.SdTurbo), "sd_turbo.safetensors")))
        {
            Skip = "SD-Turbo is not in the model folder; run the proof program's download picture first.";
        }
        else if (!File.Exists(Path.Combine(AppContext.BaseDirectory, "libtechierag_sd.dylib")))
        {
            Skip = "libtechierag_sd.dylib was not built (cmake missing).";
        }
    }
}
