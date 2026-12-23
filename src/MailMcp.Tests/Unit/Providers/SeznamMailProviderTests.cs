using System.Net;
using System.Net.Http.Headers;
using System.Text;
using MailMcp.Email.Errors;
using MailMcp.Email.Seznam;

namespace MailMcp.Tests.Unit.Providers;

public class SeznamMailProviderTests
{
    [Fact]
    public async Task GetUsername_ReturnsEmailAndSendsBearerToken()
    {
        AuthenticationHeaderValue? authorization = null;
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            authorization = request.Headers.Authorization;
            return Json(HttpStatusCode.OK, """{"email":"user@seznam.cz","oauth_user_id":"1"}""");
        });
        var provider = new SeznamMailProvider(new HttpClient(handler), Options());

        var username = await provider.GetUsernameAsync("access-token-value", CancellationToken.None);

        Assert.Equal("user@seznam.cz", username);
        Assert.Equal("Bearer", authorization?.Scheme);
        Assert.Equal("access-token-value", authorization?.Parameter);
    }

    [Fact]
    public async Task GetUsername_WhenUnauthorized_ThrowsAuthorizationRequired()
    {
        var provider = new SeznamMailProvider(new HttpClient(new StubHttpMessageHandler((_, _) =>
            Json(HttpStatusCode.Unauthorized, """{"status":401}"""))), Options());

        var exception = await Assert.ThrowsAsync<MailAccessException>(() =>
            provider.GetUsernameAsync("access-token-value", CancellationToken.None));

        Assert.Equal(MailAccessErrorKind.AuthorizationRequired, exception.Kind);
        Assert.DoesNotContain("access-token-value", exception.Message);
    }

    [Fact]
    public async Task GetUsername_WhenEmailIsMissing_ThrowsAuthorizationRequired()
    {
        var provider = new SeznamMailProvider(new HttpClient(new StubHttpMessageHandler((_, _) =>
            Json(HttpStatusCode.OK, """{"oauth_user_id":"1"}"""))), Options());

        var exception = await Assert.ThrowsAsync<MailAccessException>(() =>
            provider.GetUsernameAsync("access-token-value", CancellationToken.None));

        Assert.Equal(MailAccessErrorKind.AuthorizationRequired, exception.Kind);
    }

    [Fact]
    public async Task GetUsername_WhenServerFails_ThrowsConnectionFailed()
    {
        var provider = new SeznamMailProvider(new HttpClient(new StubHttpMessageHandler((_, _) =>
            Json(HttpStatusCode.InternalServerError, """{"status":500}"""))), Options());

        var exception = await Assert.ThrowsAsync<MailAccessException>(() =>
            provider.GetUsernameAsync("access-token-value", CancellationToken.None));

        Assert.Equal(MailAccessErrorKind.ConnectionFailed, exception.Kind);
    }

    private static SeznamOptions Options() => new()
    {
        ClientId = "client-id",
        ClientSecret = "client-secret",
    };

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}
