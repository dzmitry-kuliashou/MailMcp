namespace MailMcp.Email.Messages;

public sealed record MailAttachmentContent(string? FileName, string ContentType, byte[] Content);
