using System.Net;
using System.Text;
using MailMcp.Email.Errors;
using MailMcp.Email.OAuth;
using MailMcp.Email.Providers;

namespace MailMcp.Tests.Unit.OAuth;

public class OAuthTokenClientTests
{
    private const string ClientId = "client-id";
    private const string ClientSecret = "client-secret-value";

    private static readonly OAuthDescriptor Descriptor = new(
        new Uri("https://login.example.test/auth"),
        new Uri("https://login.example.test/token"),
        new Uri("https://login.example.test/revoke"),
        new Uri("http://127.0.0.1:47321/callback/"),
        ["identity", "email"],
        ",",
        ClientId,
        ClientSecret)
    {
        RevocationFormat = RevocationFormat.JsonWithBearer,
    };

    [Fact]
    public async Task ExchangeCode_PostsCodeAndVerifier_AndReturnsTokens()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Json(HttpStatusCode.OK, """{"access_token":"access-1","refresh_token":"refresh-1","expires_in":3599}"""));
        var client = CreateClient(handler);

        var tokens = await client.ExchangeCodeAsync("the-code", "the-verifier", CancellationToken.None);

        Assert.Equal("access-1", tokens.AccessToken);
        Assert.Equal("refresh-1", tokens.RefreshToken);
        Assert.True(tokens.ExpiresAt > DateTimeOffset.UtcNow.AddSeconds(3500));

        var form = Form(handler.RequestBodies.Single());
        Assert.Equal("authorization_code", form["grant_type"]);
        Assert.Equal("the-code", form["code"]);
        Assert.Equal("the-verifier", form["code_verifier"]);
        Assert.Equal("http://127.0.0.1:47321/callback/", form["redirect_uri"]);
        Assert.Equal(ClientId, form["client_id"]);
        Assert.Equal(ClientSecret, form["client_secret"]);
    }

    [Fact]
    public async Task Refresh_WithRotatedRefreshToken_ReturnsTheNewOne()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Json(HttpStatusCode.OK, """{"access_token":"access-2","refresh_token":"refresh-2","expires_in":3599}"""));
        var client = CreateClient(handler);

        var tokens = await client.RefreshAsync("refresh-1", CancellationToken.None);

        Assert.Equal("access-2", tokens.AccessToken);
        Assert.Equal("refresh-2", tokens.RefreshToken);

        var form = Form(handler.RequestBodies.Single());
        Assert.Equal("refresh_token", form["grant_type"]);
        Assert.Equal("refresh-1", form["refresh_token"]);
    }

    [Fact]
    public async Task Refresh_WithoutRotatedRefreshToken_KeepsTheOldOne()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Json(HttpStatusCode.OK, """{"access_token":"access-2","expires_in":3599}"""));
        var client = CreateClient(handler);

        var tokens = await client.RefreshAsync("refresh-1", CancellationToken.None);

        Assert.Equal("refresh-1", tokens.RefreshToken);
    }

    [Fact]
    public async Task Refresh_WhenRefused_ThrowsAuthorizationRequired_WithoutSecretsInMessage()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Json(HttpStatusCode.BadRequest, """{"status":400,"message":"invalid_grant"}"""));
        var client = CreateClient(handler);

        var exception = await Assert.ThrowsAsync<MailAccessException>(() =>
            client.RefreshAsync("refresh-1", CancellationToken.None));

        Assert.Equal(MailAccessErrorKind.AuthorizationRequired, exception.Kind);
        Assert.DoesNotContain(ClientSecret, exception.Message);
        Assert.DoesNotContain("refresh-1", exception.Message);
    }

    [Fact]
    public async Task Exchange_WhenServerFails_ThrowsConnectionFailed()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Json(HttpStatusCode.InternalServerError, """{"status":500}"""));
        var client = CreateClient(handler);

        var exception = await Assert.ThrowsAsync<MailAccessException>(() =>
            client.ExchangeCodeAsync("the-code", "the-verifier", CancellationToken.None));

        Assert.Equal(MailAccessErrorKind.ConnectionFailed, exception.Kind);
    }

    [Fact]
    public async Task ExchangeCode_WhenTheRequiredScopeIsGranted_ReturnsTokens()
    {
        var client = CreateScopedClient("""{"access_token":"access-1","refresh_token":"refresh-1","scope":"openid mail"}""");

        var tokens = await client.ExchangeCodeAsync("the-code", "the-verifier", CancellationToken.None);

        Assert.Equal("access-1", tokens.AccessToken);
    }

    [Theory]
    [InlineData("""{"access_token":"access-1","refresh_token":"refresh-1"}""")]
    [InlineData("""{"access_token":"access-1","refresh_token":"refresh-1","scope":"openid email"}""")]
    [InlineData("""{"access_token":"access-1","refresh_token":"refresh-1","scope":"openid mail.readonly"}""")]
    [InlineData("""{"access_token":"access-1","scope":"openid"}""")]
    public async Task ExchangeCode_WithoutTheRequiredScope_ThrowsMailScopeNotGranted(string response)
    {
        var client = CreateScopedClient(response);

        var exception = await Assert.ThrowsAsync<MailAccessException>(() =>
            client.ExchangeCodeAsync("the-code", "the-verifier", CancellationToken.None));

        Assert.Equal(MailAccessErrorKind.MailScopeNotGranted, exception.Kind);
    }

    [Fact]
    public async Task Refresh_DoesNotCheckTheRequiredScope()
    {
        var client = CreateScopedClient("""{"access_token":"access-2","scope":"openid"}""");

        var tokens = await client.RefreshAsync("refresh-1", CancellationToken.None);

        Assert.Equal("access-2", tokens.AccessToken);
    }

    [Fact]
    public async Task Revoke_PostsTokenAsJson_WithBearerAuthorization()
    {
        HttpRequestMessage? sent = null;
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            sent = request;
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var client = CreateClient(handler);

        await client.RevokeAsync("access-1", "refresh-1", "refresh_token", CancellationToken.None);

        Assert.NotNull(sent);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal(Descriptor.RevocationUri, sent.RequestUri);
        Assert.Equal("bearer access-1", sent.Headers.Authorization?.ToString());
        Assert.Equal("application/json", sent.Content?.Headers.ContentType?.MediaType);
        Assert.Equal("""{"token_type_hint":"refresh_token","token":"refresh-1"}""", handler.RequestBodies.Single());
    }

    [Fact]
    public async Task Revoke_WithFormTokenOnly_PostsOnlyTheToken_WithoutAuthorization()
    {
        HttpRequestMessage? sent = null;
        var handler = new StubHttpMessageHandler((request, _) =>
        {
            sent = request;
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var client = CreateClient(handler, Descriptor with { RevocationFormat = RevocationFormat.FormTokenOnly });

        await client.RevokeAsync("access-1", "refresh-1", "refresh_token", CancellationToken.None);

        Assert.NotNull(sent);
        Assert.Equal(HttpMethod.Post, sent.Method);
        Assert.Equal(Descriptor.RevocationUri, sent.RequestUri);
        Assert.Null(sent.Headers.Authorization);
        Assert.Equal("application/x-www-form-urlencoded", sent.Content?.Headers.ContentType?.MediaType);
        Assert.Equal("token=refresh-1", handler.RequestBodies.Single());
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, MailAccessErrorKind.AuthorizationRequired)]
    [InlineData(HttpStatusCode.InternalServerError, MailAccessErrorKind.ConnectionFailed)]
    public async Task Revoke_WhenRefused_Throws_WithoutTokensInException(HttpStatusCode status, MailAccessErrorKind kind)
    {
        var handler = new StubHttpMessageHandler((_, _) => Json(status, "{}"));
        var client = CreateClient(handler);

        var exception = await Assert.ThrowsAsync<MailAccessException>(() =>
            client.RevokeAsync("access-1", "refresh-1", "refresh_token", CancellationToken.None));

        Assert.Equal(kind, exception.Kind);
        Assert.DoesNotContain("access-1", exception.ToString());
        Assert.DoesNotContain("refresh-1", exception.ToString());
    }

    private static OAuthTokenClient CreateClient(StubHttpMessageHandler handler, OAuthDescriptor? descriptor = null) =>
        new(new HttpClient(handler), descriptor ?? Descriptor, ClientId, ClientSecret, TimeProvider.System);

    private static OAuthTokenClient CreateScopedClient(string response) =>
        CreateClient(
            new StubHttpMessageHandler((_, _) => Json(HttpStatusCode.OK, response)),
            Descriptor with { RequiredScope = "mail" });

    private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static Dictionary<string, string> Form(string body) =>
        body.Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split('=', 2))
            .ToDictionary(
                pair => Uri.UnescapeDataString(pair[0]),
                pair => Uri.UnescapeDataString(pair[1].Replace('+', ' ')));
}
