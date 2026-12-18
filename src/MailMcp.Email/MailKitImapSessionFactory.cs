using Microsoft.Extensions.Logging;

namespace SeznamMailMcp.Email;

internal sealed class MailKitImapSessionFactory(SeznamMailSettings settings, ILogger<MailKitImapSession> logger) : IImapSessionFactory
{
    public IImapSession CreateSession() => new MailKitImapSession(settings, logger);
}
