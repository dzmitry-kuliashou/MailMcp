using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using MailMcp.Email.Errors;
using MailMcp.Email.Providers;

namespace MailMcp.Email.Seznam;

internal sealed class SeznamMailProvider(HttpClient httpClient, SeznamOptions options) : IMailProvider
{
    private static readonly Uri UserInfoUri = new("https://login.seznam.cz/api/v1/user");

    public string Name => "seznam";

    public string DisplayName => "Seznam";

    public ImapEndpoint ImapEndpoint { get; } = new("imap.seznam.cz", 993);

    public OAuthDescriptor OAuth { get; } = new(
        new Uri("https://login.seznam.cz/api/v1/oauth/auth"),
        new Uri("https://login.seznam.cz/api/v1/oauth/token"),
        new Uri("https://login.seznam.cz/api/v1/oauth/revoke"),
        new Uri("http://127.0.0.1:47321/callback/"),
        ["identity", "email"],
        ",",
        options.ClientId ?? string.Empty,
        options.ClientSecret ?? string.Empty)
    {
        RevocationFormat = RevocationFormat.JsonWithBearer,
    };

    public async Task<string> GetUsernameAsync(string accessToken, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, UserInfoUri);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

        using var response = await SendAsync(request, cancellationToken);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            throw new MailAccessException(MailAccessErrorKind.AuthorizationRequired);
        }

        if (!response.IsSuccessStatusCode)
        {
            throw new MailAccessException(MailAccessErrorKind.ConnectionFailed);
        }

        UserInfo? user;
        try
        {
            user = await response.Content.ReadFromJsonAsync<UserInfo>(cancellationToken);
        }
        catch (JsonException)
        {
            throw new MailAccessException(MailAccessErrorKind.ConnectionFailed);
        }

        if (user?.Email is not { Length: > 0 } email)
        {
            throw new MailAccessException(MailAccessErrorKind.AuthorizationRequired);
        }

        return email;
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

    private sealed record UserInfo([property: JsonPropertyName("email")] string? Email);
}
