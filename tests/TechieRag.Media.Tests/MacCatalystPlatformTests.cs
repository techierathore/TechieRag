using System.Runtime.InteropServices;
using TechieRag.Media.Engines;
using Xunit;

namespace TechieRag.Media.Tests;

/// <summary>REQ-RAG-202 (TrStudio TR-RAG-012): the engines run in a Mac Catalyst app on Apple silicon, as in a macOS app.</summary>
public sealed class MacCatalystPlatformTests
{
    /// <summary>
    /// Inside a Mac Catalyst app <c>OperatingSystem.IsMacOS()</c> is false and <c>IsMacCatalyst()</c> is true, on the same
    /// Mac and with the same libraries. The platform answer both engines use counts that as Apple silicon, so the talking
    /// shot and the picture are no longer refused there.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-202 MacCatalystOnAppleSiliconRuns")]
    public void MacCatalystOnAppleSiliconRuns()
    {
        Assert.True(NativeRun.IsAppleSilicon(isMacOS: false, isMacCatalyst: true, Architecture.Arm64));
    }

    /// <summary>A macOS app on Apple silicon still runs; an Intel Mac, in either kind of app, and other systems are still refused.</summary>
    [Fact(DisplayName = "REQ-RAG-202 OtherPlatformsAnswerAsBefore")]
    public void OtherPlatformsAnswerAsBefore()
    {
        Assert.True(NativeRun.IsAppleSilicon(isMacOS: true, isMacCatalyst: false, Architecture.Arm64));
        Assert.False(NativeRun.IsAppleSilicon(isMacOS: true, isMacCatalyst: false, Architecture.X64));
        Assert.False(NativeRun.IsAppleSilicon(isMacOS: false, isMacCatalyst: true, Architecture.X64));
        Assert.False(NativeRun.IsAppleSilicon(isMacOS: false, isMacCatalyst: false, Architecture.Arm64));
    }

    /// <summary>The platform both engines name in their description and refusal says that a Mac Catalyst app is included.</summary>
    [Fact(DisplayName = "REQ-RAG-202 PlatformTextNamesMacCatalyst")]
    public void PlatformTextNamesMacCatalyst()
    {
        var picture = MediaGeneratorFactory.CreateForModel("sd-turbo");
        var video = MediaGeneratorFactory.CreateForModel("MiniMax-H3");
        Assert.Contains("Mac Catalyst", picture.Description.Platform, StringComparison.Ordinal);
        Assert.Contains("Mac Catalyst", video.Description.Platform, StringComparison.Ordinal);
    }
}
