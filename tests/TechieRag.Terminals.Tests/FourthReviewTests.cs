using System.Text;
using System.Text.Json;
using TechieRag.Models;
using Xunit;

namespace TechieRag.Terminals.Tests;

/// <summary>
/// The fourth review of TechieRag.Terminals (29 December 2026): one approval check for every byte the agent causes,
/// and one key-block filter at the entrance of the output stream.
/// </summary>
public sealed class FourthReviewTests
{
    private static readonly TerminalScope Scope = new("account-a", "workspace-1");

    /// <summary>The kinds of agent input.</summary>
    public enum Kind
    {
        /// <summary>Text alone.</summary>
        Text,

        /// <summary>A key alone (Return).</summary>
        KeyOnly,

        /// <summary>The agent's Ctrl+C (terminal_interrupt).</summary>
        CtrlC,

        /// <summary>The rest of a partly written input.</summary>
        Rest,

        /// <summary>Input a backend only queued (as on Windows).</summary>
        Queued,
    }

    /// <summary>The events that must end pending agent input.</summary>
    public enum Event
    {
        /// <summary>Nothing happens: the input is delivered whole.</summary>
        None,

        /// <summary>The owner types.</summary>
        OwnerTypes,

        /// <summary>The owner pastes.</summary>
        OwnerPastes,

        /// <summary>The owner presses Ctrl+C.</summary>
        OwnerInterrupts,

        /// <summary>The owner resizes the window.</summary>
        OwnerResizes,

        /// <summary>The owner closes the session.</summary>
        OwnerCloses,

        /// <summary>The program asks something else.</summary>
        PromptChanges,

        /// <summary>Output that looks like the echo of input not delivered yet.</summary>
        EchoOfUndelivered,

        /// <summary>The prompt changes, then returns to its former text before the input is delivered.</summary>
        PromptChangesAndReturns,
    }

    /// <summary>Every kind against every event.</summary>
    public static IEnumerable<object[]> Table() =>
        from kind in Enum.GetValues<Kind>() from happening in Enum.GetValues<Event>() select new object[] { kind, happening };

