using System.Diagnostics;
using System.Text.Json;
using Xunit;

namespace TechieRag.Local.Tests;

/// <summary>
/// REQ-FN-057, REQ-RAG-195 / BRD-285: which GGUF engine library an app gets when it references the TechieRag.Local project
/// (as <c>samples/TechieRag.Probe</c> does). The project copies its macOS library to every referencing project;
/// <c>buildTransitive/TechieRag.Local.targets</c> must take it away from an iOS or Android app and give a Mac
/// Catalyst app the Catalyst one. Each case runs that targets file with MSBuild on a small fixture whose lists hold
/// what the .NET SDK puts there; nothing is compiled, so it runs on any host.
/// </summary>
/// <remarks>
/// The failure this guards: GitHub run 52748593989 (30 Dec 2026), iOS head, "building for 'iOS-simulator', but
/// linking in dylib (libtechierag_llama.dylib) built for 'macOS'". The Mac Catalyst head linked, but its app held
/// the macOS library.
/// </remarks>
public sealed class AppleEngineSelectionTests : IDisposable
{
    private const string Library = "libtechierag_llama.dylib";

    private readonly string work = Path.Combine(
        Path.GetDirectoryName(RepoFiles.Locate("TechieRag.slnx"))!, "tests", ".artifacts", "apple-engine", Guid.NewGuid().ToString("N")[..12]);

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(work))
        {
            Directory.Delete(work, recursive: true);
        }
    }

    /// <summary>
    /// An app that references the project: iOS (simulator and device) and Android get no engine library in the
    /// bundle or the output folder; Mac Catalyst on Apple silicon gets exactly the Catalyst build in the bundle, and
    /// on Intel none; a plain Mac program and a macOS app keep the macOS one in both places.
    /// </summary>
    /// <param name="framework">The app's target framework.</param>
    /// <param name="runtime">The app's runtime identifier.</param>
    /// <param name="bundled">The build folder the bundled library must come from, or null for none.</param>
    /// <param name="copied">The build folder the library beside the output must come from, or null for none.</param>
    [Theory(DisplayName = "REQ-FN-057 ProjectReferenceGivesTheRightEngine")]
    [InlineData("net10.0-ios", "iossimulator-arm64", null, null)]
    [InlineData("net10.0-ios", "ios-arm64", null, null)]
    [InlineData("net10.0-android", "android-arm64", null, null)]
    [InlineData("net10.0-maccatalyst", "maccatalyst-arm64", "llama-maccatalyst", null)]
    [InlineData("net10.0-maccatalyst", "maccatalyst-x64", null, null)]
    [InlineData("net10.0-macos", "osx-arm64", "llama", "llama")]
    [InlineData("net10.0", "osx-arm64", "llama", "llama")]
    public void ProjectReferenceGivesTheRightEngine(string framework, string runtime, string? bundled, string? copied)
    {
        var (bundle, output) = Evaluate(framework, runtime, isPackage: false);

        Assert.Equal(Expected(bundled), bundle);
        Assert.Equal(Expected(copied), output);
    }

    /// <summary>
    /// The library a Mac Catalyst app gets from the NuGet package (<c>runtimes/maccatalyst-arm64/native</c>) is
    /// left as it is: once, and not replaced.
    /// </summary>
    [Fact(DisplayName = "REQ-FN-057 PackagedCatalystEngineIsKept")]
    public void PackagedCatalystEngineIsKept()
    {
        var (bundle, _) = Evaluate("net10.0-maccatalyst", "maccatalyst-arm64", isPackage: true);

        Assert.Equal(Expected("runtimes/maccatalyst-arm64/native"), bundle);
    }

    private static string[] Expected(string? folder) => folder is null ? [] : [$"{folder}/{Library}"];

    /// <summary>Runs the targets file on a fixture and reads back the engine libraries left in both lists.</summary>
    private (string[] Bundle, string[] Output) Evaluate(string framework, string runtime, bool isPackage)
    {
        var native = Path.Combine(work, "native");
        foreach (var folder in new[] { "llama", "llama-maccatalyst", "runtimes/maccatalyst-arm64/native" })
        {
            Directory.CreateDirectory(Path.Combine(native, folder));
            File.WriteAllText(Path.Combine(native, folder, Library), folder);
        }

        // What the .NET SDK hands an app: a referenced project's file with a path and a target path only, a
        // package's file with the package's name.
        var item = isPackage
            ? $"""<ResolvedFileToPublish Include="{native}/runtimes/maccatalyst-arm64/native/{Library}" RelativePath="{Library}" NuGetPackageId="TechieRag.Local" />"""
            : $"""
               <ResolvedFileToPublish Include="{native}/llama/{Library}" RelativePath="{Library}" CopyToPublishDirectory="PreserveNewest" />
               <_SourceItemsToCopyToOutputDirectory Include="{native}/llama/{Library}" TargetPath="{Library}" />
               """;
        File.WriteAllText(Path.Combine(work, "fixture.proj"), $"""
            <Project>
              <PropertyGroup>
                <TargetFramework>{framework}</TargetFramework>
                <RuntimeIdentifier>{runtime}</RuntimeIdentifier>
                <OutputType>Exe</OutputType>
              </PropertyGroup>
              <Import Project="{RepoFiles.Locate("src/TechieRag.Local/buildTransitive/TechieRag.Local.targets")}" />
              <Target Name="GetCopyToOutputDirectoryItems" />
              <Target Name="ComputeResolvedFilesToPublishList">
                <ItemGroup>
                  {item}
                </ItemGroup>
              </Target>
              <Target Name="Check" DependsOnTargets="ComputeResolvedFilesToPublishList;GetCopyToOutputDirectoryItems" />
            </Project>
            """);

        var items = JsonDocument.Parse(RunMsBuild()).RootElement.GetProperty("Items");
        return (Libraries(items, "ResolvedFileToPublish", native), Libraries(items, "_SourceItemsToCopyToOutputDirectory", native));
    }

    private static string[] Libraries(JsonElement items, string name, string native) =>
        items.TryGetProperty(name, out var list)
            ? list.EnumerateArray()
                .Select(item => Path.GetRelativePath(native, Path.GetFullPath(item.GetProperty("Identity").GetString()!)).Replace('\\', '/'))
                .Where(path => path.EndsWith("/" + Library, StringComparison.Ordinal))
                .ToArray()
            : [];

    private string RunMsBuild()
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = work,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        foreach (var argument in new[] { "msbuild", "fixture.proj", "-nologo", "-nodeReuse:false", "-t:Check", "-getItem:ResolvedFileToPublish", "-getItem:_SourceItemsToCopyToOutputDirectory" })
        {
            start.ArgumentList.Add(argument);
        }

        // The test host runs under dotnet test, whose MSBuild variables would steer the child build.
        foreach (var key in start.Environment.Keys.Where(key => key.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase)).ToList())
        {
            start.Environment.Remove(key);
        }

        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromSeconds(120)))
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("dotnet msbuild did not finish within 120 s.");
        }

        Assert.True(process.ExitCode == 0, output.Result + error.Result);
        return output.Result;
    }
}
