using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using TechieRag.Models;
using Xunit;
using Xunit.Abstractions;

namespace TechieRag.Terminals.Tests;

/// <summary>
/// The sixth review of TechieRag.Terminals (29 December 2026): key marking and the prompt check run step by step as
/// output is drawn, so the result does not depend on how the same bytes are cut into chunks.
/// </summary>
public sealed class SixthReviewTests
{
    private static readonly TerminalScope Scope = new("account-a", "workspace-1");

    private static readonly string[] Body = Enumerable.Range(0, 3)
        .Select(n => Convert.ToBase64String(Enumerable.Range(0, 48).Select(i => (byte)((i * 37) + (n * 101) + 7)).ToArray()))
        .ToArray();

    private static readonly List<string> Pieces = Body.SelectMany(line => Enumerable.Range(0, line.Length - 7).Select(i => line.Substring(i, 8))).Distinct().ToList();

    private readonly ITestOutputHelper output;

    /// <summary>Initializes a new instance of the <see cref="SixthReviewTests"/> class.</summary>
    /// <param name="output">Test output.</param>
    public SixthReviewTests(ITestOutputHelper output) => this.output = output;

    /// <summary>The ways the same bytes are cut into chunks.</summary>
    public enum Cut
    {
        /// <summary>One chunk.</summary>
        Whole,

        /// <summary>One byte at a time.</summary>
        Bytes,

        /// <summary>Random cuts with a fixed seed.</summary>
        Random,
    }

    /// <summary>Every size against every cut.</summary>
    public static IEnumerable<object[]> Sizes() =>
        from size in new[] { (80, 24), (40, 5) } from cut in Enum.GetValues<Cut>() select new object[] { size.Item1, size.Item2, cut };

    /// <summary>At 40 columns and 5 rows, a normal key print in one emission scrolls the start of each 64-character line
    /// off the screen while the rest is still drawn; no piece of 8 or more characters of a body line reaches the model.</summary>
    [Fact(DisplayName = "REQ-NFR-009 KeyHiddenWhenScrolledInOneChunk")]
    public async Task KeyHiddenWhenScrolledInOneChunk()
    {
        var (host, fake, session) = Open(40, 5);
        await using var _ = host;
        fake.Emit(KeyPrint());
        var seen = await ReadAllAsync(host, session);
        foreach (var piece in Pieces)
        {
            Assert.False(seen.Contains(piece, StringComparison.Ordinal), $"'{piece}' reached the model in {seen.Replace("\n", " | ")}");
        }
    }

    /// <summary>The same key print (with colours, a cursor move and a title between its lines) gives the same hidden
    /// text whether it arrives in one chunk, one byte at a time or in random cuts, at 80x24 and 40x5; no piece of a
    /// body line reaches the model in any of them.</summary>
    [Theory(DisplayName = "REQ-NFR-009 HiddenTextDoesNotDependOnChunks")]
    [MemberData(nameof(Sizes))]
    public async Task HiddenTextDoesNotDependOnChunks(int columns, int rows, Cut cut)
    {
        var bytes = Encoding.UTF8.GetBytes(KeyPrint(styled: true) + "done\r\nready> ");
        async Task<string> Run(Cut how)
        {
            var (host, fake, session) = Open(columns, rows);
            await using var _ = host;
            foreach (var part in Chunks(bytes, how))
            {
                fake.EmitBytes(part);
            }

            var read = JsonNode.Parse((await new TerminalToolHandler(host, Scope).ExecuteToolAsync(Call("terminal_read", new { session_id = session.Id }))).Content)!;
            return $"{read["lines"]}\n{read["screen"]}\n{read["prompt_line"]}";
        }

        var expected = await Run(Cut.Whole);
        var actual = await Run(cut);
        Assert.Equal(expected, actual);
        Assert.Contains("ready>", actual, StringComparison.Ordinal);
        foreach (var piece in Pieces)
        {
            Assert.False(actual.Contains(piece, StringComparison.Ordinal), $"{cut} at {columns}x{rows}: '{piece}' reached the model in {actual}");
        }
    }

    /// <summary>A prompt that changes and returns inside the output that arrives during a partial agent write ends the
    /// approval, whether that output comes in one chunk, one byte at a time or in random cuts, at 80x24 and 40x5:
    /// only the first part is sent and the result says so.</summary>
    [Theory(DisplayName = "REQ-NFR-008 ApprovalResultDoesNotDependOnChunks")]
    [MemberData(nameof(Sizes))]
    public async Task ApprovalResultDoesNotDependOnChunks(int columns, int rows, Cut cut)
    {
        var (host, fake, session) = Open(columns, rows);
        await using var _ = host;
        fake.Emit("Your name? ");
        var change = Encoding.UTF8.GetBytes("\r\nAnother question? \u001B[2J\u001B[HYour name? ");
        var calls = 0;
        fake.Accept = _ =>
        {
            calls++;
            if (calls == 2)
            {
                foreach (var part in Chunks(change, cut))
                {
                    fake.EmitBytes(part);
                }

                return 0;
            }

            return calls == 1 ? 4 : int.MaxValue;
        };
        var result = await Task.Run(() => new TerminalToolHandler(host, Scope).ExecuteToolAsync(Call("terminal_type", new { session_id = session.Id, text = "AGENT007", keys = new[] { "Return" } })));
        Assert.False(result.IsSuccess, result.Content);
        Assert.Contains("4 of 9 bytes", result.Content, StringComparison.Ordinal);
        Assert.Equal("AGEN", string.Concat(fake.Written));
    }

