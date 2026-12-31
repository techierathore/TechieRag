using System.Reflection;
using System.Xml.Linq;
using TechieRag.Abstractions;
using Xunit;

namespace TechieRag.Terminals.Tests;

/// <summary>
/// REQ-FN-073 / BRD-292: TechieRag.Terminals is a package of its own on the core <see cref="IToolHandler"/>; the core
/// and the Agents package carry no terminal or desktop code. Read from the project files and the built assemblies.
/// </summary>
public sealed class PackageBoundaryTests
{
    private static string Root
    {
        get
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);
            while (folder is not null && !File.Exists(Path.Combine(folder.FullName, "TechieRag.slnx")))
            {
                folder = folder.Parent;
            }

            return folder?.FullName ?? throw new InvalidOperationException("Repository root not found.");
        }
    }

    /// <summary>The Terminals project references only the core project and no package; it is packable with its own id.</summary>
    [Fact(DisplayName = "REQ-FN-073 TerminalsReferencesOnlyTheCore")]
    public void TerminalsReferencesOnlyTheCore()
    {
        var project = XDocument.Load(Path.Combine(Root, "src", "TechieRag.Terminals", "TechieRag.Terminals.csproj"));
        var references = project.Descendants("ProjectReference").Select(e => Path.GetFileName(e.Attribute("Include")!.Value.Replace('\\', '/'))).ToList();
        Assert.Equal(new[] { "TechieRag.csproj" }, references);
        Assert.Empty(project.Descendants("PackageReference"));
        Assert.Equal("TechieRag.Terminals", project.Descendants("PackageId").Single().Value);
        Assert.True(typeof(IToolHandler).IsAssignableFrom(typeof(TerminalToolHandler)));
    }

    /// <summary>Neither the core nor the Agents package references the Terminals package or any pseudoterminal code.</summary>
    [Fact(DisplayName = "REQ-FN-073 CoreAndAgentsCarryNoTerminalCode")]
    public void CoreAndAgentsCarryNoTerminalCode()
    {
        foreach (var name in new[] { "TechieRag", "TechieRag.Agents" })
        {
            var folder = Path.Combine(Root, "src", name);
            var project = File.ReadAllText(Path.Combine(folder, name + ".csproj"));
            Assert.DoesNotContain("Terminals", project, StringComparison.Ordinal);
            Assert.DoesNotContain("Pty", project, StringComparison.Ordinal);
            foreach (var file in Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains("/obj/", StringComparison.Ordinal) && !f.Contains("/bin/", StringComparison.Ordinal)))
            {
                var text = File.ReadAllText(file);
                Assert.False(text.Contains("posix_spawn", StringComparison.Ordinal) || text.Contains("CreatePseudoConsole", StringComparison.Ordinal) || text.Contains("TechieRag.Terminals", StringComparison.Ordinal), file);
            }
        }

        var core = typeof(IToolHandler).Assembly;
        Assert.DoesNotContain(core.GetReferencedAssemblies(), a => a.Name!.Contains("Terminals", StringComparison.Ordinal));
        Assert.Equal("TechieRag", core.GetName().Name);
        Assert.Equal("TechieRag.Terminals", typeof(TerminalHost).Assembly.GetName().Name);
        Assert.DoesNotContain(typeof(TerminalHost).Assembly.GetReferencedAssemblies(), a => a.Name!.StartsWith("Microsoft.Agents", StringComparison.Ordinal) || a.Name!.StartsWith("Microsoft.Maui", StringComparison.Ordinal));
    }

    /// <summary>Every public member of the package carries XML documentation (the project builds its documentation file).</summary>
    [Fact(DisplayName = "REQ-FN-073 PublicSurfaceIsDocumented")]
    public void PublicSurfaceIsDocumented()
    {
        var assembly = typeof(TerminalHost).Assembly;
        var xml = Path.ChangeExtension(assembly.Location, ".xml");
        Assert.True(File.Exists(xml), xml);
        var documented = XDocument.Load(xml).Descendants("member").Select(m => m.Attribute("name")!.Value).ToHashSet(StringComparer.Ordinal);
        foreach (var type in assembly.GetExportedTypes())
        {
            Assert.Contains("T:" + type.FullName, documented);
        }

        Assert.NotEmpty(assembly.GetExportedTypes().Where(t => t.GetCustomAttribute<ObsoleteAttribute>() is null));
    }
}
