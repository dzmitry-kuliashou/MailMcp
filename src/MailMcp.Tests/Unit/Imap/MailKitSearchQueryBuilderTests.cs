using MailKit.Search;
using MailMcp.Email.Imap;
using MailMcp.Email.Search;

namespace MailMcp.Tests.Unit.Imap;

public class MailKitSearchQueryBuilderTests
{
    [Fact]
    public void Build_WithoutFilters_MatchesAll()
    {
        var query = MailKitSearchQueryBuilder.Build(new MailSearchCriteria());

        Assert.Equal(SearchTerm.All, query.Term);
    }

    [Fact]
    public void Build_WithBlankStrings_IgnoresThem()
    {
        var query = MailKitSearchQueryBuilder.Build(new MailSearchCriteria(From: " ", To: "", Subject: null, Text: "  "));

        Assert.Equal(SearchTerm.All, query.Term);
    }

    [Fact]
    public void Build_WithEveryFilter_AndsAllTerms()
    {
        var criteria = new MailSearchCriteria(
            "from@x.cz", "to@x.cz", "předmět", "text", new DateOnly(2024, 1, 1), new DateOnly(2024, 2, 1), true);

        var terms = Flatten(MailKitSearchQueryBuilder.Build(criteria));

        Assert.Equal(7, terms.Count);
        Assert.Equal("from@x.cz", Assert.IsType<TextSearchQuery>(Single(terms, SearchTerm.FromContains)).Text);
        Assert.Equal("to@x.cz", Assert.IsType<TextSearchQuery>(Single(terms, SearchTerm.ToContains)).Text);
        Assert.Equal("předmět", Assert.IsType<TextSearchQuery>(Single(terms, SearchTerm.SubjectContains)).Text);
        Assert.Equal("text", Assert.IsType<TextSearchQuery>(Single(terms, SearchTerm.MessageContains)).Text);
        Assert.Equal(new DateTime(2024, 1, 1), Assert.IsType<DateSearchQuery>(Single(terms, SearchTerm.DeliveredAfter)).Date);
        Assert.Equal(new DateTime(2024, 2, 1), Assert.IsType<DateSearchQuery>(Single(terms, SearchTerm.DeliveredBefore)).Date);
        Single(terms, SearchTerm.NotSeen);
    }

    [Fact]
    public void Build_WithUnreadOnlyFalse_DoesNotAddNotSeen()
    {
        var terms = Flatten(MailKitSearchQueryBuilder.Build(new MailSearchCriteria(From: "a@x.cz")));

        Assert.DoesNotContain(terms, term => term.Term == SearchTerm.NotSeen);
    }

    private static SearchQuery Single(List<SearchQuery> terms, SearchTerm term) => Assert.Single(terms, candidate => candidate.Term == term);

    private static List<SearchQuery> Flatten(SearchQuery query) => query is BinarySearchQuery { Term: SearchTerm.And } binary
        ? [.. Flatten(binary.Left), .. Flatten(binary.Right)]
        : [query];
}
