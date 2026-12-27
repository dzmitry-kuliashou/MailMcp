using MailMcp.Email.OAuth;
using MailMcp.Email.Seznam;

namespace MailMcp.Tests.Unit.OAuth;

public class AuthorizeUrlTests
{
    private const string SeznamUrl =
        "https://login.seznam.cz/api/v1/oauth/auth?client_id=client-id" +
        "&redirect_uri=http%3A%2F%2F127.0.0.1%3A47321%2Fcallback%2F&response_type=code&scope=identity%2Cemail" +
        "&state=state-value&code_challenge=challenge-value&code_challenge_method=S256";

    [Fact]
    public void BuildAuthorizeUrl_ForSeznam_IsExact()
    {
        var url = LoginFlow.BuildAuthorizeUrl(Seznam().OAuth, "state-value", "challenge-value");

        Assert.Equal(SeznamUrl, url.AbsoluteUri);
    }

    [Fact]
    public void BuildAuthorizeUrl_AppendsProviderParametersInOrderAndEscaped()
    {
        var descriptor = Seznam().OAuth with
        {
            AuthorizeParameters = [new("access_type", "offline"), new("prompt", "select account&consent")],
        };

        var url = LoginFlow.BuildAuthorizeUrl(descriptor, "state-value", "challenge-value");

        Assert.Equal(SeznamUrl + "&access_type=offline&prompt=select%20account%26consent", url.AbsoluteUri);
    }

    private static SeznamMailProvider Seznam() =>
        new(new HttpClient(), new SeznamOptions { ClientId = "client-id", ClientSecret = "client-secret" });
}
