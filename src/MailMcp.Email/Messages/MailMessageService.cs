using System.Globalization;
using MailMcp.Email.Abstractions;
using MailMcp.Email.Configuration;
using MailMcp.Email.Errors;

namespace MailMcp.Email.Messages;

internal sealed class MailMessageService(IImapConnection connection, MailSettings settings) : IMailMessageService
{
    public async Task<MailMessageContent> ReadAsync(string? folder, string? id, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            throw new MailArgumentException("folder must not be empty.");
        }

        if (!uint.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var uid) || uid == 0)
        {
            throw new MailArgumentException("id must be a message id returned by search_emails.");
        }

        var message = await connection.RunAsync(
            (session, token) => session.FetchMessageAsync(folder, uid, settings.MaxBodyBytes, token),
            cancellationToken);

        return message ?? throw new MailAccessException(MailAccessErrorKind.MessageNotFound, folder, id);
    }
}
