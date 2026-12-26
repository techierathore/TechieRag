using System.Diagnostics;
using System.Runtime.InteropServices;
using Xunit;

namespace TechieRag.Tests.Unit;

/// <summary>
/// The cmake that builds TechieRag.Media's picture library is chosen in one order (REQ-RAG-182, owner's UAT fault of
/// 26 Dec 2026): TechieRagCmake from this machine's settings file first, then the CI value TECHIERAG_CMAKE, then cmake on
/// PATH. Each case evaluates the real project file with <c>dotnet msbuild -getProperty</c> (nothing is built) and points
/// TechieRagMediaLocalSettings at a harness file under tests/.artifacts, so the machine's own settings never count.
/// </summary>
public class MediaCmakeSettingsTests
{
    private const string CiCmake = "/ci/cmake";

    /// <summary>
    /// A settings file naming a cmake and TECHIERAG_CMAKE both present: the settings file wins. Before the repair the
    /// CI value won (tests/.artifacts/repair-1226/fault4-before.txt printed /ci/cmake).
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-182 LocalSettingsWinOverCiValue")]
    public void LocalSettingsWinOverCiValue()
    {
        var folder = HarnessFolder();
        var settings = Path.Combine(folder, "TechieRag.Media.local.props");
        File.WriteAllText(settings, """
            <Project>
              <PropertyGroup>
                <TechieRagCmake>$(MSBuildThisFileDirectory)bin/cmake</TechieRagCmake>
              </PropertyGroup>
            </Project>
            """);

        var mediaCmake = EvaluateMediaCmake(settings, CiCmake);

        Assert.Equal(Path.Combine(folder, "bin", "cmake"), mediaCmake);
    }

    /// <summary>No settings file and TECHIERAG_CMAKE set (a CI runner): the CI value is used.</summary>
    [Fact(DisplayName = "REQ-RAG-182 CiValueUsedWithoutLocalSettings")]
    public void CiValueUsedWithoutLocalSettings()
    {
        var missing = Path.Combine(HarnessFolder(), "absent.local.props");

        var mediaCmake = EvaluateMediaCmake(missing, CiCmake);

        Assert.Equal(CiCmake, mediaCmake);
    }

    /// <summary>Neither a settings file nor TECHIERAG_CMAKE: plain <c>cmake</c>, looked up on PATH.</summary>
    [Fact(DisplayName = "REQ-RAG-182 PathCmakeUsedWhenNothingNamed")]
    public void PathCmakeUsedWhenNothingNamed()
    {
        var missing = Path.Combine(HarnessFolder(), "absent.local.props");

        var mediaCmake = EvaluateMediaCmake(missing, ciCmake: null);

        Assert.Equal("cmake", mediaCmake);
    }

    private static string HarnessFolder()
    {
        var folder = Path.Combine(RepoRoot(), "tests", ".artifacts", "media-cmake-settings", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>Evaluates MediaCmake of TechieRag.Media.csproj in a child dotnet process.</summary>
    /// <param name="settingsFile">The settings file the project is told to import (it may not exist).</param>
    /// <param name="ciCmake">TECHIERAG_CMAKE for the child process only, or null to leave it unset there.</param>
    /// <returns>The evaluated value, trimmed.</returns>
    private static string EvaluateMediaCmake(string settingsFile, string? ciCmake)
    {
        var root = RepoRoot();
        var project = Path.Combine(root, "src", "TechieRag.Media", "TechieRag.Media.csproj");
        var artifacts = Path.Combine(root, "tests", ".artifacts", "media-cmake-settings", "eval");
        var start = new ProcessStartInfo(DotnetHost())
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = root
        };
        foreach (var argument in new[]
        {
            "msbuild", project, "-nologo", "-nodeReuse:false", "-getProperty:MediaCmake",
            "-p:TechieRagMediaLocalSettings=" + settingsFile, "-p:ArtifactsPath=" + artifacts
        })
        {
            start.ArgumentList.Add(argument);
        }

        // The test host inherits MSBuild's own variables from the run that launched it; the child evaluates afresh.
        foreach (var variable in new[] { "MSBuildExtensionsPath", "MSBUILD_EXE_PATH", "MSBuildSDKsPath", "MSBuildLoadMicrosoftTargetsReadOnly", "TechieRagCmake" })
        {
            start.Environment.Remove(variable);
        }

        if (ciCmake is null)
        {
            start.Environment.Remove("TECHIERAG_CMAKE");
        }
        else
        {
            start.Environment["TECHIERAG_CMAKE"] = ciCmake;
        }

        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        start.Environment["DOTNET_NOLOGO"] = "1";

        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromMinutes(2)))
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail("dotnet msbuild -getProperty:MediaCmake timed out after 2 minutes.");
        }

        Assert.True(process.ExitCode == 0, $"dotnet msbuild exited {process.ExitCode}: {stdout.Result}{stderr.Result}");
        return stdout.Result.Trim();
    }

    /// <summary>Finds the dotnet host that runs this test, from the runtime's own folder.</summary>
    /// <returns>Its full path, or <c>dotnet</c> from the PATH when it is not where the runtime sits.</returns>
    private static string DotnetHost()
    {
        var root = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));
        var host = Path.Combine(root, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
        return File.Exists(host) ? host : "dotnet";
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "TechieRag.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName
            ?? throw new InvalidOperationException("Repository root (TechieRag.slnx) not found above the test output.");
    }
}
