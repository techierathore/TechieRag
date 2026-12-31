using System.Diagnostics;
using System.IO.Compression;
using Xunit;

namespace TechieRag.Local.Tests;

/// <summary>
/// REQ-RAG-058 / BRD-97: the pack-time check both publishing workflows run after packing
/// (.github/workflows/scripts/check-package-assembly-versions.cs) refuses a TechieRag.Local package that lacks the
/// GGUF engine for macOS or Mac Catalyst. The script itself is compiled into a throwaway project under
/// tests/.artifacts/package-check/ and run on packages that hold this build's TechieRag.Local.dll, with both
/// libraries, with one, and with none.
/// </summary>
public sealed class PackageCheckTests : IDisposable
{
    private const string MacLibrary = "runtimes/osx-arm64/native/libtechierag_llama.dylib";
    private const string CatalystLibrary = "runtimes/maccatalyst-arm64/native/libtechierag_llama.dylib";

    private readonly string root = Path.GetDirectoryName(RepoFiles.Locate("TechieRag.slnx"))!;
    private readonly string work;
    private readonly string version;

    /// <summary>Makes this test's folder and reads this build's TechieRag.Local version.</summary>
    public PackageCheckTests()
    {
        work = Path.Combine(root, "tests", ".artifacts", "package-check", Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(work);
        var assembly = typeof(LocalModel).Assembly.GetName().Version!;
        version = $"{assembly.Major}.{assembly.Minor}.{assembly.Build}";
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (Directory.Exists(work))
        {
            Directory.Delete(work, recursive: true);
        }
    }

    /// <summary>
    /// A TechieRag.Local package with both libraries passes; one without the Mac Catalyst library, or without either,
    /// fails with exit code 1 and names each missing library, so the workflow stops before anything is pushed.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-058 PackageCheckRefusesLocalWithoutEngine")]
    public void PackageCheckRefusesLocalWithoutEngine()
    {
        var checker = BuildChecker();

        var both = Check(checker, Package("both", MacLibrary, CatalystLibrary));
        var macOnly = Check(checker, Package("mac-only", MacLibrary));
        var none = Check(checker, Package("none"));

        Assert.True(both.ExitCode == 0, both.Output);
        Assert.Contains("PASS", both.Output, StringComparison.Ordinal);
        Assert.True(macOnly.ExitCode == 1, macOnly.Output);
        Assert.Contains($"::error::TechieRag.Local.{version}.nupkg: {CatalystLibrary} is missing", macOnly.Output, StringComparison.Ordinal);
        Assert.DoesNotContain($"{MacLibrary} is missing", macOnly.Output, StringComparison.Ordinal);
        Assert.True(none.ExitCode == 1, none.Output);
        Assert.Contains($"{MacLibrary} is missing", none.Output, StringComparison.Ordinal);
        Assert.Contains($"{CatalystLibrary} is missing", none.Output, StringComparison.Ordinal);
    }

    private string BuildChecker()
    {
        var project = Path.Combine(work, "checker");
        Directory.CreateDirectory(project);
        var script = Path.Combine(root, ".github", "workflows", "scripts", "check-package-assembly-versions.cs");
        File.WriteAllText(Path.Combine(project, "Checker.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable><AssemblyName>Checker</AssemblyName></PropertyGroup>
              <ItemGroup><Compile Include="{script}" /></ItemGroup>
            </Project>
            """);
        var build = Run(DotnetHost(), $"build \"{Path.Combine(project, "Checker.csproj")}\" -c Release --artifacts-path \"{Path.Combine(work, "checker-build")}\"");
        Assert.True(build.ExitCode == 0, build.Output);
        return Directory.GetFiles(Path.Combine(work, "checker-build", "bin"), "Checker.dll", SearchOption.AllDirectories).Single();
    }

    private string Package(string name, params string[] natives)
    {
        var folder = Path.Combine(work, name);
        Directory.CreateDirectory(folder);
        using var zip = ZipFile.Open(Path.Combine(folder, $"TechieRag.Local.{version}.nupkg"), ZipArchiveMode.Create);
        zip.CreateEntryFromFile(typeof(LocalModel).Assembly.Location, "lib/net10.0/TechieRag.Local.dll");
        foreach (var native in natives)
        {
            using var entry = zip.CreateEntry(native).Open();
            entry.Write([0xCF, 0xFA, 0xED, 0xFE]);
        }

        return folder;
    }

    private (int ExitCode, string Output) Check(string checker, string folder) =>
        Run(DotnetHost(), $"\"{checker}\" \"{folder}\" {version}");

    private (int ExitCode, string Output) Run(string program, string arguments)
    {
        var start = new ProcessStartInfo(program, arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            WorkingDirectory = work,
        };
        foreach (var variable in new[] { "MSBuildExtensionsPath", "MSBUILD_EXE_PATH", "MSBuildSDKsPath", "MSBuildLoadMicrosoftTargetsReadOnly" })
        {
            start.Environment.Remove(variable);
        }

        start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        start.Environment["DOTNET_NOLOGO"] = "1";
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(TimeSpan.FromMinutes(5)))
        {
            process.Kill(entireProcessTree: true);
            return (-1, "Timed out after 5 minutes.\n" + stdout.Result + stderr.Result);
        }

        return (process.ExitCode, stdout.Result + stderr.Result);
    }

    private static string DotnetHost()
    {
        var root = Path.GetFullPath(Path.Combine(System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));
        var host = Path.Combine(root, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
        return File.Exists(host) ? host : "dotnet";
    }
}
