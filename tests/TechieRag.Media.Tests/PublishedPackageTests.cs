using System.Diagnostics;
using System.Globalization;
using System.IO.Compression;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Loader;
using Xunit;

namespace TechieRag.Media.Tests;

/// <summary>
/// REQ-RAG-189: <see cref="MediaGenerator"/> stays as published. TechieRag.Media has never been pushed to nuget.org,
/// so "published" is the package packed on 24 December 2026 (1.4.0-mediatest.1).
/// </summary>
public sealed class PublishedPackageTests
{
    private const string PublishedVersion = "1.4.0-mediatest.1";
    private const string NewVersion = "1.4.0-mediatest.2";

    private static readonly string PackageCache = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages");
    private static readonly string PackageFolder = Path.Combine(TestFolder.Root, "tests", ".artifacts", "media-package");
    private static readonly string Package = Path.Combine(PackageFolder, "nupkgs", $"TechieRag.Media.{PublishedVersion}.nupkg");

    /// <summary>
    /// Every public type, member, parameter name and default value of the published assembly is in the new one,
    /// unchanged, and the request and option objects start with the same values. Additions are allowed.
    /// </summary>
    [PublishedPackageFact(DisplayName = "REQ-RAG-189 PublicSurfaceMatchesThePublishedPackage")]
    public void PublicSurfaceMatchesThePublishedPackage()
    {
        var published = LoadPublished();
        var current = typeof(MediaGenerator).Assembly;

        var missing = Surface(published).Except(Surface(current)).ToList();
        Assert.True(missing.Count == 0, "Changed or removed:\n" + string.Join('\n', missing));
        Assert.Equal(Defaults(published), Defaults(current));
    }

    /// <summary>
    /// A program built against the published package prints the same, and ends the same, when the new
    /// TechieRag.Media.dll is put beside it; with SD-Turbo on disk it also makes a picture both times.
    /// </summary>
    [PublishedPackageFact(DisplayName = "REQ-RAG-189 ProgramBuiltOnThePublishedPackageRunsUnchanged")]
    public void ProgramBuiltOnThePublishedPackageRunsUnchanged()
    {
        var work = TestFolder.New("media-compat");
        var consumer = Directory.CreateDirectory(Path.Combine(work, "consumer")).FullName;
        File.Copy(Path.Combine(TestFolder.Root, "tests", "TechieRag.Media.Tests", "Compat", "Consumer.cs.txt"), Path.Combine(consumer, "Program.cs"));
        File.WriteAllText(Path.Combine(consumer, "Directory.Build.props"), "<Project />");
        File.WriteAllText(Path.Combine(consumer, "Consumer.csproj"), $"""
            <Project Sdk="Microsoft.NET.Sdk">
              <PropertyGroup><OutputType>Exe</OutputType><TargetFramework>net10.0</TargetFramework><ImplicitUsings>enable</ImplicitUsings><Nullable>enable</Nullable></PropertyGroup>
              <ItemGroup><PackageReference Include="TechieRag.Media" Version="{PublishedVersion}" /></ItemGroup>
            </Project>
            """);
        // Only the packed folder is a source and the third-party packages come from this machine's package cache, so nothing is downloaded.
        File.WriteAllText(Path.Combine(consumer, "nuget.config"), $"""
            <configuration>
              <packageSources><clear /><add key="packed" value="{Path.Combine(PackageFolder, "nupkgs")}" /></packageSources>
              <config><add key="globalPackagesFolder" value="{Path.Combine(work, "packages")}" /></config>
              <fallbackPackageFolders><add key="cache" value="{PackageCache}" /></fallbackPackageFolders>
            </configuration>
            """);
        var app = Path.Combine(work, "app");
        Run(consumer, "build", "Consumer.csproj", "-o", app, "-nologo");

        // The managed assembly of the new build; its native entry points did not change, so no native build is needed.
        var newBuild = Path.Combine(work, "new");
        Run(TestFolder.Root, "build", Path.Combine("src", "TechieRag.Media", "TechieRag.Media.csproj"), $"-p:Version={NewVersion}", "-p:NativeIsMac=false", "--artifacts-path", newBuild, "-nologo");

        var makePicture = new LivePictureFactAttribute().Skip is null && ModelFiles.Missing(MediaModel.SdTurbo).Count == 0;
        string RunApp()
        {
            var root = Directory.CreateDirectory(Path.Combine(work, "root-" + Guid.NewGuid().ToString("N")[..8])).FullName;
            string[] arguments = makePicture ? [Path.Combine(app, "Consumer.dll"), root, "picture"] : [Path.Combine(app, "Consumer.dll"), root];
            return Run(app, arguments);
        }

        var before = RunApp();
        File.Copy(Directory.GetFiles(Path.Combine(newBuild, "bin", "TechieRag.Media"), "TechieRag.Media.dll", SearchOption.AllDirectories).Single(), Path.Combine(app, "TechieRag.Media.dll"), overwrite: true);
        var after = RunApp();
        File.WriteAllText(Path.Combine(work, "before.txt"), before);
        File.WriteAllText(Path.Combine(work, "after.txt"), after);

        Assert.Contains($"LOADED {PublishedVersion}", before, StringComparison.Ordinal);
        Assert.Contains($"LOADED {NewVersion}", after, StringComparison.Ordinal);
        Assert.Contains("DONE", after, StringComparison.Ordinal);
        Assert.DoesNotContain("not refused", after, StringComparison.Ordinal);
        if (makePicture)
        {
            Assert.Contains("picture PNG", after, StringComparison.Ordinal);
        }

        Assert.Equal(before.Replace(PublishedVersion, "x", StringComparison.Ordinal), after.Replace(NewVersion, "x", StringComparison.Ordinal));
    }

