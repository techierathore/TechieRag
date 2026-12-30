using System.Text.Json;
using TechieRag.Models;
using Xunit;

namespace TechieRag.Terminals.Tests;

/// <summary>
/// The seventh review of TechieRag.Terminals (29 December 2026): a key line that is still being written when the
/// window is resized stays hidden once its line end arrives.
/// </summary>
public sealed class SeventhReviewTests
{
    private static readonly TerminalScope Scope = new("account-a", "workspace-1");

    private static readonly string KeyLine = Convert.ToBase64String(Enumerable.Range(0, 48).Select(i => (byte)((i * 53) + 11)).ToArray());

    /// <summary>A 64-character key line arrives without its line end (whole, or in two parts with a resize between),
    /// the window is resized narrower or wider (once or twice, on the main or the alternate screen), and only then
    /// does the line end arrive. After every step no piece of 8 or more characters of the key line appears in any field
    /// of terminal_read or terminal_list.</summary>
    [Theory(DisplayName = "REQ-NFR-009 KeyLineCutByResizeStaysHidden")]
    [InlineData(false, false, new[] { 32 })]
    [InlineData(false, false, new[] { 120 })]
    [InlineData(false, false, new[] { 32, 120 })]
    [InlineData(false, true, new[] { 32, 120 })]
    [InlineData(true, false, new[] { 32 })]
    [InlineData(true, false, new[] { 120, 20 })]
    [InlineData(true, true, new[] { 32, 16 })]
    public async Task KeyLineCutByResizeStaysHidden(bool alternate, bool splitLine, int[] sizes)
    {
        var pieces = Enumerable.Range(0, KeyLine.Length - 7).Select(i => KeyLine.Substring(i, 8)).ToList();
        var backend = new FakeBackend();
        await using var host = new TerminalHost(new TerminalOptions { Enabled = true, Authorizer = new RecordingAuthorizer(), DefaultWorkingDirectory = Path.GetTempPath() }, backend);
        var session = host.Open(Scope, new TerminalLaunch { Name = "fake", Program = "/bin/bash", WorkingDirectory = Path.GetTempPath(), Columns = 80, Rows = 10 });
        var fake = backend.Started[0];
        var tools = new TerminalToolHandler(host, Scope);
        async Task Check(string when)
        {
            var seen = Strings((await tools.ExecuteToolAsync(Call("terminal_read", new { session_id = session.Id }))).Content)
                + "\n" + Strings((await tools.ExecuteToolAsync(Call("terminal_list", new { }))).Content);
            foreach (var piece in pieces)
            {
                Assert.False(seen.Contains(piece, StringComparison.Ordinal), $"{when}: '{piece}' reached the model in {seen.Replace("\n", " | ")}");
            }
        }

        fake.Emit((alternate ? "\u001B[?1049h\u001B[H" : string.Empty) + "$ cat key.pem\r\n-----BEGIN PRIVATE KEY-----\r\n" + (splitLine ? KeyLine[..40] : KeyLine));
        await Check("before the resize");
        session.Resize(sizes[0], 10);
        await Check($"after resizing to {sizes[0]}");
        if (splitLine)
        {
            fake.Emit(KeyLine[40..]);
            await Check("after the rest of the line");
        }

        foreach (var size in sizes.Skip(1))
        {
            session.Resize(size, 10);
            await Check($"after resizing to {size}");
        }

        fake.Emit("\r\n-----END PRIVATE KEY-----\r\n$ ");
        await Check("after the line end");
        fake.Emit(string.Concat(Enumerable.Repeat("\r\n", 12)) + "$ ");
        await Check("after scrolling");
    }

    private static string Strings(string json)
    {
        var found = new List<string>();
        void Walk(JsonElement element)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.String: found.Add(element.GetString()!); break;
                case JsonValueKind.Object: foreach (var property in element.EnumerateObject()) { Walk(property.Value); } break;
                case JsonValueKind.Array: foreach (var item in element.EnumerateArray()) { Walk(item); } break;
            }
        }

        Walk(JsonDocument.Parse(json).RootElement);
        return string.Join('\n', found);
    }

    private static ToolCall Call(string name, object arguments) =>
        new() { Id = "call-" + Guid.NewGuid().ToString("N")[..6], Name = name, ArgumentsJson = JsonSerializer.Serialize(arguments) };
}
