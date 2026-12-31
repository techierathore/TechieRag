using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.Json;
using Xunit;

namespace TechieRag.Local.Tests.Live;

/// <summary>
/// REQ-RAG-058 / REQ-RAG-194 / REQ-RAG-195: the GGUF engine as an app gets it. TechieRag, TechieRag.Embedded and
/// TechieRag.Local are packed once into this run's folder under tests/.artifacts/gguf-proof-run/, and then: a clean
/// console program that references only the packed TechieRag.Local loads the engine and answers; the macOS proof
/// program (samples/TechieRag.GgufProof, mode bench) records the five figures; the Mac Catalyst proof app
/// (samples/TechieRag.GgufProof.Catalyst, on the packed package) records them inside a Catalyst process. Each runs the
/// real model from the test model folder (<see cref="LiveGguf"/>) and skips, with the reason, where it cannot run.
/// </summary>
[Collection(LiveLocalLlmCollection.Name)]
public sealed class GgufDeviceProofTests : IClassFixture<GgufDeviceProofTests.PackedFeed>
{
    private readonly PackedFeed feed;

    /// <summary>Takes the packed feed.</summary>
    /// <param name="feed">The packages, packed once for the class.</param>
    public GgufDeviceProofTests(PackedFeed feed)
    {
        this.feed = feed;
    }

