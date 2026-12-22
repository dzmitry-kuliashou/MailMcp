using System.Security.Claims;
using OpenIddict.Abstractions;
using MailMcp.Email.Abstractions;
using MailMcp.Email.Errors;
using MailMcp.Email.OAuth;
using MailMcp.Email.Providers;

namespace MailMcp.Http.Tokens;

/// <summary>What an access token of this server says about the mailbox behind it.</summary>
public static class TokenClaims
{
    public const string Username = "sub";

    public const string Provider = "mail_provider";

    public const string AccessToken = "mail_at";

    // Only the code and the refresh token carry these two; the access token never does.
    public const string RefreshToken = "mail_rt";

    public const string ExpiresAt = "mail_exp";

    /// <summary>Puts the provider's tokens into a principal and decides which claims the access token carries.</summary>
    public static void SetProviderTokens(ClaimsPrincipal principal, OAuthTokens tokens)
    {
        principal.SetClaim(AccessToken, tokens.AccessToken)
            .SetClaim(RefreshToken, tokens.RefreshToken)
            .SetClaim(ExpiresAt, tokens.ExpiresAt.ToUnixTimeSeconds());
        // The subject always reaches the access token; of the rest only the provider name and access token do.
        principal.SetDestinations(claim => claim.Type is Provider or AccessToken
            ? [OpenIddictConstants.Destinations.AccessToken]
            : []);
    }

    public static MailRequestIdentity ReadIdentity(IServiceProvider services)
    {
        var user = services.GetRequiredService<IHttpContextAccessor>().HttpContext?.User;
        // Servers for different providers may share keys, and a token must not reach the other one's mail server.
        return user?.FindFirst(Provider)?.Value == services.GetRequiredService<IMailProvider>().Name
            && user.FindFirst(Username)?.Value is { } username
            && user.FindFirst(AccessToken)?.Value is { } token
                ? new MailRequestIdentity(username, token)
                : throw new MailAccessException(MailAccessErrorKind.AuthenticationFailed);
    }
}
