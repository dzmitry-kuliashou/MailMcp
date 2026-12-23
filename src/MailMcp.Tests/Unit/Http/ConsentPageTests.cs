using MailMcp.Http.SignIn;

namespace MailMcp.Tests.Unit.Http;

public class ConsentPageTests
{
    [Fact]
    public void EveryValueFromTheRequestIsHtmlEncoded()
    {
        const string hostile = "\"><script>alert(1)</script>";

        var html = ConsentPage.Render(
            hostile,
            hostile,
            hostile,
            [new(hostile, hostile)],
            "antiforgery",
            hostile);

        Assert.DoesNotContain("<script>", html);
        Assert.Contains("&lt;script&gt;", html);
        Assert.DoesNotContain("value=\"\"><", html);
    }

    [Fact]
    public void ThePageNamesTheProvider()
    {
        var html = ConsentPage.Render("Fake", "mail-mcp", "http://localhost:8765/callback", [], "antiforgery", "token");

        Assert.Contains("read</strong> your Fake mailbox", html);
        Assert.Contains("sign in with Fake", html);
        Assert.DoesNotContain("Seznam", html);
    }
}
