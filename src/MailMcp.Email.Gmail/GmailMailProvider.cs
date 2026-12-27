using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using MailMcp.Email.Errors;
using MailMcp.Email.Providers;

namespace MailMcp.Email.Gmail;

internal sealed class GmailMailProvider(HttpClient httpClient, GmailOptions options) : IMailProvider
{
    private const string MailScope = "https://mail.google.com/";

    private static readonly Uri UserInfoUri = new("https://openidconnect.googleapis.com/v1/userinfo");

    public string Name => "gmail";

    public string DisplayName => "Gmail";

    public ImapEndpoint ImapEndpoint { get; } = new("imap.gmail.com", 993);

    public OAuthDescriptor OAuth { get; } = new(
        new Uri("https://accounts.google.com/o/oauth2/v2/auth"),
        new Uri("https://oauth2.googleapis.com/token"),
        new Uri("https://oauth2.googleapis.com/revoke"),
        new Uri("http://127.0.0.1:47322/callback/"),
        ["openid", "email", MailScope],
        " ",
        options.ClientId ?? string.Empty,
        options.ClientSecret ?? string.Empty)
    {
        // Without both, Google issues no refresh token on a repeated sign-in.
        AuthorizeParameters = [new("access_type", "offline"), new("prompt", "consent")],
        RevocationFormat = RevocationFormat.FormTokenOnly,
        RequiredScope = MailScope,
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
