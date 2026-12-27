using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Mime;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MailMcp.Email.Errors;
using MailMcp.Email.Providers;

namespace MailMcp.Email.OAuth;

public sealed record OAuthTokens(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt);

public sealed class OAuthTokenClient(
    HttpClient httpClient,
    OAuthDescriptor descriptor,
    string clientId,
    string clientSecret,
    TimeProvider timeProvider)
{
    private const int DefaultExpiresInSeconds = 3600;

    public Task<OAuthTokens> ExchangeCodeAsync(string code, string codeVerifier, CancellationToken cancellationToken) =>
        PostAsync(
            new Dictionary<string, string>
            {
                ["grant_type"] = "authorization_code",
                ["code"] = code,
                ["code_verifier"] = codeVerifier,
                ["redirect_uri"] = descriptor.RedirectUri.AbsoluteUri,
                ["client_id"] = clientId,
                ["client_secret"] = clientSecret,
            },
            fallbackRefreshToken: null,
            requiredScope: descriptor.RequiredScope,
            cancellationToken);

    public Task<OAuthTokens> RefreshAsync(string refreshToken, CancellationToken cancellationToken) =>
        PostAsync(
            new Dictionary<string, string>
            {
                ["grant_type"] = "refresh_token",
                ["refresh_token"] = refreshToken,
                ["client_id"] = clientId,
                ["client_secret"] = clientSecret,
            },
            fallbackRefreshToken: refreshToken,
            requiredScope: null,
            cancellationToken);

    public async Task RevokeAsync(
        string accessToken,
        string token,
        string tokenTypeHint,
        CancellationToken cancellationToken)
    {
        using var request = descriptor.RevocationFormat switch
        {
            RevocationFormat.JsonWithBearer => JsonRevocation(accessToken, token, tokenTypeHint),
            RevocationFormat.FormTokenOnly => FormRevocation(token),
            _ => throw new InvalidOperationException($"Unknown revocation format: {descriptor.RevocationFormat}."),
        };

        using var response = await SendAsync(request, cancellationToken);
        EnsureSuccess(response);
    }

    private HttpRequestMessage JsonRevocation(string accessToken, string token, string tokenTypeHint)
    {
        var json = JsonSerializer.Serialize(new Dictionary<string, string>
        {
            ["token_type_hint"] = tokenTypeHint,
            ["token"] = token,
        });
        var request = new HttpRequestMessage(HttpMethod.Post, descriptor.RevocationUri)
        {
            Content = new StringContent(json, Encoding.UTF8, MediaTypeNames.Application.Json),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("bearer", accessToken);
        return request;
    }

    private HttpRequestMessage FormRevocation(string token) =>
        new(HttpMethod.Post, descriptor.RevocationUri)
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["token"] = token }),
        };

    private async Task<OAuthTokens> PostAsync(
        Dictionary<string, string> form,
        string? fallbackRefreshToken,
        string? requiredScope,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, descriptor.TokenUri)
        {
            Content = new FormUrlEncodedContent(form),
        };
        using var response = await SendAsync(request, cancellationToken);
        EnsureSuccess(response);

        TokenResponse? body;
        try
        {
            body = await response.Content.ReadFromJsonAsync<TokenResponse>(cancellationToken);
        }
        catch (JsonException)
        {
            throw new MailAccessException(MailAccessErrorKind.ConnectionFailed);
        }

        // Before the refresh token check, so that a partial grant is always reported as one.
        if (body is not null && requiredScope is not null
            && body.Scope?.Split(' ').Contains(requiredScope, StringComparer.Ordinal) != true)
        {
            throw new MailAccessException(MailAccessErrorKind.MailScopeNotGranted);
        }

        var refreshToken = body?.RefreshToken ?? fallbackRefreshToken;
        if (body is null || string.IsNullOrEmpty(body.AccessToken) || string.IsNullOrEmpty(refreshToken))
        {
            throw new MailAccessException(MailAccessErrorKind.ConnectionFailed);
        }

        var expiresIn = body.ExpiresIn ?? DefaultExpiresInSeconds;
        return new OAuthTokens(body.AccessToken, refreshToken, timeProvider.GetUtcNow().AddSeconds(expiresIn));
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        try
        {
            return await httpClient.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException)
        {
            throw new MailAccessException(MailAccessErrorKind.ConnectionFailed);
        }
    }

    private static void EnsureSuccess(HttpResponseMessage response)
    {
        if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized)
        {
            throw new MailAccessException(MailAccessErrorKind.AuthorizationRequired);
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new MailAccessException(MailAccessErrorKind.ConnectionFailed);
        }
    }

    private sealed record TokenResponse(
        [property: JsonPropertyName("access_token")] string? AccessToken,
        [property: JsonPropertyName("refresh_token")] string? RefreshToken,
        [property: JsonPropertyName("expires_in")] int? ExpiresIn,
        [property: JsonPropertyName("scope")] string? Scope);
}
