using Xunit;

namespace TechieRag.Tests.Documentation;

/// <summary>
/// The shipped AI reference names every member the 28 November 2026 feedback fixes added, so a
/// consumer's agent can find them (REQ-RAG-174, REQ-RAG-176, REQ-RAG-178).
/// </summary>
public sealed class FeedbackFixesReferenceTests
{
    private const string ShippedReference = "src/TechieRag/build/content/TechieRag-AI-Reference.md";

    /// <summary>The built-in model's guidance fallback is described, naming both places the error comes from.</summary>
    [Fact(DisplayName = "REQ-RAG-174 ReferenceDescribesGuidanceFallback")]
    public void ReferenceDescribesGuidanceFallback()
    {
        var section = Section();

        Assert.Contains("REQ-RAG-174", section, StringComparison.Ordinal);
        Assert.Contains("`Generator` constructor", section, StringComparison.Ordinal);
        Assert.Contains("`SetGuidance`", section, StringComparison.Ordinal);
    }

    /// <summary>The cut-off tool call members and the default output limit per connector are documented.</summary>
    [Fact(DisplayName = "REQ-RAG-176 ReferenceNamesCutOffMembers")]
    public void ReferenceNamesCutOffMembers()
    {
        var section = Section();

        Assert.Contains("IncompleteToolCall", section, StringComparison.Ordinal);
        Assert.Contains("OutputLimitReached", section, StringComparison.Ordinal);
        Assert.Contains("The default output limit when `MaxTokens` is not set", section, StringComparison.Ordinal);
    }

    /// <summary>The mail HTML and the new UID after a move are documented with an Undo example.</summary>
    [Fact(DisplayName = "REQ-RAG-178 ReferenceNamesMailHtmlAndNewUid")]
    public void ReferenceNamesMailHtmlAndNewUid()
    {
        var section = Section();

        Assert.Contains("ParsedMailMessage.Html", section, StringComparison.Ordinal);
        Assert.Contains("MailActionResult.NewUid", section, StringComparison.Ordinal);
        Assert.Contains("NewUidValidity", section, StringComparison.Ordinal);
    }

    private static string Section()
    {
        var reference = LibraryRepoFiles.Read(ShippedReference).Replace("\r\n", "\n", StringComparison.Ordinal);
        var start = reference.IndexOf("## Fixes from app feedback (28 November 2026)", StringComparison.Ordinal);
        Assert.True(start >= 0, "The AI reference has no section for the 28 November 2026 fixes.");
        var end = reference.IndexOf("\n## ", start + 3, StringComparison.Ordinal);
        return reference[start..end];
    }
}
