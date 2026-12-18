using MailKit.Search;
using MailMcp.Email.Search;

namespace MailMcp.Email.Imap;

internal static class MailKitSearchQueryBuilder
{
    public static SearchQuery Build(MailSearchCriteria criteria)
    {
        ArgumentNullException.ThrowIfNull(criteria);

        SearchQuery? query = null;

        if (!string.IsNullOrWhiteSpace(criteria.From))
        {
            query = And(query, SearchQuery.FromContains(criteria.From));
        }

        if (!string.IsNullOrWhiteSpace(criteria.To))
        {
            query = And(query, SearchQuery.ToContains(criteria.To));
        }

        if (!string.IsNullOrWhiteSpace(criteria.Subject))
        {
            query = And(query, SearchQuery.SubjectContains(criteria.Subject));
        }

        if (!string.IsNullOrWhiteSpace(criteria.Text))
        {
            query = And(query, SearchQuery.MessageContains(criteria.Text));
        }

        if (criteria.After is { } after)
        {
            query = And(query, SearchQuery.DeliveredAfter(after.ToDateTime(TimeOnly.MinValue)));
        }

        if (criteria.Before is { } before)
        {
            query = And(query, SearchQuery.DeliveredBefore(before.ToDateTime(TimeOnly.MinValue)));
        }

        if (criteria.UnreadOnly)
        {
            query = And(query, SearchQuery.NotSeen);
        }

        return query ?? SearchQuery.All;
    }

    private static SearchQuery And(SearchQuery? current, SearchQuery next) => current is null ? next : current.And(next);
}
