namespace MailMcp.Email.Search;

internal static class SearchPaging
{
    public static (int Total, IReadOnlyList<uint> PageUids) Page(IReadOnlyCollection<uint> uids, int offset, int limit)
    {
        ArgumentNullException.ThrowIfNull(uids);
        ArgumentOutOfRangeException.ThrowIfNegative(offset);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(limit);

        var page = uids
            .OrderByDescending(uid => uid)
            .Skip(offset)
            .Take(limit)
            .ToArray();

        return (uids.Count, page);
    }
}
