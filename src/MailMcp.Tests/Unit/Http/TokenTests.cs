using System.Net;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using MailMcp.Http.Tokens;

namespace MailMcp.Tests.Unit.Http;

public class TokenTests
{
    [Fact]
    public async Task TheAccessTokenNeverCarriesTheProvidersRefreshToken()
    {
        await using var server = await SignInServer.StartAsync();

        var tokens = await server.SignInAsync();

        var access = await ReadClaimsAsync(server, Text(tokens, "access_token"));
        Assert.Contains(access, claim => claim.Type == TokenClaims.Username && claim.Value == "user@example.test");
        Assert.Contains(access, claim => claim.Type == TokenClaims.AccessToken && claim.Value == "provider-access-1");
        Assert.DoesNotContain(access, claim => claim.Type == TokenClaims.RefreshToken);
        Assert.DoesNotContain(access, claim => claim.Value.Contains("provider-refresh"));
        // The same reading does find it in the refresh token, so the absence above means something.
        var refresh = await ReadClaimsAsync(server, Text(tokens, "refresh_token"));
        Assert.Contains(refresh, claim => claim.Type == TokenClaims.RefreshToken && claim.Value == "provider-refresh-1");
    }

    [Fact]
    public async Task TheAccessTokenExpiresNoLaterThanTheProviders()
    {
        await using var server = await SignInServer.StartAsync();
        server.Provider.Respond = _ => StubProviderEndpoints.Tokens("provider-access-1", "provider-refresh-1", 600);

        var tokens = await server.SignInAsync();
        // The provider's expiry was set during the sign-in, so this is no earlier.
        var latest = DateTime.UtcNow.AddSeconds(600);

        Assert.InRange(tokens.GetProperty("expires_in").GetInt32(), 540, 600);
        var jwt = await ReadTokenAsync(server, Text(tokens, "access_token"));
        Assert.True(((JsonWebToken)jwt.SecurityToken).ValidTo <= latest);
    }

