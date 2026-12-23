using MailKit.Net.Imap;

namespace MailMcp.Email.Imap;

internal interface IImapClientFactory
{
    ImapClient Create();
}

internal sealed class ImapClientFactory : IImapClientFactory
{
    public ImapClient Create() => new();
}
