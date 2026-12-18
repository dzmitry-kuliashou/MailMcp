namespace MailMcp.Email.Search;

public sealed record MailSearchPage(int Total, IReadOnlyList<MailMessageSummary> Messages);
