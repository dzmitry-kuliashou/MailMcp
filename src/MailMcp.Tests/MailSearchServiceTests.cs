using MailMcp.Email.Configuration;
using MailMcp.Email.Errors;
using MailMcp.Email.Imap;
using MailMcp.Email.Search;

namespace MailMcp.Tests;

public class MailSearchServiceTests
{
    private static readonly MailSearchCriteria NoFilters = new();

    [Fact]
    public async Task SearchAsync_WithoutLimit_UsesDefaultOf20()
    {
        var factory = new FakeImapSessionFactory();
        var service = CreateService(factory, out var connection);
        await using var _ = connection;

        await service.SearchAsync("INBOX", NoFilters, null, 0, CancellationToken.None);

        Assert.Equal(20, factory.Sessions.Single().SearchRequests.Single().Limit);
    }

    [Fact]
    public async Task SearchAsync_WithoutLimitAndSmallMaxPageSize_UsesMaxPageSize()
    {
        var factory = new FakeImapSessionFactory();
        var service = CreateService(factory, out var connection, maxPageSize: 5);
        await using var _ = connection;

        await service.SearchAsync("INBOX", NoFilters, null, 0, CancellationToken.None);

        Assert.Equal(5, factory.Sessions.Single().SearchRequests.Single().Limit);
    }

    [Fact]
    public async Task SearchAsync_WithLimitAboveCap_ClampsToMaxPageSize()
    {
        var factory = new FakeImapSessionFactory();
        var service = CreateService(factory, out var connection, maxPageSize: 100);
        await using var _ = connection;

        await service.SearchAsync("INBOX", NoFilters, 500, 0, CancellationToken.None);

        Assert.Equal(100, factory.Sessions.Single().SearchRequests.Single().Limit);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public async Task SearchAsync_WithNonPositiveLimit_ThrowsAndSkipsSession(int limit)
    {
        var factory = new FakeImapSessionFactory();
        var service = CreateService(factory, out var connection);
        await using var _ = connection;

        await Assert.ThrowsAsync<MailSearchArgumentException>(
            () => service.SearchAsync("INBOX", NoFilters, limit, 0, CancellationToken.None));

        Assert.Empty(factory.Sessions);
    }

    [Fact]
    public async Task SearchAsync_WithNegativeOffset_ThrowsAndSkipsSession()
    {
        var factory = new FakeImapSessionFactory();
        var service = CreateService(factory, out var connection);
        await using var _ = connection;

        await Assert.ThrowsAsync<MailSearchArgumentException>(
            () => service.SearchAsync("INBOX", NoFilters, 10, -1, CancellationToken.None));

        Assert.Empty(factory.Sessions);
    }

    [Fact]
    public async Task SearchAsync_WithOffsetPastEnd_ReturnsEmptyPageWithTotal()
    {
        var factory = new FakeImapSessionFactory { SearchMessages = [Message(1), Message(2), Message(3)] };
        var service = CreateService(factory, out var connection);
        await using var _ = connection;

        var page = await service.SearchAsync("INBOX", NoFilters, 10, 10, CancellationToken.None);

        Assert.Equal(3, page.Total);
        Assert.Empty(page.Messages);
    }

    [Fact]
    public async Task SearchAsync_ReturnsNewestFirstPage()
    {
        var factory = new FakeImapSessionFactory { SearchMessages = [Message(1), Message(3), Message(2)] };
        var service = CreateService(factory, out var connection);
        await using var _ = connection;

        var page = await service.SearchAsync("INBOX", NoFilters, 2, 0, CancellationToken.None);

        Assert.Equal(3, page.Total);
        Assert.Equal(["3", "2"], page.Messages.Select(message => message.Id));
    }

    [Fact]
    public async Task SearchAsync_WithAfterLaterThanBefore_ThrowsAndSkipsSession()
    {
        var factory = new FakeImapSessionFactory();
        var service = CreateService(factory, out var connection);
        await using var _ = connection;
        var criteria = new MailSearchCriteria(After: new DateOnly(2024, 5, 2), Before: new DateOnly(2024, 5, 1));

        await Assert.ThrowsAsync<MailSearchArgumentException>(
            () => service.SearchAsync("INBOX", criteria, 10, 0, CancellationToken.None));

        Assert.Empty(factory.Sessions);
    }

    [Fact]
    public async Task SearchAsync_WithAfterEqualToBefore_IsAllowed()
    {
        var factory = new FakeImapSessionFactory();
        var service = CreateService(factory, out var connection);
        await using var _ = connection;
        var day = new DateOnly(2024, 5, 1);

        await service.SearchAsync("INBOX", new MailSearchCriteria(After: day, Before: day), 10, 0, CancellationToken.None);

        Assert.Single(factory.Sessions.Single().SearchRequests);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task SearchAsync_WithBlankFolder_SearchesInbox(string? folder)
    {
        var factory = new FakeImapSessionFactory();
        var service = CreateService(factory, out var connection);
        await using var _ = connection;

        await service.SearchAsync(folder, NoFilters, 10, 0, CancellationToken.None);

        Assert.Equal("INBOX", factory.Sessions.Single().SearchRequests.Single().Folder);
    }

    [Fact]
    public async Task SearchAsync_PassesFolderCriteriaAndPagingToSession()
    {
        var factory = new FakeImapSessionFactory();
        var service = CreateService(factory, out var connection);
        await using var _ = connection;
        var criteria = new MailSearchCriteria("a@x.cz", "b@x.cz", "subj", "text", new DateOnly(2024, 1, 1), new DateOnly(2024, 2, 1), true);

        await service.SearchAsync("Archive/2024", criteria, 7, 3, CancellationToken.None);

        var request = factory.Sessions.Single().SearchRequests.Single();
        Assert.Equal("Archive/2024", request.Folder);
        Assert.Equal(criteria, request.Criteria);
        Assert.Equal(3, request.Offset);
        Assert.Equal(7, request.Limit);
        Assert.Equal(["Archive/2024"], factory.Sessions.Single().OpenedFolders);
    }

    [Fact]
    public async Task SearchAsync_WhenSessionFails_PropagatesMailAccessException()
    {
        var factory = new FakeImapSessionFactory();
        factory.SearchFailures.Enqueue(new MailAccessException(MailAccessErrorKind.Timeout));
        var service = CreateService(factory, out var connection);
        await using var _ = connection;

        var exception = await Assert.ThrowsAsync<MailAccessException>(
            () => service.SearchAsync("INBOX", NoFilters, 10, 0, CancellationToken.None));

        Assert.Equal(MailAccessErrorKind.Timeout, exception.Kind);
    }

    private static MailMessageSummary Message(uint uid) =>
        new(uid.ToString(), "INBOX", "from@x.cz", ["to@x.cz"], $"Subject {uid}", null, false, false);

    private static MailSearchService CreateService(FakeImapSessionFactory factory, out ImapConnectionService connection, int maxPageSize = 100)
    {
        var settings = new MailSettings
        {
            OAuthListenAddress = "127.0.0.1",
            MaxBodyBytes = 262144,
            MaxAttachmentBytes = 10485760,
            MaxPageSize = maxPageSize,
            ConnectTimeout = 15,
            OperationTimeout = 60,
        };
        connection = new ImapConnectionService(settings, factory, new FakeMailProvider(), new CapturingLogger<ImapConnectionService>());
        return new MailSearchService(connection, settings);
    }
}
