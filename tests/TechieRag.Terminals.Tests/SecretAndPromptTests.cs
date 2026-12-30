using TechieRag.Terminals.Pty;
using Xunit;

namespace TechieRag.Terminals.Tests;

/// <summary>
/// REQ-NFR-009 / BRD-301 and REQ-FN-079 / BRD-298: the secret filter on model-bound text, and the prompt evidence
/// read from the screen (a prompt is evidence of a possible wait; a password or permission prompt is the owner's).
/// </summary>
public sealed class SecretAndPromptTests
{
    /// <summary>Keys by shape, name-and-value secrets, bearer tokens, URL credentials, private keys and the host's own
    /// secrets are hidden; ordinary text and control-free output stay as they were.</summary>
    [Fact(DisplayName = "REQ-NFR-009 KnownSecretShapesAreHidden")]
    public void KnownSecretShapesAreHidden()
    {
        var filter = new SecretFilter(new[] { "my-host-secret-42" });
        var text = string.Join('\n',
            "OPENAI_API_KEY=sk-proj-AbCdEf0123456789AbCdEf0123456789",
            "db password: hunter2-correct-horse",
            "Authorization: Bearer abcdefghijklmnopqrstuvwxyz012345",
            "token ghp_0123456789abcdefghij0123456789ABCD",
            "git clone https://ravi:pa55word@example.com/repo.git",
            "-----BEGIN OPENSSH PRIVATE KEY-----\nb3BlbnNzaC1rZXk\n-----END OPENSSH PRIVATE KEY-----",
            "host says my-host-secret-42",
            "plain line 42 stays");
        var safe = filter.Filter(text);
        foreach (var secret in new[] { "sk-proj-AbCdEf", "hunter2", "abcdefghijklmnopqrstuvwxyz012345", "ghp_0123", "pa55word", "b3BlbnNzaC1rZXk", "my-host-secret-42" })
        {
            Assert.DoesNotContain(secret, safe, StringComparison.Ordinal);
        }

        Assert.Contains("plain line 42 stays", safe, StringComparison.Ordinal);
        Assert.Contains(SecretFilter.Mask, safe, StringComparison.Ordinal);
    }

    /// <summary>Escape and other control characters never pass the filter, so no raw terminal byte reaches the model.</summary>
    [Fact(DisplayName = "REQ-NFR-009 ControlBytesNeverPass")]
    public void ControlBytesNeverPass()
    {
        var safe = new SecretFilter().Filter("a\u001B[31mb\u0007c\rd\u009Be\nf");
        Assert.Equal("a[31mbcde\nf", safe);
    }

    /// <summary>A prompt with no newline at the cursor is evidence of a possible wait; an empty screen is not.</summary>
    [Fact(DisplayName = "REQ-FN-079 PromptAtCursorIsPossibleWait")]
    public void PromptAtCursorIsPossibleWait()
    {
        var asking = PromptDetector.Detect(new[] { "hello", "Your name?" }, 1, new TerminalInputMode(true, true));
        Assert.Equal(TerminalPromptKind.Question, asking.Kind);
        Assert.Equal("Your name?", asking.CursorLine);
        var quiet = PromptDetector.Detect(new[] { "working", string.Empty }, 1, new TerminalInputMode(true, true));
        Assert.False(quiet.IsPossibleWait);
    }

    /// <summary>A password prompt (by its words, or by echo turned off with line input on) and a permission question are
    /// the owner's to answer.</summary>
    [Fact(DisplayName = "REQ-NFR-008 PasswordAndPermissionPromptsAreOwnerOnly")]
    public void PasswordAndPermissionPromptsAreOwnerOnly()
    {
        Assert.Equal(TerminalPromptKind.Secret, PromptDetector.Detect(new[] { "Password:" }, 0, new TerminalInputMode(true, true)).Kind);
        Assert.Equal(TerminalPromptKind.Secret, PromptDetector.Detect(new[] { "Enter it" }, 0, new TerminalInputMode(false, true)).Kind);
        var permission = PromptDetector.Detect(new[] { "Allow the tool to delete 3 files? [y/N]" }, 0, new TerminalInputMode(true, true));
        Assert.Equal(TerminalPromptKind.Permission, permission.Kind);
        Assert.True(permission.OwnerOnly);
        var shell = PromptDetector.Detect(new[] { "delete-me.txt  notes.md", "tp$" }, 1, new TerminalInputMode(true, true));
        Assert.Equal(TerminalPromptKind.Question, shell.Kind);
    }
}
