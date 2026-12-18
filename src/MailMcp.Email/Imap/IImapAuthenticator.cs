using MailKit.Net.Imap;

namespace MailMcp.Email.Imap;

internal interface IImapAuthenticator
{
    Task AuthenticateAsync(ImapClient client, CancellationToken cancellationToken);
}
