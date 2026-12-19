namespace MailMcp.Email.Messages;

public interface IMailMessageService
{
    Task<MailMessageContent> ReadAsync(string? folder, string? id, CancellationToken cancellationToken);
}
