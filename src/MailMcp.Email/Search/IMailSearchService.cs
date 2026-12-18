namespace MailMcp.Email.Search;

public interface IMailSearchService
{
    Task<MailSearchPage> SearchAsync(string? folder, MailSearchCriteria criteria, int? limit, int offset, CancellationToken cancellationToken);
}
