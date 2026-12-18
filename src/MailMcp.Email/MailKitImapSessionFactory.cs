using Microsoft.Extensions.Logging;

namespace MailMcp.Email;

internal sealed class MailKitImapSessionFactory(MailSettings settings, ILogger<MailKitImapSession> logger) : IImapSessionFactory
{
    public IImapSession CreateSession() => new MailKitImapSession(settings, logger);
}
