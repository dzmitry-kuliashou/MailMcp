namespace MailMcp.Email.Messages;

public sealed record MailMessageContent(
    string Id,
    string Folder,
    MailAddressInfo? From,
    IReadOnlyList<MailAddressInfo> To,
    IReadOnlyList<MailAddressInfo> Cc,
    string Subject,
    DateTimeOffset? Date,
    string? TextBody,
    string? HtmlBody,
    bool IsRead,
    bool Truncated,
    IReadOnlyList<MailAttachmentInfo> Attachments);

public sealed record MailAddressInfo(string? Name, string Address);

public sealed record MailAttachmentInfo(string Id, string? FileName, string ContentType, long Size);