    /// <summary>10 MB of ordinary coloured output in 64 KB chunks: the time is reported, and it stays within a generous
    /// bound so a step-by-step reading that became far slower would fail.</summary>
    [Fact(DisplayName = "REQ-NFR-008 LargeOutputStaysFast")]
    public async Task LargeOutputStaysFast()
    {
        var (host, fake, session) = Open(80, 24);
        await using var _ = host;
        var line = new StringBuilder();
        var all = new StringBuilder();
        for (var n = 0; all.Length < 10 * 1024 * 1024; n++)
        {
            line.Clear().Append("\u001B[32m").Append(n.ToString("D8")).Append("\u001B[0m build step ").Append(new string((char)('a' + (n % 26)), 50)).Append("\r\n");
            all.Append(line);
        }

        var bytes = Encoding.UTF8.GetBytes(all.ToString());
        var clock = Stopwatch.StartNew();
        for (var at = 0; at < bytes.Length; at += 65536)
        {
            fake.EmitBytes(bytes[at..Math.Min(bytes.Length, at + 65536)]);
        }

        clock.Stop();
        output.WriteLine($"10 MB of output read in {clock.ElapsedMilliseconds} ms");
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "large-output-time.txt"), clock.ElapsedMilliseconds.ToString());
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(60), $"took {clock.Elapsed}");
        Assert.True(session.Info.State == TerminalSessionState.Running);
    }

    private static string KeyPrint(bool styled = false)
    {
        var lines = new List<string> { "$ cat key.pem", (styled ? "\u001B[1;33m" : string.Empty) + "-----BEGIN PRIVATE KEY-----" + (styled ? "\u001B[0m" : string.Empty) };
        for (var i = 0; i < Body.Length; i++)
        {
            lines.Add(styled && i == 1 ? "\u001B[32m" + Body[i][..20] + "\u001B[1m" + Body[i][20..] + "\u001B[0m" : styled && i == 2 ? "\u001B]0;title\u0007" + Body[i] : Body[i]);
        }

        lines.Add("-----END PRIVATE KEY-----");
        return string.Join("\r\n", lines) + "\r\n";
    }

    private static IEnumerable<byte[]> Chunks(byte[] bytes, Cut cut)
    {
        switch (cut)
        {
            case Cut.Whole:
                yield return bytes;
                break;
            case Cut.Bytes:
                foreach (var b in bytes)
                {
                    yield return new[] { b };
                }

                break;
            default:
                var random = new Random(20261229);
                for (var at = 0; at < bytes.Length;)
                {
                    var take = Math.Min(bytes.Length - at, random.Next(1, 17));
                    yield return bytes[at..(at + take)];
                    at += take;
                }

                break;
        }
    }

    private static (TerminalHost Host, FakeProcess Fake, TerminalSession Session) Open(int columns, int rows)
    {
        var backend = new FakeBackend();
        var host = new TerminalHost(new TerminalOptions { Enabled = true, Authorizer = new RecordingAuthorizer(), DefaultWorkingDirectory = Path.GetTempPath(), InputWriteLimit = TimeSpan.FromSeconds(2) }, backend);
        var session = host.Open(Scope, new TerminalLaunch { Name = "fake", Program = "/bin/bash", WorkingDirectory = Path.GetTempPath(), Columns = columns, Rows = rows });
        return (host, backend.Started[0], session);
    }

    private static async Task<string> ReadAllAsync(TerminalHost host, TerminalSession session)
    {
        var tools = new TerminalToolHandler(host, Scope);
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

        Walk(JsonDocument.Parse((await tools.ExecuteToolAsync(Call("terminal_read", new { session_id = session.Id }))).Content).RootElement);
        Walk(JsonDocument.Parse((await tools.ExecuteToolAsync(Call("terminal_list", new { }))).Content).RootElement);
        return string.Join('\n', found);
    }

    private static ToolCall Call(string name, object arguments) =>
        new() { Id = "call-" + Guid.NewGuid().ToString("N")[..6], Name = name, ArgumentsJson = JsonSerializer.Serialize(arguments) };
}