    /// <summary>A: each kind of agent input against each event that must end it. The event happens while the input is
    /// pending (during approval, between two parts of a partial write, or while the input waits in a queue); none of
    /// the input reaches the program after it, and the result says so. With no event the input arrives whole.</summary>
    [Theory(DisplayName = "REQ-NFR-008 EveryAgentInputEndsOnOwnerActionOrPromptChange")]
    [MemberData(nameof(Table))]
    public async Task EveryAgentInputEndsOnOwnerActionOrPromptChange(Kind kind, Event happening)
    {
        const string AgentText = "AGENT007";
        var backend = new FakeBackend();
        TerminalSession? session = null;
        var fired = false;
        void Fire()
        {
            if (fired || happening == Event.None)
            {
                return;
            }

            fired = true;
            var fake = backend.Started[0];
            switch (happening)
            {
                case Event.OwnerTypes: session!.TypeFromOwner("o"); break;
                case Event.OwnerPastes: session!.SendFromOwner(Encoding.UTF8.GetBytes("pasted words")); break;
                case Event.OwnerInterrupts: session!.Interrupt(); break;
                case Event.OwnerResizes: session!.Resize(100, 30); break;
                case Event.OwnerCloses: session!.CloseAsync().GetAwaiter().GetResult(); break;
                case Event.PromptChanges: fake.Emit("\r\nAnother question? "); break;
                case Event.EchoOfUndelivered: fake.Emit(kind == Kind.KeyOnly ? "\r\n" : AgentText); break;
                case Event.PromptChangesAndReturns:
                    // One emission: the change in the middle is never on screen at the end of a read.
                    fake.Emit("\r\nAnother question? \u001B[2J\u001B[HYour name? ");
                    break;
            }
        }

        var preApproval = kind is Kind.Text or Kind.KeyOnly or Kind.CtrlC;
        await using var host = new TerminalHost(new TerminalOptions
        {
            Enabled = true,
            DefaultWorkingDirectory = Path.GetTempPath(),
            InputWriteLimit = TimeSpan.FromSeconds(2),
            Authorizer = new RecordingAuthorizer((request, _) =>
            {
                if (preApproval && request.Operation is TerminalOperation.Type or TerminalOperation.Interrupt)
                {
                    Fire();
                }

                return ValueTask.FromResult(TerminalDecision.Approve());
            }),
        }, backend);
        session = host.Open(Scope, new TerminalLaunch { Name = "fake", Program = "/bin/bash", WorkingDirectory = Path.GetTempPath() });
        var fake = backend.Started[0];
        fake.Emit("Your name? ");
        var calls = 0;
        if (kind == Kind.Rest)
        {
            fake.Accept = _ => ++calls switch
            {
                1 => 4,
                2 => FireAndRefuse(Fire),
                _ => int.MaxValue,
            };
        }

        fake.Queue = kind == Kind.Queued;
        var tools = new TerminalToolHandler(host, Scope);
        var result = await Task.Run(() => kind switch
        {
            Kind.CtrlC => tools.ExecuteToolAsync(Call("terminal_interrupt", new { session_id = session.Id })),
            Kind.KeyOnly => tools.ExecuteToolAsync(Call("terminal_type", new { session_id = session.Id, keys = new[] { "Return" } })),
            Kind.Text => tools.ExecuteToolAsync(Call("terminal_type", new { session_id = session.Id, text = AgentText })),
            _ => tools.ExecuteToolAsync(Call("terminal_type", new { session_id = session.Id, text = AgentText, keys = new[] { "Return" } })),
        });
        if (kind == Kind.Queued)
        {
            Assert.True(result.IsSuccess, result.Content);
            var pending = JsonDocument.Parse(result.Content).RootElement;
            Assert.False(pending.GetProperty("sent").GetBoolean());
            Assert.Equal(AgentText.Length + 1, pending.GetProperty("pending_bytes").GetInt32());
            Assert.Equal(AgentText.Length + 1, pending.GetProperty("session").GetProperty("pending_agent_bytes").GetInt32());
            Fire();
            fake.DeliverQueued();
        }

        var written = string.Concat(fake.Written);
        var agentCtrlC = written.Count(c => c == '\u0003') - (happening == Event.OwnerInterrupts ? 1 : 0);
        if (happening == Event.None)
        {
            Assert.True(result.IsSuccess, result.Content);
            switch (kind)
            {
                case Kind.CtrlC: Assert.Equal(1, agentCtrlC); break;
                case Kind.KeyOnly: Assert.Equal("\r", written); break;
                case Kind.Text: Assert.Equal(AgentText, written); break;
                default: Assert.Equal(AgentText + "\r", written); break;
            }

            Assert.Equal(0, session.Info.PendingAgentBytes);
            return;
        }

        switch (kind)
        {
            case Kind.CtrlC: Assert.Equal(0, agentCtrlC); break;
            case Kind.KeyOnly: Assert.DoesNotContain('\r', written); break;
            case Kind.Rest:
                Assert.StartsWith("AGEN", written, StringComparison.Ordinal);
                Assert.DoesNotContain("T007", written, StringComparison.Ordinal);
                Assert.DoesNotContain('\r', written);
                Assert.Contains("4 of 9 bytes", result.Content, StringComparison.Ordinal);
                break;
            default: Assert.DoesNotContain(AgentText, written, StringComparison.Ordinal); break;
        }

        if (kind != Kind.Queued)
        {
            Assert.False(result.IsSuccess, result.Content);
        }

        Assert.Equal(0, session.Info.PendingAgentBytes);
    }