    [Fact]
    public async Task ARefreshCarriesTheProvidersRotatedRefreshToken()
    {
        await using var server = await SignInServer.StartAsync();
        var first = await server.SignInAsync();
        server.Provider.Respond = _ => StubProviderEndpoints.Tokens("provider-access-2", "provider-refresh-2");

        var (status, second) = await server.RefreshAsync(Text(first, "refresh_token"));
        await server.RefreshAsync(Text(second, "refresh_token"));

        Assert.Equal(HttpStatusCode.OK, status);
        var access = await ReadClaimsAsync(server, Text(second, "access_token"));
        Assert.Contains(access, claim => claim.Type == TokenClaims.AccessToken && claim.Value == "provider-access-2");
        Assert.Contains("refresh_token=provider-refresh-2", server.Provider.Calls[^1].Body);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized, HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.InternalServerError, HttpStatusCode.ServiceUnavailable)]
    [InlineData(null, HttpStatusCode.ServiceUnavailable)]
    public async Task OnlyARejectedRefreshIsAnInvalidGrant(HttpStatusCode? provider, HttpStatusCode expected)
    {
        await using var server = await SignInServer.StartAsync();
        var tokens = await server.SignInAsync();
        server.Provider.Respond = _ => Answer(provider);

        var (status, body) = await server.RefreshAsync(Text(tokens, "refresh_token"));

        Assert.Equal(expected, status);
        if (expected == HttpStatusCode.BadRequest)
        {
            Assert.Equal("invalid_grant", Text(body, "error"));
        }
    }

    [Fact]
    public async Task ARefreshTokenNeverReachesAnotherProvider()
    {
        var keys = SignInServer.NewKeys();
        await using var issuer = await SignInServer.StartAsync("fake", keys);
        await using var other = await SignInServer.StartAsync("other", keys);
        await using var twin = await SignInServer.StartAsync("fake", keys);
        var tokens = await issuer.SignInAsync();

        var (status, body) = await other.RefreshAsync(Text(tokens, "refresh_token"));
        var (revoked, _) = await other.RevokeAsync(Text(tokens, "refresh_token"));

        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Equal("invalid_grant", Text(body, "error"));
        Assert.Equal(HttpStatusCode.OK, revoked);
        Assert.Empty(other.Provider.Calls);
        // A server of the same provider accepts it, so the other one refused it for its provider.
        var (accepted, _) = await twin.RefreshAsync(Text(tokens, "refresh_token"));
        Assert.Equal(HttpStatusCode.OK, accepted);
    }

    [Fact]
    public async Task RevokingARefreshTokenRevokesItAtTheProvider()
    {
        await using var server = await SignInServer.StartAsync();
        var tokens = await server.SignInAsync();
        server.Provider.Calls.Clear();
        server.Provider.Respond = _ => StubProviderEndpoints.Tokens("provider-access-2", "provider-refresh-2");

        var (status, _) = await server.RevokeAsync(Text(tokens, "refresh_token"));

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(["/oauth/token", "/oauth/revoke"], server.Provider.Calls.Select(call => call.Path));
        Assert.Equal("provider-access-2", server.Provider.Calls[1].Bearer);
        Assert.Contains("\"token\":\"provider-refresh-2\"", server.Provider.Calls[1].Body);
        Assert.Contains("\"token_type_hint\":\"refresh_token\"", server.Provider.Calls[1].Body);
    }

    [Fact]
    public async Task RevokingAnAccessTokenRevokesOnlyTheProvidersAccessToken()
    {
        await using var server = await SignInServer.StartAsync();
        var tokens = await server.SignInAsync();
        server.Provider.Calls.Clear();

        var (status, _) = await server.RevokeAsync(Text(tokens, "access_token"));

        Assert.Equal(HttpStatusCode.OK, status);
        var call = Assert.Single(server.Provider.Calls);
        Assert.Equal("/oauth/revoke", call.Path);
        Assert.Contains("\"token_type_hint\":\"access_token\"", call.Body);
        Assert.Contains("\"token\":\"provider-access-1\"", call.Body);
        Assert.DoesNotContain("provider-refresh", call.Body);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(null)]
    public async Task ARevocationTheProviderDidNotDoIsReported(HttpStatusCode? provider)
    {
        await using var server = await SignInServer.StartAsync();
        var tokens = await server.SignInAsync();
        // The refresh works and the revocation call itself fails.
        server.Provider.Respond = call => call.Path == "/oauth/revoke"
            ? Answer(provider)
            : StubProviderEndpoints.Tokens("provider-access-2", "provider-refresh-2");

        var (status, body) = await server.RevokeAsync(Text(tokens, "refresh_token"));

        Assert.NotEqual(HttpStatusCode.OK, status);
        Assert.Equal("temporarily_unavailable", Text(body, "error"));
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(null)]
    public async Task ARefreshThatFailsDuringRevocationIsReported(HttpStatusCode? provider)
    {
        await using var server = await SignInServer.StartAsync();
        var tokens = await server.SignInAsync();
        server.Provider.Calls.Clear();
        server.Provider.Respond = _ => Answer(provider);

        var (status, body) = await server.RevokeAsync(Text(tokens, "refresh_token"));

        Assert.NotEqual(HttpStatusCode.OK, status);
        Assert.Equal("temporarily_unavailable", Text(body, "error"));
        Assert.Equal("/oauth/token", Assert.Single(server.Provider.Calls).Path);
    }

    [Fact]
    public async Task RevokingATokenTheProviderNoLongerAcceptsSucceeds()
    {
        await using var server = await SignInServer.StartAsync();
        var tokens = await server.SignInAsync();
        server.Provider.Respond = _ => Answer(HttpStatusCode.BadRequest);

        var (status, _) = await server.RevokeAsync(Text(tokens, "refresh_token"));

        Assert.Equal(HttpStatusCode.OK, status);
    }

    // What the provider answers for an access token once its refresh token is revoked.
    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    public async Task RevokingAnAccessTokenThatNoLongerWorksSucceeds(HttpStatusCode provider)
    {
        await using var server = await SignInServer.StartAsync();
        var tokens = await server.SignInAsync();
        server.Provider.Respond = _ => Answer(provider);

        var (status, _) = await server.RevokeAsync(Text(tokens, "access_token"));

        Assert.Equal(HttpStatusCode.OK, status);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(null)]
    public async Task AFailedAccessTokenRevocationIsReported(HttpStatusCode? provider)
    {
        await using var server = await SignInServer.StartAsync();
        var tokens = await server.SignInAsync();
        server.Provider.Respond = _ => Answer(provider);

        var (status, body) = await server.RevokeAsync(Text(tokens, "access_token"));

        Assert.NotEqual(HttpStatusCode.OK, status);
        Assert.Equal("temporarily_unavailable", Text(body, "error"));
    }

    [Fact]
    public async Task NoTokenIsLogged()
    {
        await using var server = await SignInServer.StartAsync();
        var first = await server.SignInAsync();
        var (_, second) = await server.RefreshAsync(Text(first, "refresh_token"));
        await server.RevokeAsync(Text(second, "refresh_token"));
        server.Provider.Respond = _ => Answer(HttpStatusCode.InternalServerError);
        await server.RefreshAsync(Text(second, "refresh_token"));
        await server.RevokeAsync(Text(second, "access_token"));

        var log = string.Join('\n', server.Log.Lines);

        // The requests themselves were logged, not only the startup.
        Assert.Contains("token request was successfully extracted", log);
        Assert.Contains("revocation request was successfully extracted", log);
        string[] secrets =
        [
            "provider-code", "provider-access", "provider-refresh",
            Text(first, "access_token"), Text(first, "refresh_token"),
            Text(second, "access_token"), Text(second, "refresh_token"),
        ];
        Assert.All(secrets, secret => Assert.DoesNotContain(secret, log));
    }

    private static HttpResponseMessage Answer(HttpStatusCode? status) =>
        status is { } code ? new HttpResponseMessage(code) : throw new TaskCanceledException();

    private static string Text(JsonElement body, string name) => body.GetProperty(name).GetString()!;

    private static async Task<IEnumerable<Claim>> ReadClaimsAsync(SignInServer server, string token) =>
        (await ReadTokenAsync(server, token)).ClaimsIdentity.Claims;

    private static async Task<TokenValidationResult> ReadTokenAsync(SignInServer server, string token)
    {
        var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
        {
            TokenDecryptionKey = new SymmetricSecurityKey(server.Settings.EncryptionKey),
            IssuerSigningKey = new RsaSecurityKey(server.Settings.SigningKey),
            ValidateIssuer = false,
            ValidateAudience = false,
            ValidateLifetime = false,
        });
        Assert.True(result.IsValid, result.Exception?.Message);
        return result;
    }
}
