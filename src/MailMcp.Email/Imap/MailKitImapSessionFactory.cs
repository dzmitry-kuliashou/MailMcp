using Microsoft.Extensions.Logging;
using MailMcp.Email.Abstractions;
using MailMcp.Email.Configuration;
using MailMcp.Email.Providers;

namespace MailMcp.Email.Imap;

internal sealed class MailKitImapSessionFactory(MailSettings settings, IMailProvider mailProvider, IImapAuthenticator authenticator, ILogger<MailKitImapSession> logger) : IImapSessionFactory
{
    public IImapSession CreateSession() => new MailKitImapSession(settings, mailProvider, authenticator, logger);
}
