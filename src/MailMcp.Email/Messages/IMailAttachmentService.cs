namespace MailMcp.Email.Messages;

public interface IMailAttachmentService
{
    Task<MailAttachmentContent> GetAsync(string? folder, string? emailId, string? attachmentId, CancellationToken cancellationToken);
}
