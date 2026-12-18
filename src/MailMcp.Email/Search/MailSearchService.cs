using MailMcp.Email.Abstractions;
using MailMcp.Email.Configuration;
using MailMcp.Email.Errors;

namespace MailMcp.Email.Search;

internal sealed class MailSearchService(IImapConnection connection, MailSettings settings) : IMailSearchService
{
    private const string DefaultFolder = "INBOX";
    private const int DefaultLimit = 20;

    public Task<MailSearchPage> SearchAsync(string? folder, MailSearchCriteria criteria, int? limit, int offset, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        if (limit is <= 0)
        {
            throw new MailSearchArgumentException("limit must be greater than 0.");
        }

        if (offset < 0)
        {
            throw new MailSearchArgumentException("offset must not be negative.");
        }

        if (criteria.After > criteria.Before)
        {
            throw new MailSearchArgumentException("after must not be later than before.");
        }

        var folderName = string.IsNullOrWhiteSpace(folder) ? DefaultFolder : folder;
        var effectiveLimit = Math.Min(limit ?? DefaultLimit, settings.MaxPageSize);

        return connection.RunAsync(
            (session, token) => session.SearchMessagesAsync(folderName, criteria, offset, effectiveLimit, token),
            cancellationToken);
    }
}
