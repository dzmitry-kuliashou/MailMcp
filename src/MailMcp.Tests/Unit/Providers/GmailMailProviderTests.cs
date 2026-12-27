using System.Net;
using System.Net.Http.Headers;
using System.Text;
using MailMcp.Email.Errors;
using MailMcp.Email.Gmail;
using MailMcp.Email.Providers;

namespace MailMcp.Tests.Unit.Providers;

public class GmailMailProviderTests
{
    [Fact]
    public void Descriptor_HasGoogleValues()
    {
        var provider = new GmailMailProvider(new HttpClient(), Options());

        Assert.Equal("gmail", provider.Name);
        Assert.Equal("Gmail", provider.DisplayName);
        Assert.Equal(new ImapEndpoint("imap.gmail.com", 993), provider.ImapEndpoint);
        var oauth = provider.OAuth;
        Assert.Equal("https://accounts.google.com/o/oauth2/v2/auth", oauth.AuthorizeUri.AbsoluteUri);
        Assert.Equal("https://oauth2.googleapis.com/token", oauth.TokenUri.AbsoluteUri);
        Assert.Equal("https://oauth2.googleapis.com/revoke", oauth.RevocationUri.AbsoluteUri);
        Assert.Equal("http://127.0.0.1:47322/callback/", oauth.RedirectUri.AbsoluteUri);
        Assert.Equal(["openid", "email", "https://mail.google.com/"], oauth.Scopes);
        Assert.Equal(" ", oauth.ScopeSeparator);
        Assert.Equal("client-id", oauth.ClientId);
        Assert.Equal("client-secret", oauth.ClientSecret);
        Assert.Equal([new("access_type", "offline"), new("prompt", "consent")], oauth.AuthorizeParameters);
        Assert.Equal(RevocationFormat.FormTokenOnly, oauth.RevocationFormat);
        Assert.Equal("https://mail.google.com/", oauth.RequiredScope);
    }

    [Fact]
    public async Task GetUsername_ReturnsEmailAndSendsBearerTokenToUserInfo()
    {
        HttpMethod? method = null;
        Uri? uri = null;
        AuthenticationHeaderValue? authorization = null;
        var provider = Provider((request, _) =>
        {
            method = request.Method;
            uri = request.RequestUri;
            authorization = request.Headers.Authorization;
            return Json(HttpStatusCode.OK, """{"sub":"1","email":"user@gmail.com"}""");
        });

        var username = await provider.GetUsernameAsync("access-token-value", CancellationToken.None);

        Assert.Equal("user@gmail.com", username);
        Assert.Equal(HttpMethod.Get, method);
        Assert.Equal("https://openidconnect.googleapis.com/v1/userinfo", uri?.AbsoluteUri);
        Assert.Equal("Bearer", authorization?.Scheme);
        Assert.Equal("access-token-value", authorization?.Parameter);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, """{"error":"invalid_token"}""", MailAccessErrorKind.AuthorizationRequired)]
    [InlineData(HttpStatusCode.Forbidden, """{"error":"forbidden"}""", MailAccessErrorKind.AuthorizationRequired)]
    [InlineData(HttpStatusCode.OK, """{"sub":"1"}""", MailAccessErrorKind.AuthorizationRequired)]
    [InlineData(HttpStatusCode.InternalServerError, """{"error":"server"}""", MailAccessErrorKind.ConnectionFailed)]
    [InlineData(HttpStatusCode.OK, "not json", MailAccessErrorKind.ConnectionFailed)]
    public async Task GetUsername_WhenResponseHasNoUsername_Throws(
        HttpStatusCode status, string body, MailAccessErrorKind expected)
    {
        var provider = Provider((_, _) => Json(status, body));

        var exception = await Assert.ThrowsAsync<MailAccessException>(() =>
            provider.GetUsernameAsync("access-token-value", CancellationToken.None));

        Assert.Equal(expected, exception.Kind);
        Assert.DoesNotContain("access-token-value", exception.Message);
    }

    [Fact]
    public async Task GetUsername_WhenRequestFails_ThrowsConnectionFailed()
    {
        var provider = Provider((_, _) => throw new HttpRequestException("unreachable"));

        var exception = await Assert.ThrowsAsync<MailAccessException>(() =>
            provider.GetUsernameAsync("access-token-value", CancellationToken.None));

        Assert.Equal(MailAccessErrorKind.ConnectionFailed, exception.Kind);
    }

    private static GmailMailProvider Provider(
        Func<HttpRequestMessage, string, HttpResponseMessage> respond) =>
        new(new HttpClient(new StubHttpMessageHandler(respond)), Options());

    private static GmailOptions Options() => new()
    {
        ClientId = "client-id",
        ClientSecret = "client-secret",
    };

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}
