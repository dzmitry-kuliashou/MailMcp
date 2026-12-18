namespace MailMcp.Email.Search;

public sealed record MailMessageSummary(
    string Id,
    string Folder,
    string From,
    IReadOnlyList<string> To,
    string Subject,
    DateTimeOffset? Date,
    bool IsRead,
    bool HasAttachments);
