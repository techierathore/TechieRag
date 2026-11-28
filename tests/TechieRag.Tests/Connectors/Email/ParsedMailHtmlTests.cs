using System.Text;
using TechieRag.Connectors.Email;
using Xunit;

namespace TechieRag.Tests.Connectors.Email;

/// <summary>
/// The parsed message keeps its HTML part beside the readable text, so a host can read a newsletter's
/// links (REQ-RAG-178 / Sevak TR-RAG-066).
/// </summary>
public sealed class ParsedMailHtmlTests
{
    /// <summary>
    /// A multipart/alternative newsletter with a quoted-printable HTML part: the HTML comes back decoded,
    /// anchors and hrefs intact, and the body is still the plain-text part.
    /// </summary>
    [Fact(DisplayName = "REQ-RAG-178 HtmlPartIsKeptDecoded")]
    public void HtmlPartIsKeptDecoded()
    {
        const string raw = "From: news@example.test\r\nSubject: Weekly\r\nMIME-Version: 1.0\r\n"
            + "Content-Type: multipart/alternative; boundary=\"b1\"\r\n\r\n"
            + "--b1\r\nContent-Type: text/plain; charset=utf-8\r\n\r\nRead the headline.\r\n"
            + "--b1\r\nContent-Type: text/html; charset=utf-8\r\nContent-Transfer-Encoding: quoted-printable\r\n\r\n"
            + "<p><a href=3D\"https://example.test/story\">Headline</a></p>\r\n"
            + "--b1--\r\n";

        var parsed = MimeParser.Parse(Encoding.Latin1.GetBytes(raw));

        Assert.Equal("Read the headline.", parsed.Body);
        Assert.NotNull(parsed.Html);
        Assert.Contains("<a href=\"https://example.test/story\">Headline</a>", parsed.Html, StringComparison.Ordinal);
    }

    /// <summary>A base64 HTML-only message: the HTML is decoded, and the body is its readable text.</summary>
    [Fact(DisplayName = "REQ-RAG-178 Base64HtmlOnlyMessageKeepsBoth")]
    public void Base64HtmlOnlyMessageKeepsBoth()
    {
        var html = "<html><body><a href=\"https://example.test/a\">First link</a></body></html>";
        var raw = "From: a@example.test\r\nSubject: Links\r\nContent-Type: text/html; charset=utf-8\r\n"
            + "Content-Transfer-Encoding: base64\r\n\r\n" + Convert.ToBase64String(Encoding.UTF8.GetBytes(html)) + "\r\n";

        var parsed = MimeParser.Parse(Encoding.Latin1.GetBytes(raw));

        Assert.Equal(html, parsed.Html!.Trim());
        Assert.Contains("First link", parsed.Body, StringComparison.Ordinal);
    }

    /// <summary>A plain-text message has no HTML.</summary>
    [Fact(DisplayName = "REQ-RAG-178 PlainMessageHasNoHtml")]
    public void PlainMessageHasNoHtml()
    {
        var parsed = MimeParser.Parse(Encoding.Latin1.GetBytes("From: a@example.test\r\nSubject: Hi\r\n\r\nHello.\r\n"));

        Assert.Null(parsed.Html);
    }
}
