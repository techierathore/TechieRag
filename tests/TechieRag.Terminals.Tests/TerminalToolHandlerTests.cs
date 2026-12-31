using System.Text.Json;
using TechieRag.Models;
using Xunit;

namespace TechieRag.Terminals.Tests;

/// <summary>
/// REQ-FN-080, REQ-NFR-008, REQ-NFR-009 / BRD-299 to BRD-301: the seven tools driven by a fake caller, as a model
/// would call them through <c>IToolHandler</c>, with a recording approval screen in place of Chatur's or Sevak's.
/// </summary>
public sealed class TerminalToolHandlerTests : IAsyncLifetime
{
    private static readonly TerminalScope AccountA = new("account-a", "workspace-1");
    private static readonly TerminalScope AccountB = new("account-b", "workspace-1");
    private readonly RecordingAuthorizer authorizer = new();
    private TerminalHost host = null!;
    private int calls;

    /// <inheritdoc />
    public Task InitializeAsync()
    {
        host = new TerminalHost(new TerminalOptions { Enabled = true, Authorizer = authorizer, DefaultWorkingDirectory = Path.GetTempPath(), CloseGrace = TimeSpan.FromSeconds(1) });
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task DisposeAsync() => await host.DisposeAsync();

    /// <summary>Off by default: no tool is offered and a call is refused without asking anyone.</summary>
    [Fact(DisplayName = "REQ-NFR-008 ToolsAreOffByDefault")]
    public async Task ToolsAreOffByDefault()
    {
        await using var off = new TerminalHost();
        var tools = new TerminalToolHandler(off, AccountA);
        Assert.Empty(tools.ToolDefinitions);
        var result = await tools.ExecuteToolAsync(Call("terminal_list", "{}"));
        Assert.False(result.IsSuccess);
        Assert.Contains("turned off", result.Content, StringComparison.Ordinal);
        Assert.IsType<DenyAllTerminalAuthorizer>(off.Options.Authorizer);
    }

    /// <summary>When on, exactly the seven tools are offered, each with a JSON schema.</summary>
    [Fact(DisplayName = "REQ-FN-080 SevenToolsAreOffered")]
    public void SevenToolsAreOffered()
    {
        var tools = new TerminalToolHandler(host, AccountA);
        Assert.Equal(TerminalToolHandler.ToolNames, tools.ToolDefinitions.Select(t => t.Name));
        Assert.All(tools.ToolDefinitions, t => JsonDocument.Parse(t.ParametersSchema).Dispose());
    }

    /// <summary>A full turn through the tools: open shows the exact program, arguments and folder for approval; read,
    /// type (with the exact text and keys approved), wait and list work; the exit code is reported as observed.</summary>
    [MacTerminalFact(DisplayName = "REQ-FN-080 FakeCallerDrivesEveryTool")]
    public async Task FakeCallerDrivesEveryTool()
    {
        var tools = new TerminalToolHandler(host, AccountA);
        var opened = await Run(tools, "terminal_open", new { name = "greeter", program = "/bin/bash", arguments = new[] { TestProgram.Script, "prompt" }, working_directory = Path.GetTempPath() });
        var id = opened.GetProperty("session_id").GetString()!;
        var open = authorizer.Requests.Single(r => r.Operation == TerminalOperation.Open);
        Assert.Equal("/bin/bash", open.Program);
        Assert.Equal(new[] { TestProgram.Script, "prompt" }, open.Arguments);
        Assert.Equal(Path.GetTempPath(), open.WorkingDirectory);
        Assert.Same(AccountA, open.Scope);

        var waited = await Run(tools, "terminal_wait", new { session_id = id, until = "text", text = "Your name? ", timeout_seconds = 10 });
        Assert.Equal("TextFound", waited.GetProperty("outcome").GetString());
        Assert.True(waited.GetProperty("possible_wait").GetBoolean());
        Assert.Equal("Your name?", waited.GetProperty("prompt_line").GetString());

        await Run(tools, "terminal_type", new { session_id = id, text = "Agent", keys = new[] { "Return" } });
        var typed = authorizer.Requests.Single(r => r.Operation == TerminalOperation.Type);
        Assert.Equal("Agent", typed.Text);
        Assert.Equal(new[] { TerminalKey.Return }, typed.Keys);
        Assert.Contains("Your name?", typed.PromptLines!);

        var ended = await Run(tools, "terminal_wait", new { session_id = id, until = "exit", timeout_seconds = 10 });
        Assert.Equal("Exited", ended.GetProperty("outcome").GetString());
        var read = await Run(tools, "terminal_read", new { session_id = id, since = 0 });
        Assert.Contains("Hello, Agent!", read.GetProperty("lines").GetString(), StringComparison.Ordinal);
        Assert.Contains("untrusted", read.GetProperty("notice").GetString(), StringComparison.Ordinal);
        await TestProgram.EventuallyAsync(() => host.Find(AccountA, id)!.Info.ExitCode == 0, "exit code 0");
        var list = await Run(tools, "terminal_list", new { });
        var listed = list.GetProperty("sessions").EnumerateArray().Single();
        Assert.Equal(0, listed.GetProperty("exit_code").GetInt32());
        Assert.Equal("Exited", listed.GetProperty("state").GetString());
        Assert.All(Enum.GetValues<TerminalOperation>().Except(new[] { TerminalOperation.Interrupt, TerminalOperation.Close }),
            op => Assert.Contains(authorizer.Requests, r => r.Operation == op));
    }

    /// <summary>Interrupt and close through the tools: interrupt leaves the session running; close ends it and the
    /// final read still answers.</summary>
    [MacTerminalFact(DisplayName = "REQ-FN-080 InterruptAndCloseThroughTools")]
    public async Task InterruptAndCloseThroughTools()
    {
        var tools = new TerminalToolHandler(host, AccountA);
        var id = (await Run(tools, "terminal_open", new { program = "/bin/bash", arguments = new[] { TestProgram.Script, "interrupt" } })).GetProperty("session_id").GetString()!;
        await Run(tools, "terminal_wait", new { session_id = id, until = "text", text = "working", timeout_seconds = 10 });
        var interrupted = await Run(tools, "terminal_interrupt", new { session_id = id });
        Assert.Equal("Running", interrupted.GetProperty("session").GetProperty("state").GetString());
        await Run(tools, "terminal_wait", new { session_id = id, until = "text", text = "ready> ", timeout_seconds = 10 });
        var closed = await Run(tools, "terminal_close", new { session_id = id });
        Assert.Equal("Closed", closed.GetProperty("session").GetProperty("state").GetString());
        Assert.Contains("ready>", closed.GetProperty("screen").GetString(), StringComparison.Ordinal);
        var final = await Run(tools, "terminal_read", new { session_id = id });
        Assert.Equal("Closed", final.GetProperty("session").GetProperty("state").GetString());
    }

    /// <summary>Another account in the same workspace cannot list, read, type into, interrupt or close the session:
    /// its id is unknown there, and nothing is asked of the owner for it.</summary>
    [MacTerminalFact(DisplayName = "REQ-FN-080 OtherAccountIsDenied")]
    public async Task OtherAccountIsDenied()
    {
        var mine = new TerminalToolHandler(host, AccountA);
        var theirs = new TerminalToolHandler(host, AccountB);
        var id = (await Run(mine, "terminal_open", new { program = "/bin/bash", arguments = new[] { TestProgram.Script, "prompt" } })).GetProperty("session_id").GetString()!;
        var list = await Run(theirs, "terminal_list", new { });
        Assert.Empty(list.GetProperty("sessions").EnumerateArray());
        foreach (var tool in new[] { "terminal_read", "terminal_type", "terminal_wait", "terminal_interrupt", "terminal_close" })
        {
            var before = authorizer.Requests.Count;
            var result = await theirs.ExecuteToolAsync(Call(tool, JsonSerializer.Serialize(new { session_id = id, text = "x", until = "exit" })));
            Assert.False(result.IsSuccess);
            Assert.Contains("No terminal session", result.Content, StringComparison.Ordinal);
            Assert.Equal(before, authorizer.Requests.Count);
        }

        Assert.Null(host.Find(AccountB, id));
        Assert.Equal(TerminalSessionState.Running, host.Find(AccountA, id)!.State);
    }

    /// <summary>A refused approval stops the operation: nothing starts.</summary>
    [MacTerminalFact(DisplayName = "REQ-NFR-008 RefusedApprovalStartsNothing")]
    public async Task RefusedApprovalStartsNothing()
    {
        await using var strict = new TerminalHost(new TerminalOptions { Enabled = true, DefaultWorkingDirectory = Path.GetTempPath(),
            Authorizer = new RecordingAuthorizer((_, _) => ValueTask.FromResult(TerminalDecision.Deny("owner said no"))) });
        var result = await new TerminalToolHandler(strict, AccountA).ExecuteToolAsync(Call("terminal_open", JsonSerializer.Serialize(new { program = "/bin/bash" })));
        Assert.False(result.IsSuccess);
        Assert.Contains("owner said no", result.Content, StringComparison.Ordinal);
        Assert.Empty(strict.List(AccountA));
    }

    /// <summary>The owner types while the agent's input waits for approval: the pending input is dropped, the approval
    /// screen's token is cancelled, nothing of the agent's is sent, and a fresh request is needed.</summary>
    [MacTerminalFact(DisplayName = "REQ-NFR-008 OwnerTakingOverDropsAgentInput")]
    public async Task OwnerTakingOverDropsAgentInput()
    {
        var approving = new TaskCompletionSource();
        var release = new TaskCompletionSource<TerminalDecision>();
        CancellationToken seen = default;
        await using var slow = new TerminalHost(new TerminalOptions { Enabled = true, DefaultWorkingDirectory = Path.GetTempPath(),
            Authorizer = new RecordingAuthorizer(async (request, token) =>
            {
                if (request.Operation != TerminalOperation.Type)
                {
                    return TerminalDecision.Approve();
                }

                seen = token;
                approving.TrySetResult();
                return await release.Task;
            }) });
        var tools = new TerminalToolHandler(slow, AccountA);
        var id = (await Run(tools, "terminal_open", new { program = "/bin/bash", arguments = new[] { TestProgram.Script, "prompt" } })).GetProperty("session_id").GetString()!;
        var session = slow.Find(AccountA, id)!;
        await session.WaitAsync(TerminalWaitFor.Text, "Your name? ", TimeSpan.FromSeconds(10));
        var tookOver = false;
        slow.OwnerTookOver += (_, _) => tookOver = true;

        var pending = tools.ExecuteToolAsync(Call("terminal_type", JsonSerializer.Serialize(new { session_id = id, text = "AgentName", keys = new[] { "Return" } })));
        await approving.Task;
        session.TypeFromOwner("Owner\r");
        Assert.True(seen.IsCancellationRequested);
        release.SetResult(TerminalDecision.Approve());
        var result = await pending;
        Assert.False(result.IsSuccess);
        Assert.Contains("dropped", result.Content, StringComparison.Ordinal);
        Assert.True(tookOver);
        await session.WaitAsync(TerminalWaitFor.Exit, null, TimeSpan.FromSeconds(10));
        var all = session.ReadText();
        Assert.Contains(all.Lines, l => l.Text == "Hello, Owner!");
        Assert.DoesNotContain(all.Lines.Select(l => l.Text).Concat(all.Screen), l => l.Contains("AgentName", StringComparison.Ordinal));
    }

    /// <summary>The prompt changes while the agent's input waits for approval: the input is dropped.</summary>
    [MacTerminalFact(DisplayName = "REQ-NFR-008 PromptChangeDropsAgentInput")]
    public async Task PromptChangeDropsAgentInput()
    {
        var approving = new TaskCompletionSource();
        var release = new TaskCompletionSource<TerminalDecision>();
        await using var slow = new TerminalHost(new TerminalOptions { Enabled = true, DefaultWorkingDirectory = Path.GetTempPath(),
            Authorizer = new RecordingAuthorizer(async (request, _) =>
            {
                if (request.Operation != TerminalOperation.Type)
                {
                    return TerminalDecision.Approve();
                }

                approving.TrySetResult();
                return await release.Task;
            }) });
        var tools = new TerminalToolHandler(slow, AccountA);
        var id = (await Run(tools, "terminal_open", new { program = "/bin/bash", arguments = new[] { TestProgram.Script, "live" } })).GetProperty("session_id").GetString()!;
        var session = slow.Find(AccountA, id)!;
        await session.WaitAsync(TerminalWaitFor.Text, "tick 1", TimeSpan.FromSeconds(10));
        var pending = tools.ExecuteToolAsync(Call("terminal_type", JsonSerializer.Serialize(new { session_id = id, text = "late" })));
        await approving.Task;
        await session.WaitAsync(TerminalWaitFor.Text, "tick 3", TimeSpan.FromSeconds(10));
        release.SetResult(TerminalDecision.Approve());
        var result = await pending;
        Assert.False(result.IsSuccess);
        Assert.Contains("prompt changed", result.Content, StringComparison.Ordinal);
    }

    /// <summary>At a password prompt (echo off) and at a permission question the agent's input is refused before the
    /// owner is even asked: only the owner may answer.</summary>
    [MacTerminalFact(DisplayName = "REQ-NFR-008 AgentCannotAnswerPasswordOrPermission")]
    public async Task AgentCannotAnswerPasswordOrPermission()
    {
        var tools = new TerminalToolHandler(host, AccountA);
        foreach (var (mode, prompt, word) in new[] { ("password", "Password: ", "password"), ("permission", "[y/N] ", "permission") })
        {
            var id = (await Run(tools, "terminal_open", new { program = "/bin/bash", arguments = new[] { TestProgram.Script, mode } })).GetProperty("session_id").GetString()!;
            var session = host.Find(AccountA, id)!;
            await session.WaitAsync(TerminalWaitFor.Text, prompt.Trim(), TimeSpan.FromSeconds(10));
            await TestProgram.EventuallyAsync(() => session.Prompt.OwnerOnly, mode + " prompt detected");
            var before = authorizer.Requests.Count(r => r.Operation == TerminalOperation.Type);
            var result = await tools.ExecuteToolAsync(Call("terminal_type", JsonSerializer.Serialize(new { session_id = id, text = "y", keys = new[] { "Return" } })));
            Assert.False(result.IsSuccess);
            Assert.Contains(word, result.Content, StringComparison.OrdinalIgnoreCase);
            Assert.Equal(before, authorizer.Requests.Count(r => r.Operation == TerminalOperation.Type));
            Assert.Equal(TerminalSessionState.Running, session.State);
        }
    }

    /// <summary>The host's rules hold inside an interactive shell: a command the host does not allow is refused when
    /// typed, as it would be at launch; a denied pattern is refused; text with a line break is refused (Return is a key).</summary>
    [MacTerminalFact(DisplayName = "REQ-NFR-008 HostRulesHoldInsideShell")]
    public async Task HostRulesHoldInsideShell()
    {
        await using var ruled = new TerminalHost(new TerminalOptions { Enabled = true, Authorizer = authorizer, DefaultWorkingDirectory = Path.GetTempPath(),
            Policy = new TerminalPolicy { AllowedPrograms = new[] { "bash", "echo", "ls" }, DeniedInputPatterns = new[] { @"\brm\s+-rf\b" } } });
        var tools = new TerminalToolHandler(ruled, AccountA);
        var refusedLaunch = await tools.ExecuteToolAsync(Call("terminal_open", JsonSerializer.Serialize(new { program = "/usr/bin/curl" })));
        Assert.False(refusedLaunch.IsSuccess);
        var id = (await Run(tools, "terminal_open", new { program = "/bin/bash", arguments = new[] { "--norc", "--noprofile", "-i" } })).GetProperty("session_id").GetString()!;

        // Read before typing: input approved while the shell is still printing its start-up text is dropped, rightly.
        await Run(tools, "terminal_wait", new { session_id = id, until = "text", text = "$ ", timeout_seconds = 10 });
        foreach (var text in new[] { "echo ok; curl example.com", "ls && rm -rf /tmp/x", "FOO=1 ls", "echo $(curl x)" })
        {
            var result = await tools.ExecuteToolAsync(Call("terminal_type", JsonSerializer.Serialize(new { session_id = id, text, keys = new[] { "Return" } })));
            Assert.False(result.IsSuccess, text);
        }

        var lineBreak = await tools.ExecuteToolAsync(Call("terminal_type", JsonSerializer.Serialize(new { session_id = id, text = "echo a\necho b" })));
        Assert.False(lineBreak.IsSuccess);
        var allowed = await tools.ExecuteToolAsync(Call("terminal_type", JsonSerializer.Serialize(new { session_id = id, text = "echo allowed-1229", keys = new[] { "Return" } })));
        Assert.True(allowed.IsSuccess, allowed.Content);
    }

    /// <summary>Secrets the program prints never reach the model: every tool result shows them masked, and the log
    /// lines are filtered too.</summary>
    [MacTerminalFact(DisplayName = "REQ-NFR-009 SecretsNeverReachTheModel")]
    public async Task SecretsNeverReachTheModel()
    {
        var log = new ListLogger();
        await using var logged = new TerminalHost(new TerminalOptions { Enabled = true, Authorizer = authorizer, DefaultWorkingDirectory = Path.GetTempPath(), Logger = log,
            KnownSecrets = new[] { "launch-secret-value" } });
        var tools = new TerminalToolHandler(logged, AccountA);
        var opened = await tools.ExecuteToolAsync(Call("terminal_open", JsonSerializer.Serialize(new { program = "/bin/bash", arguments = new[] { TestProgram.Script, "secret", "launch-secret-value" } })));
        var id = JsonDocument.Parse(opened.Content).RootElement.GetProperty("session_id").GetString()!;
        var results = new List<ToolResult>
        {
            opened,
            await tools.ExecuteToolAsync(Call("terminal_wait", JsonSerializer.Serialize(new { session_id = id, until = "text", text = "done>", timeout_seconds = 10 }))),
            await tools.ExecuteToolAsync(Call("terminal_read", JsonSerializer.Serialize(new { session_id = id }))),
            await tools.ExecuteToolAsync(Call("terminal_list", "{}")),
            await tools.ExecuteToolAsync(Call("terminal_close", JsonSerializer.Serialize(new { session_id = id }))),
        };
        var everything = string.Join('\n', results.Select(r => r.Content + r.ErrorMessage).Concat(log.Lines));
        foreach (var secret in new[] { "sk-proj-AbCdEf", "hunter2", "abcdefghijklmnopqrstuvwxyz012345", "ghp_0123", "launch-secret-value" })
        {
            Assert.DoesNotContain(secret, everything, StringComparison.Ordinal);
        }

        Assert.Contains(SecretFilter.Mask, results[2].Content, StringComparison.Ordinal);
        Assert.DoesNotContain('\u001B', everything);
        Assert.NotEmpty(log.Lines);
    }

    private static ToolCall Call(string name, string json) => new() { Id = Guid.NewGuid().ToString("N"), Name = name, ArgumentsJson = json };

    private async Task<JsonElement> Run(TerminalToolHandler tools, string name, object arguments)
    {
        var result = await tools.ExecuteToolAsync(new ToolCall { Id = $"call-{++calls}", Name = name, ArgumentsJson = JsonSerializer.Serialize(arguments) });
        Assert.True(result.IsSuccess, $"{name}: {result.Content}");
        return JsonDocument.Parse(result.Content).RootElement.Clone();
    }

    /// <summary>A logger that keeps its lines.</summary>
    private sealed class ListLogger : Microsoft.Extensions.Logging.ILogger
    {
        public List<string> Lines { get; } = new();

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(Microsoft.Extensions.Logging.LogLevel logLevel) => true;

        public void Log<TState>(Microsoft.Extensions.Logging.LogLevel logLevel, Microsoft.Extensions.Logging.EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            lock (Lines)
            {
                Lines.Add(formatter(state, exception));
            }
        }
    }
}
