using MailMcp.Email.Abstractions;
using MailMcp.Email.Errors;

namespace MailMcp.Http;

/// <summary>What an access token of this server says about the mailbox behind it.</summary>
public static class TokenClaims
{
    public const string Username = "sub";

    public const string SeznamAccessToken = "seznam_at";

    public static MailRequestIdentity ReadIdentity(IServiceProvider services)
    {
        var user = services.GetRequiredService<IHttpContextAccessor>().HttpContext?.User;
        return user?.FindFirst(Username)?.Value is { } username && user.FindFirst(SeznamAccessToken)?.Value is { } token
            ? new MailRequestIdentity(username, token)
            : throw new MailAccessException(MailAccessErrorKind.AuthenticationFailed);
    }
}