    private static string Run(string folder, params string[] arguments)
    {
        var root = Path.GetFullPath(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));
        var host = Path.Combine(root, "dotnet");
        var start = new ProcessStartInfo(File.Exists(host) ? host : "dotnet") { WorkingDirectory = folder, RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        Assert.True(process.ExitCode == 0, $"dotnet {string.Join(' ', arguments)} exited {process.ExitCode}: {error.Result}{output}");
        return output;
    }

    private static Assembly LoadPublished()
    {
        using var archive = ZipFile.OpenRead(Package);
        using var entry = archive.GetEntry("lib/net10.0/TechieRag.Media.dll")!.Open();
        var bytes = new MemoryStream();
        entry.CopyTo(bytes);
        bytes.Position = 0;
        var context = new AssemblyLoadContext("published", isCollectible: false);
        context.Resolving += (_, name) => name.Name == "TechieRag" ? typeof(TechieRag.Models.ModelRoot).Assembly : null;
        return context.LoadFromStream(bytes);
    }

    /// <summary>One line for every public or protected type and member.</summary>
    private static List<string> Surface(Assembly assembly)
    {
        const BindingFlags Declared = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var lines = new List<string>();
        foreach (var type in assembly.GetExportedTypes())
        {
            var interfaces = string.Join(",", type.GetInterfaces().Select(i => i.ToString()).Order(StringComparer.Ordinal));
            lines.Add($"type {type.FullName} : {type.BaseType} [{interfaces}] class={type.IsClass} sealed={type.IsSealed} abstract={type.IsAbstract}");
            foreach (var member in type.GetMembers(Declared))
            {
                var line = member switch
                {
                    MethodBase method when method.IsPublic || method.IsFamily =>
                        $"{(method as MethodInfo)?.ReturnType} {method.Name}({string.Join(", ", method.GetParameters().Select(Describe))}) static={method.IsStatic}",
                    FieldInfo field when field.IsPublic || field.IsFamily =>
                        $"field {field.FieldType} {field.Name} = {(field.IsLiteral ? field.GetRawConstantValue() : null)}",
                    PropertyInfo property =>
                        $"property {property.PropertyType} {property.Name} get={property.GetMethod?.IsPublic} set={property.SetMethod?.IsPublic} init={IsInit(property)} required={property.IsDefined(typeof(RequiredMemberAttribute))}",
                    _ => null,
                };
                if (line is not null)
                {
                    lines.Add($"{type.FullName}: {line}");
                }
            }
        }

        return lines;
    }

    private static string Describe(ParameterInfo parameter) =>
        $"{parameter.ParameterType} {parameter.Name}{(parameter.HasDefaultValue ? $" = {parameter.DefaultValue ?? "default"}" : string.Empty)}";

    private static bool IsInit(PropertyInfo property) =>
        property.SetMethod?.ReturnParameter.GetRequiredCustomModifiers().Any(m => m.Name == "IsExternalInit") == true;

    /// <summary>What new request and option objects, and the built-in models, hold.</summary>
    private static List<string> Defaults(Assembly assembly)
    {
        var lines = new List<string>();
        foreach (var name in new[] { "PictureRequest", "VideoRequest", "MediaGeneratorOptions" })
        {
            var type = assembly.GetType($"TechieRag.Media.{name}")!;
            var value = Activator.CreateInstance(type)!;
            lines.AddRange(type.GetProperties().OrderBy(p => p.Name, StringComparer.Ordinal).Select(p => $"{name}.{p.Name}={Text(p.GetValue(value))}"));
        }

        var model = assembly.GetType("TechieRag.Media.MediaModel")!;
        lines.AddRange(new[] { "SdTurbo", "MiniMaxH3Talking" }.Select(n => $"{n}={Text(model.GetProperty(n)!.GetValue(null))}"));
        return lines;
    }

    private static string Text(object? value) => value switch
    {
        null => "null",
        string text => text,
        System.Collections.IEnumerable list => string.Join(",", list.Cast<object>().Select(Text)),
        _ when value.GetType().Name == "MediaModel" => string.Join("|", value.GetType().GetProperties()
            .Where(p => p.GetIndexParameters().Length == 0 && !p.GetMethod!.IsStatic)
            .OrderBy(p => p.Name, StringComparer.Ordinal)
            .Select(p => Text(p.GetValue(value)))),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture)!,
    };

    /// <summary>Runs when the package of 24 December is on this machine.</summary>
    private sealed class PublishedPackageFactAttribute : FactAttribute
    {
        public PublishedPackageFactAttribute()
        {
            if (!File.Exists(Package))
            {
                Skip = $"The package of 24 December is not at {Package}.";
            }
        }
    }
}
