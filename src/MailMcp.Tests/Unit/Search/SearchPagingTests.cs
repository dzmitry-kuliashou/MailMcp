using MailMcp.Email.Search;

namespace MailMcp.Tests.Unit.Search;

public class SearchPagingTests
{
    private static readonly uint[] Uids = [3, 10, 1, 7, 5];

    [Fact]
    public void OrdersUidsDescending()
    {
        var (total, page) = SearchPaging.Page(Uids, 0, 10);

        Assert.Equal(5, total);
        Assert.Equal(new uint[] { 10, 7, 5, 3, 1 }, page);
    }

    [Fact]
    public void ReturnsFirstPage()
    {
        var (total, page) = SearchPaging.Page(Uids, 0, 2);

        Assert.Equal(5, total);
        Assert.Equal(new uint[] { 10, 7 }, page);
    }

    [Fact]
    public void ReturnsMiddlePage()
    {
        var (total, page) = SearchPaging.Page(Uids, 2, 2);

        Assert.Equal(5, total);
        Assert.Equal(new uint[] { 5, 3 }, page);
    }

    [Fact]
    public void ReturnsLastPartialPageWhenLimitExceedsRemainder()
    {
        var (total, page) = SearchPaging.Page(Uids, 4, 3);

        Assert.Equal(5, total);
        Assert.Equal(new uint[] { 1 }, page);
    }

    [Fact]
    public void OffsetEqualToTotalGivesEmptyPageWithTotal()
    {
        var (total, page) = SearchPaging.Page(Uids, 5, 2);

        Assert.Equal(5, total);
        Assert.Empty(page);
    }

    [Fact]
    public void OffsetPastTotalGivesEmptyPageWithTotal()
    {
        var (total, page) = SearchPaging.Page(Uids, 50, 2);

        Assert.Equal(5, total);
        Assert.Empty(page);
    }

    [Fact]
    public void EmptyInputGivesEmptyPage()
    {
        var (total, page) = SearchPaging.Page([], 0, 5);

        Assert.Equal(0, total);
        Assert.Empty(page);
    }
}
