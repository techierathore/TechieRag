using System.Runtime.InteropServices;
using Xunit;

namespace TechieRag.Media.Tests;

/// <summary>REQ-RAG-182: the package's own build makes both native engines and puts them beside the app.</summary>
public sealed class NativeLibraryTests
{
    /// <summary>
    /// After a build on Apple Silicon macOS, the picture library and the video library (with its Metal shaders) sit in
    /// the referencing project's output folder, each a real Mach-O library for arm64.
    /// </summary>
    [MacArm64Fact(DisplayName = "REQ-RAG-182 BothNativeLibrariesSitBesideTheApp")]
    public void BothNativeLibrariesSitBesideTheApp()
    {
        foreach (var name in new[] { "libtechierag_sd.dylib", "libtechierag_h3.dylib" })
        {
            var path = Path.Combine(AppContext.BaseDirectory, name);
            Assert.True(File.Exists(path), $"{name} is not beside the app");
            var header = File.ReadAllBytes(path).AsSpan(0, 8).ToArray();
            Assert.Equal(new byte[] { 0xCF, 0xFA, 0xED, 0xFE, 0x0C, 0x00, 0x00, 0x01 }, header);
        }

        Assert.True(File.Exists(Path.Combine(AppContext.BaseDirectory, "h3_shaders.metal")));
    }
}

/// <summary>Runs only on Apple Silicon macOS, where the engines are built; skips with the reason elsewhere.</summary>
public sealed class MacArm64FactAttribute : FactAttribute
{
    /// <summary>Sets <see cref="FactAttribute.Skip"/> on any other machine.</summary>
    public MacArm64FactAttribute()
    {
        if (!OperatingSystem.IsMacOS() || RuntimeInformation.ProcessArchitecture != Architecture.Arm64)
        {
            Skip = "The engines are built on Apple Silicon macOS only.";
        }
    }
}
