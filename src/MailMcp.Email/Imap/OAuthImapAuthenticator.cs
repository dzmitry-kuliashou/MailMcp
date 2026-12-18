using MailKit.Net.Imap;
using MailKit.Security;
using MailMcp.Email.Errors;
using MailMcp.Email.OAuth;

namespace MailMcp.Email.Imap;

internal sealed class OAuthImapAuthenticator(ITokenStore store, OAuthTokenService tokens) : IImapAuthenticator
{
    public async Task AuthenticateAsync(ImapClient client, CancellationToken cancellationToken)
    {
        var credentials = await store.LoadAsync(cancellationToken)
            ?? throw new MailAccessException(MailAccessErrorKind.AuthorizationRequired);

        var accessToken = await tokens.GetAccessTokenAsync(cancellationToken);
        try
        {
            await client.AuthenticateAsync(new SaslMechanismOAuth2(credentials.Username, accessToken), cancellationToken);
        }
        catch (AuthenticationException)
        {
            var refreshedToken = await tokens.ForceRefreshAsync(cancellationToken);
            await client.AuthenticateAsync(new SaslMechanismOAuth2(credentials.Username, refreshedToken), cancellationToken);
        }
    }
}
