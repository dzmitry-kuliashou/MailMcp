namespace MailMcp.Email.Search;

public sealed record MailSearchCriteria(
    string? From = null,
    string? To = null,
    string? Subject = null,
    string? Text = null,
    DateOnly? After = null,
    DateOnly? Before = null,
    bool UnreadOnly = false);
