using MailKit.Net.Imap;
using MailKit.Security;
using MailMcp.Email.Abstractions;

namespace MailMcp.Email.Imap;

// No refresh on failure: the caller owns the token, so it has to obtain a new one itself.
internal sealed class RequestImapAuthenticator(MailRequestIdentity identity) : IImapAuthenticator
{
    public Task AuthenticateAsync(ImapClient client, CancellationToken cancellationToken) =>
        client.AuthenticateAsync(new SaslMechanismOAuth2(identity.Username, identity.AccessToken), cancellationToken);
}