    /// <summary>B: a private key block is recognised in the output stream as it arrives. It is split into two reads at
    /// every byte position, drawn on the alternate screen with colour codes and cursor moves between and inside its
    /// lines, its BEGIN line scrolled off at once; after each read, no piece of 8 or more characters of any body line
    /// appears in the read result, and the prompt after it still does.</summary>
    [Fact(DisplayName = "REQ-NFR-009 KeyBlockFoundInStreamAtEverySplit")]
    public async Task KeyBlockFoundInStreamAtEverySplit()
    {
        var body = new[] { "QmFzZTY0Qm9keUxpbmVPbmUx", "QmFzZTY0Qm9keUxpbmVUd28y", "QmFzZTY0Qm9keUxpbmVUaHJl", "QmFzZTY0Qm9keUxpbmVGb3Vy", "Rml2ZQ==" };
        var stream = "\u001B[?1049h\u001B[2J\u001B[1;1H\u001B[1;33m-----BEGIN PRIVATE KEY-----\u001B[0m"
            + "\u001B[2;1H" + body[0] + "\u001B[0m\r\n"
            + "\u001B[32m" + body[1][..10] + "\u001B[1m" + body[1][10..] + "\u001B[0m\r\n"
            + "\u001B[4;1H" + body[2] + "\r\n"
            + "\u001B]0;window title\u0007" + body[3] + "\r\n"
            + body[4] + "\r\n-----END PRIVATE KEY-----\r\n\u001B[7;1Hready> ";
        var pieces = body.SelectMany(line => Enumerable.Range(0, line.Length - 7).Select(i => line.Substring(i, 8))).Distinct().ToList();
        var bytes = Encoding.UTF8.GetBytes(stream);
        for (var split = 0; split <= bytes.Length; split++)
        {
            var backend = new FakeBackend();
            await using var host = new TerminalHost(new TerminalOptions { Enabled = true, Authorizer = new RecordingAuthorizer(), DefaultWorkingDirectory = Path.GetTempPath() }, backend);
            var session = host.Open(Scope, new TerminalLaunch { Name = "fake", Program = "/bin/bash", WorkingDirectory = Path.GetTempPath(), Columns = 40, Rows = 4 });
            var tools = new TerminalToolHandler(host, Scope);
            foreach (var part in new[] { bytes[..split], bytes[split..] })
            {
                if (part.Length > 0)
                {
                    backend.Started[0].EmitBytes(part);
                }

                var read = Strings((await tools.ExecuteToolAsync(Call("terminal_read", new { session_id = session.Id }))).Content);
                foreach (var piece in pieces)
                {
                    Assert.False(read.Contains(piece, StringComparison.Ordinal), $"split at byte {split}: '{piece}' reached the model in {read}");
                }
            }

            var final = Strings((await tools.ExecuteToolAsync(Call("terminal_read", new { session_id = session.Id }))).Content);
            Assert.True(final.Contains("ready>", StringComparison.Ordinal), $"split at byte {split}: the prompt after the key is missing: {final}");
        }
    }

    /// <summary>Every string value of a JSON result, decoded and joined.</summary>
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

    /// <summary>Point 1 of the fifth review: key text stays hidden after the window is resized narrower and wider, and
    /// after it scrolls into the history. A key block with normal 64-character lines is printed at 80 columns (and
    /// again at 32 columns, where its lines wrap); after each resize and after scrolling, no piece of 8 or more
    /// characters of a body line appears in any field of terminal_read or terminal_list.</summary>
    [Theory(DisplayName = "REQ-NFR-009 KeyStaysHiddenAfterResize")]
    [InlineData(80, new[] { 32, 120, 20, 80 })]
    [InlineData(32, new[] { 80, 120, 16 })]
    public async Task KeyStaysHiddenAfterResize(int startColumns, int[] sizes)
    {
        var body = Enumerable.Range(0, 3).Select(n => Convert.ToBase64String(Enumerable.Range(0, 48).Select(i => (byte)((i * 37) + (n * 101) + 7)).ToArray())).ToArray();
        var pieces = body.SelectMany(line => Enumerable.Range(0, line.Length - 7).Select(i => line.Substring(i, 8))).Distinct().ToList();
        var backend = new FakeBackend();
        await using var host = new TerminalHost(new TerminalOptions { Enabled = true, Authorizer = new RecordingAuthorizer(), DefaultWorkingDirectory = Path.GetTempPath() }, backend);
        var session = host.Open(Scope, new TerminalLaunch { Name = "fake", Program = "/bin/bash", WorkingDirectory = Path.GetTempPath(), Columns = startColumns, Rows = 12 });
        var tools = new TerminalToolHandler(host, Scope);
        backend.Started[0].Emit("$ cat key.pem\r\n-----BEGIN PRIVATE KEY-----\r\n" + string.Join("\r\n", body) + "\r\n-----END PRIVATE KEY-----\r\n$ ");
        async Task Check(string when)
        {
            var seen = Strings((await tools.ExecuteToolAsync(Call("terminal_read", new { session_id = session.Id, since_line = 0 }))).Content)
                + "\n" + Strings((await tools.ExecuteToolAsync(Call("terminal_list", new { }))).Content);
            foreach (var piece in pieces)
            {
                Assert.False(seen.Contains(piece, StringComparison.Ordinal), $"{when}: '{piece}' reached the model in {seen}");
            }
        }

        await Check($"at {startColumns} columns");
        foreach (var size in sizes)
        {
            session.Resize(size, 12);
            await Check($"after resizing to {size} columns");
        }

        backend.Started[0].Emit(string.Concat(Enumerable.Repeat("\r\n", 20)) + "$ ");
        await Check("after scrolling into the history");
    }

    private static int FireAndRefuse(Action fire)
    {
        fire();
        return 0;
    }

    private static ToolCall Call(string name, object arguments) =>
        new() { Id = "call-" + Guid.NewGuid().ToString("N")[..6], Name = name, ArgumentsJson = JsonSerializer.Serialize(arguments) };
}
