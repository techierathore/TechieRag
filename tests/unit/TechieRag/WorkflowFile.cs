using System.Text.RegularExpressions;

namespace TechieRag.Tests.Unit;

/// <summary>Reads one step out of a workflow file, so a test can run the step's own commands.</summary>
internal static class WorkflowFile
{
    /// <summary>Splits a workflow's text into its steps, each without its leading dash.</summary>
    /// <param name="path">The workflow, relative to the repository root.</param>
    /// <returns>The steps, in order; the first element is what stands above the first step.</returns>
    public static string[] Steps(string path) =>
        Regex.Split(LibraryRepoFiles.Read(path).Replace("\r\n", "\n", StringComparison.Ordinal), @"(?m)^      - (?=name:|uses:)");

    /// <summary>Gets a step by its name.</summary>
    /// <param name="path">The workflow.</param>
    /// <param name="name">The step's name.</param>
    /// <returns>The step's text.</returns>
    public static string Step(string path, string name) => Steps(path).Single(step => step.StartsWith($"name: {name}\n", StringComparison.Ordinal));

    /// <summary>
    /// Writes a step's <c>run:</c> commands to a script that starts the way GitHub starts <c>shell: bash</c>
    /// (<c>bash -eo pipefail</c>).
    /// </summary>
    /// <param name="path">The workflow.</param>
    /// <param name="name">The step's name.</param>
    /// <param name="harness">The harness folder the script is written into.</param>
    /// <returns>The script's full path.</returns>
    public static string WriteRunScript(string path, string name, ScriptHarness harness)
    {
        var run = Regex.Match(Step(path, name), @"(?m)^        run: ([|>])\n((?:          .*\n|\s*\n)+)");
        var lines = run.Groups[2].Value.TrimEnd().Split('\n').Select(line => line.Length > 10 ? line[10..] : string.Empty);
        var script = Path.Combine(harness.Root, "step.sh");
        File.WriteAllText(script, "set -eo pipefail\n" + string.Join(run.Groups[1].Value == ">" ? " " : "\n", lines) + "\n");
        return script;
    }
}