    /// <summary>
    /// A new console project with no project reference and no native file copied by hand restores only the packed
    /// TechieRag.Local, finds libtechierag_llama under its runtimes folder, loads the GGUF model and answers.
    /// </summary>
    [LiveGgufFact(DisplayName = "REQ-RAG-058 PackedEngineLoadsInCleanConsumer")]
    public void PackedEngineLoadsInCleanConsumer()
    {
        var consumer = Directory.CreateDirectory(Path.Combine(feed.Work, "consumer")).FullName;
        File.WriteAllText(Path.Combine(consumer, "Consumer.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup>
              <ItemGroup><PackageReference Include="TechieRag.Local" Version="{PackedFeed.Version}" /></ItemGroup>
            </Project>
            """);
        File.WriteAllText(Path.Combine(consumer, "Program.cs"), $$"""
            using TechieRag.Local;
            using TechieRag.Models;
            var model = LocalModel.FromHuggingFace("{{LiveGguf.Chat.Repository}}", "{{LiveGguf.Chat.File}}", "{{LiveGguf.Chat.Revision}}");
            using var provider = new LocalLlmProvider(new LocalLlmOptions { Model = model, Temperature = 0f });
            var answer = await provider.CompleteAsync("Name the capital of France in one word.", new LlmCompletionOptions { Temperature = 0f, MaxTokens = 8 });
            Console.WriteLine("answer: " + answer.Content);
            """);
        var output = Path.Combine(feed.Work, "consumer-out");

        var build = feed.Dotnet(consumer, $"build Consumer.csproj -c Release -o \"{output}\" {feed.RestoreArguments}");
        Assert.True(build.ExitCode == 0, build.Output);
        var run = feed.Run(consumer, feed.DotnetHost, $"\"{Path.Combine(output, "Consumer.dll")}\"");

        Assert.True(run.ExitCode == 0, run.Output);
        Assert.Contains("answer: Paris", run.Output, StringComparison.OrdinalIgnoreCase);
        Assert.True(File.Exists(Path.Combine(output, "runtimes", "osx-arm64", "native", "libtechierag_llama.dylib")));
    }

    /// <summary>
    /// On this Mac the proof program records load time, tokens per second, peak memory, a chat answer and a retrieval
    /// answer that comes from the retrieved text (the library closes at 6), with the machine and the date.
    /// </summary>
    [LiveGgufFact(DisplayName = "REQ-RAG-194 MacProofRecordsFiveFigures")]
    public void MacProofRecordsFiveFigures()
    {
        var project = Path.Combine(feed.Root, "samples", "TechieRag.GgufProof", "TechieRag.GgufProof.csproj");
        var build = feed.Dotnet(feed.Root, $"build \"{project}\" -c Release --artifacts-path \"{Path.Combine(feed.Work, "proof-build")}\"");
        Assert.True(build.ExitCode == 0, build.Output);
        var program = Directory.GetFiles(Path.Combine(feed.Work, "proof-build", "bin"), "TechieRag.GgufProof.dll", SearchOption.AllDirectories).Single();
        var output = Path.Combine(feed.Work, "proof-mac");

        var run = feed.Run(feed.Root, feed.DotnetHost, $"\"{program}\" bench \"{output}\"");

        Assert.True(run.ExitCode == 0, run.Output);
        using var record = JsonDocument.Parse(File.ReadAllText(Path.Combine(output, "gguf-bench.json")));
        AssertFiveFigures(record.RootElement, "chatAnswer", "retrieval");
        Assert.Contains("Arm64", record.RootElement.GetProperty("machine").GetString(), StringComparison.Ordinal);
    }

    /// <summary>
    /// A Mac Catalyst app built on the packed package carries the Catalyst library in its bundle and, run on this Mac,
    /// records the same five figures and exits cleanly.
    /// </summary>
    [LiveGgufFact(DisplayName = "REQ-RAG-195 CatalystProofRecordsFiveFigures")]
    public void CatalystProofRecordsFiveFigures()
    {
        var project = Path.Combine(feed.Root, "samples", "TechieRag.GgufProof.Catalyst", "TechieRag.GgufProof.Catalyst.csproj");
        var cache = PackedFeed.MachinePackages;
        var build = feed.Dotnet(feed.Root,
            $"build \"{project}\" -p:ValidateXcodeVersion=false -p:TechieRagPackageVersion={PackedFeed.Version} -p:TechieRagPackageSource=\"{feed.Packages}\" {feed.RestoreArguments} "
            + $"-p:TechieRagOnnxRuntimePackageRoot=\"{cache}/microsoft.ml.onnxruntime/1.30.0/\" -p:TechieRagOnnxRuntimeGenAIPackageRoot=\"{cache}/microsoft.ml.onnxruntimegenai/0.16.0/\" "
            + $"--artifacts-path \"{Path.Combine(feed.Work, "catalyst-build")}\"");
        Assert.True(build.ExitCode == 0, build.Output);
        var app = Directory.GetDirectories(Path.Combine(feed.Work, "catalyst-build", "bin"), "*.app", SearchOption.AllDirectories).Single();
        Assert.True(File.Exists(Path.Combine(app, "Contents", "MonoBundle", "libtechierag_llama.dylib")));
        var output = Path.Combine(feed.Work, "proof-catalyst.json");

        var run = feed.Run(feed.Root, Path.Combine(app, "Contents", "MacOS", "TechieRag.GgufProof.Catalyst"), string.Empty, ("TECHIERAG_PROOF_OUT", output));

        Assert.True(run.ExitCode == 0, run.Output);
        using var record = JsonDocument.Parse(File.ReadAllText(output));
        Assert.False(record.RootElement.TryGetProperty("failure", out var failure), failure.ToString());
        Assert.Contains("Catalyst", record.RootElement.GetProperty("platform").GetString(), StringComparison.Ordinal);
        AssertFiveFigures(record.RootElement, "chatAnswer", "retrieval");
    }

    private static void AssertFiveFigures(JsonElement record, string chatKey, string retrievalKey)
    {
        Assert.True(record.GetProperty("loadSeconds").GetDouble() > 0);
        Assert.All(record.GetProperty("chatRuns").EnumerateArray(), run => Assert.True(run.GetProperty("TokensPerSecond").GetDouble() > 0));
        Assert.True(record.GetProperty("peakResidentBytes").GetInt64() > 0);
        Assert.False(string.IsNullOrWhiteSpace(record.GetProperty(chatKey).GetString()));
        Assert.Contains("6", record.GetProperty(retrievalKey).GetProperty("Answer").GetString(), StringComparison.Ordinal);
    }

    /// <summary>The three packages packed once into this run's own folder, and how to run dotnet against them.</summary>
    public sealed class PackedFeed : IDisposable
    {
        /// <summary>The version the packages are packed at; it never exists on a public feed.</summary>
        public const string Version = "0.0.0-gguftest";

        /// <summary>Packs the packages, unless the live GGUF tests skip on this machine.</summary>
        public PackedFeed()
        {
            Root = Path.GetDirectoryName(RepoFiles.Locate("TechieRag.slnx"))!;
            Work = Path.Combine(Root, "tests", ".artifacts", "gguf-proof-run", Guid.NewGuid().ToString("N")[..12]);
            Packages = Path.Combine(Work, "pkgs");
            if (LiveGguf.SkipReason(LiveGguf.Chat) is not null || !RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
            {
                return;
            }

            Directory.CreateDirectory(Work);
            foreach (var name in new[] { "TechieRag", "TechieRag.Embedded", "TechieRag.Local" })
            {
                var pack = Dotnet(Root, $"pack \"src/{name}/{name}.csproj\" -c Release -p:Version={Version} -o \"{Packages}\" --artifacts-path \"{Path.Combine(Work, "pack-build")}\"");
                if (pack.ExitCode != 0)
                {
                    PackFailure = $"{name}: {pack.Output}";
                    return;
                }
            }
        }

        /// <summary>Gets the machine's NuGet package cache, read as a fallback and never written.</summary>
        public static string MachinePackages =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");

        /// <summary>Gets the repository root.</summary>
        public string Root { get; }

        /// <summary>Gets this run's folder under tests/.artifacts/gguf-proof-run/.</summary>
        public string Work { get; }

        /// <summary>Gets the folder the packages were packed into.</summary>
        public string Packages { get; }

        /// <summary>Gets why packing failed, or null.</summary>
        public string? PackFailure { get; }

        /// <summary>Gets the restore arguments: this run's packages first, then nuget.org, into this run's own folder.</summary>
        public string RestoreArguments =>
            $"--source \"{Packages}\" --source https://api.nuget.org/v3/index.json -p:RestorePackagesPath=\"{Path.Combine(Work, "nuget-packages")}\" -p:RestoreFallbackFolders=\"{MachinePackages}\"";

        /// <summary>Gets the dotnet host that runs this test.</summary>
        public string DotnetHost
        {
            get
            {
                var root = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));
                var host = Path.Combine(root, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
                return File.Exists(host) ? host : "dotnet";
            }
        }

        /// <summary>Runs dotnet with arguments in a folder.</summary>
        /// <param name="directory">The working folder.</param>
        /// <param name="arguments">The arguments.</param>
        /// <returns>The exit code and the output.</returns>
        public (int ExitCode, string Output) Dotnet(string directory, string arguments)
        {
            Assert.True(PackFailure is null, PackFailure);
            return Run(directory, DotnetHost, arguments);
        }

        /// <summary>Runs a program with the test model folder as the model root, for at most ten minutes.</summary>
        /// <param name="directory">The working folder.</param>
        /// <param name="program">The program.</param>
        /// <param name="arguments">The arguments.</param>
        /// <param name="extra">More environment for the child process.</param>
        /// <returns>The exit code and the output.</returns>
        public (int ExitCode, string Output) Run(string directory, string program, string arguments, params (string Name, string Value)[] extra)
        {
            var start = new ProcessStartInfo(program, arguments)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                WorkingDirectory = directory,
            };
            foreach (var variable in new[] { "MSBuildExtensionsPath", "MSBUILD_EXE_PATH", "MSBuildSDKsPath", "MSBuildLoadMicrosoftTargetsReadOnly" })
            {
                start.Environment.Remove(variable);
            }

            start.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
            start.Environment["DOTNET_NOLOGO"] = "1";
            start.Environment[TechieRag.Models.ModelRoot.EnvironmentVariable] = LiveGguf.ModelRoot!;
            foreach (var (name, value) in extra)
            {
                start.Environment[name] = value;
            }

            using var process = Process.Start(start)!;
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            if (!process.WaitForExit(TimeSpan.FromMinutes(10)))
            {
                process.Kill(entireProcessTree: true);
                return (-1, "Timed out after 10 minutes.\n" + stdout.Result + stderr.Result);
            }

            return (process.ExitCode, stdout.Result + stderr.Result);
        }

        /// <inheritdoc/>
        /// <remarks>Retries: once, a 3.3 GB run folder (a Catalyst build with framework links) was left half deleted.</remarks>
        public void Dispose()
        {
            for (var attempt = 1; Directory.Exists(Work); attempt++)
            {
                try
                {
                    Directory.Delete(Work, recursive: true);
                }
                catch (IOException) when (attempt < 5)
                {
                    Thread.Sleep(TimeSpan.FromSeconds(2));
                }
                catch (UnauthorizedAccessException) when (attempt < 5)
                {
                    Thread.Sleep(TimeSpan.FromSeconds(2));
                }
            }
        }
    }
}
