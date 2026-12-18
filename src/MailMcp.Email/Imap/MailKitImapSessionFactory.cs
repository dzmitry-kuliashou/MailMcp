using Microsoft.Extensions.Logging;
using MailMcp.Email.Abstractions;
using MailMcp.Email.Configuration;

namespace MailMcp.Email.Imap;

internal sealed class MailKitImapSessionFactory(MailSettings settings, ILogger<MailKitImapSession> logger) : IImapSessionFactory
{
    public IImapSession CreateSession() => new MailKitImapSession(settings, logger);
}
