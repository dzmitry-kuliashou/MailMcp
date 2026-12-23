using Microsoft.Extensions.Logging;
using MailMcp.Email.Abstractions;
using MailMcp.Email.Configuration;
using MailMcp.Email.Providers;

namespace MailMcp.Email.Imap;

internal sealed class MailKitImapSessionFactory(MailSettings settings, IMailProvider mailProvider, IImapAuthenticator authenticator, IImapClientFactory clientFactory, ILogger<MailKitImapSession> logger) : IImapSessionFactory
{
    public IImapSession CreateSession()
    {
        var client = clientFactory.Create();
        client.Timeout = settings.OperationTimeout * 1000;
        return new MailKitImapSession(client, settings, mailProvider, authenticator, logger);
    }
}
