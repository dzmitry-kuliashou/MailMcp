using System.Globalization;
using MailMcp.Email.Abstractions;
using MailMcp.Email.Configuration;
using MailMcp.Email.Errors;

namespace MailMcp.Email.Messages;

internal sealed class MailAttachmentService(IImapConnection connection, MailSettings settings) : IMailAttachmentService
{
    public async Task<MailAttachmentContent> GetAsync(
        string? folder,
        string? emailId,
        string? attachmentId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(folder))
        {
            throw new MailArgumentException("folder must not be empty.");
        }

        if (!uint.TryParse(emailId, NumberStyles.None, CultureInfo.InvariantCulture, out var uid) || uid == 0)
        {
            throw new MailArgumentException("email_id must be a message id returned by search_emails.");
        }

        if (!AttachmentIds.TryParse(attachmentId, out var partSpecifier))
        {
            throw new MailArgumentException("attachment_id must be an attachment id returned by read_email.");
        }

        var attachment = await connection.RunAsync(
            (session, token) => session.FetchAttachmentAsync(folder, uid, partSpecifier, settings.MaxAttachmentBytes, token),
            cancellationToken);

        return attachment ?? throw new MailAccessException(MailAccessErrorKind.MessageNotFound, folder, emailId);
    }
}
