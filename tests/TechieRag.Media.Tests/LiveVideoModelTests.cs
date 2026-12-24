using System.Runtime.InteropServices;
using TechieRag.Media.Interop;
using Xunit;

namespace TechieRag.Media.Tests;

/// <summary>REQ-RAG-181, REQ-RAG-182: the downloaded H3 folder is accepted by the carried engine, without a model run.</summary>
public sealed class LiveVideoModelTests
{
    /// <summary>The engine's loader reads the 144 GB talking-model folder (headers only) and finds the Ref2VA transformer.</summary>
    [LiveVideoModelFact(DisplayName = "REQ-RAG-182 DownloadedFolderIsAcceptedByTheEngine")]
    public void DownloadedFolderIsAcceptedByTheEngine()
    {
        var error = new byte[1024];
        var code = H3Native.Check(new MediaGenerator().GetModelDirectory(MediaModel.MiniMaxH3Talking), error, error.Length);
        Assert.True(code == 0, H3Native.ReadError(error));
    }
}

/// <summary>Runs only on Apple Silicon macOS with the H3 talking model fully downloaded.</summary>
public sealed class LiveVideoModelFactAttribute : FactAttribute
{
    /// <summary>Sets <see cref="FactAttribute.Skip"/> when the machine or the model is missing.</summary>
    public LiveVideoModelFactAttribute()
    {
        var folder = new MediaGenerator().GetModelDirectory(MediaModel.MiniMaxH3Talking);
        if (!OperatingSystem.IsMacOS() || RuntimeInformation.ProcessArchitecture != Architecture.Arm64)
        {
            Skip = "The H3 engine runs on Apple Silicon macOS only.";
        }
        else if (Count(Path.Combine(folder, "Ref2VA", "transformer")) != 13
            || Count(Path.Combine(folder, "FL2VA", "text_encoder")) != 14
            || Directory.EnumerateFiles(folder, "*.part", SearchOption.AllDirectories).Any())
        {
            Skip = "The H3 talking model is not fully downloaded; run the proof program's download video first.";
        }
    }

    private static int Count(string folder) =>
        Directory.Exists(folder) ? Directory.GetFiles(folder, "*.safetensors").Length : 0;
}
