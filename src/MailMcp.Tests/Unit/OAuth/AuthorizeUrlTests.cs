using MailMcp.Email.Gmail;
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
    public void BuildAuthorizeUrl_ForGmail_IsExact()
    {
        var gmail = new GmailMailProvider(
            new HttpClient(), new GmailOptions { ClientId = "client-id", ClientSecret = "client-secret" });

        var url = LoginFlow.BuildAuthorizeUrl(gmail.OAuth, "state-value", "challenge-value");

        Assert.Equal(
            "https://accounts.google.com/o/oauth2/v2/auth?client_id=client-id" +
            "&redirect_uri=http%3A%2F%2F127.0.0.1%3A47322%2Fcallback%2F&response_type=code" +
            "&scope=openid%20email%20https%3A%2F%2Fmail.google.com%2F" +
            "&state=state-value&code_challenge=challenge-value&code_challenge_method=S256" +
            "&access_type=offline&prompt=consent",
            url.AbsoluteUri);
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
