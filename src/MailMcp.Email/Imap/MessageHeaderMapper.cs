using MailKit;
using MimeKit;
using MailMcp.Email.Messages;

namespace MailMcp.Email.Imap;

internal static class MessageHeaderMapper
{
    public static MessageHeaders Map(Envelope? envelope) => new(
        MapAddresses(envelope?.From).FirstOrDefault(),
        MapAddresses(envelope?.To),
        MapAddresses(envelope?.Cc),
        envelope?.Subject ?? string.Empty,
        envelope?.Date);

    private static List<MailAddressInfo> MapAddresses(InternetAddressList? addresses) =>
        addresses?.Mailboxes
            .Where(mailbox => !string.IsNullOrWhiteSpace(mailbox.Address))
            .Select(mailbox => new MailAddressInfo(
                string.IsNullOrWhiteSpace(mailbox.Name) ? null : mailbox.Name,
                mailbox.Address))
            .ToList() ?? [];
}

internal sealed record MessageHeaders(
    MailAddressInfo? From,
    IReadOnlyList<MailAddressInfo> To,
    IReadOnlyList<MailAddressInfo> Cc,
    string Subject,
    DateTimeOffset? Date);
