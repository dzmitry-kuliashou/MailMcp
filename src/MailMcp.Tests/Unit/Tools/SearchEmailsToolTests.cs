using System.Text.Json;
using MailMcp.Email.Configuration;
using MailMcp.Email.Errors;
using MailMcp.Email.Imap;
using MailMcp.Email.Search;
using MailMcp.Tools;
using ModelContextProtocol;

namespace MailMcp.Tests.Unit.Tools;

public class SearchEmailsToolTests
{
    [Fact]
    public async Task SearchEmailsAsync_MapsSummaryToOutputWithUtcIsoDate()
    {
        var factory = new FakeImapSessionFactory
        {
            SearchMessages =
            [
                new MailMessageSummary("5", "INBOX", "a@x.cz", ["b@x.cz", "c@x.cz"], "Ahoj", new DateTimeOffset(2024, 5, 1, 12, 30, 5, TimeSpan.FromHours(2)), true, true),
            ],
        };
        await using var connection = CreateConnection(factory, out var tool);

        var result = await tool.SearchEmailsAsync();

        Assert.Equal(1, result.Total);
        var message = Assert.Single(result.Messages);
        Assert.Equal(new EmailSummary("5", "INBOX", "a@x.cz", ["b@x.cz", "c@x.cz"], "Ahoj", "2024-05-01T10:30:05Z", true, true), message, EmailSummaryComparer.Instance);
    }

    [Fact]
    public async Task SearchEmailsAsync_WithMissingDateAndRecipients_MapsNullDateAndEmptyList()
    {
        var factory = new FakeImapSessionFactory
        {
            SearchMessages = [new MailMessageSummary("1", "INBOX", "", [], "", null, false, false)],
        };
        await using var connection = CreateConnection(factory, out var tool);

        var result = await tool.SearchEmailsAsync();

        var message = Assert.Single(result.Messages);
        Assert.Null(message.Date);
        Assert.Empty(message.To);
        Assert.Equal(string.Empty, message.From);
    }

    [Fact]
    public async Task SearchEmailsAsync_PassesParsedArgumentsToService()
    {
        var factory = new FakeImapSessionFactory();
        await using var connection = CreateConnection(factory, out var tool);

        await tool.SearchEmailsAsync("Archive", "f", "t", "s", "x", "2024-01-31", "2024-02-29", true, 5, 2);

        var request = factory.Sessions.Single().SearchRequests.Single();
        Assert.Equal("Archive", request.Folder);
        Assert.Equal(new MailSearchCriteria("f", "t", "s", "x", new DateOnly(2024, 1, 31), new DateOnly(2024, 2, 29), true), request.Criteria);
        Assert.Equal(5, request.Limit);
        Assert.Equal(2, request.Offset);
    }

    [Fact]
    public async Task SearchEmailsAsync_WithoutDates_PassesNullDates()
    {
        var factory = new FakeImapSessionFactory();
        await using var connection = CreateConnection(factory, out var tool);

        await tool.SearchEmailsAsync(after: null, before: " ");

        var criteria = factory.Sessions.Single().SearchRequests.Single().Criteria;
        Assert.Null(criteria.After);
        Assert.Null(criteria.Before);
    }

    [Theory]
    [InlineData("2024/05/01")]
    [InlineData("01.05.2024")]
    [InlineData("2024-13-01")]
    [InlineData("2024-5-1")]
    [InlineData("yesterday")]
    public async Task SearchEmailsAsync_WithInvalidAfter_ThrowsMcpExceptionAndSkipsSession(string value)
    {
        var factory = new FakeImapSessionFactory();
        await using var connection = CreateConnection(factory, out var tool);

        var exception = await Assert.ThrowsAsync<McpException>(() => tool.SearchEmailsAsync(after: value));

        Assert.Equal("after must be a date in the format yyyy-MM-dd.", exception.Message);
        Assert.Empty(factory.Sessions);
    }

    [Fact]
    public async Task SearchEmailsAsync_WithInvalidBefore_NamesTheBeforeParameter()
    {
        var factory = new FakeImapSessionFactory();
        await using var connection = CreateConnection(factory, out var tool);

        var exception = await Assert.ThrowsAsync<McpException>(() => tool.SearchEmailsAsync(before: "nope"));

        Assert.Equal("before must be a date in the format yyyy-MM-dd.", exception.Message);
    }

    [Fact]
    public async Task SearchEmailsAsync_WithInvalidArgument_ThrowsMcpExceptionWithServiceMessage()
    {
        var factory = new FakeImapSessionFactory();
        await using var connection = CreateConnection(factory, out var tool);

        var exception = await Assert.ThrowsAsync<McpException>(() => tool.SearchEmailsAsync(limit: 0));

        Assert.Equal("limit must be greater than 0.", exception.Message);
    }

    [Theory]
    [InlineData(MailAccessErrorKind.AuthenticationFailed, "Authentication with the IMAP server failed.")]
    [InlineData(MailAccessErrorKind.Timeout, "The IMAP operation timed out.")]
    public async Task SearchEmailsAsync_WhenMailAccessFails_ThrowsMcpExceptionWithSafeMessage(MailAccessErrorKind kind, string expectedMessage)
    {
        var factory = new FakeImapSessionFactory();
        factory.SearchFailures.Enqueue(new MailAccessException(kind));
        await using var connection = CreateConnection(factory, out var tool);

        var exception = await Assert.ThrowsAsync<McpException>(() => tool.SearchEmailsAsync());

        Assert.Equal(expectedMessage, exception.Message);
    }

    [Fact]
    public void SearchEmailsResult_Serializes_WithSnakeCaseNames()
    {
        var result = new SearchEmailsResult(1, [new EmailSummary("5", "INBOX", "a@x.cz", ["b@x.cz"], "Hi", null, false, true)]);

        var json = JsonSerializer.Serialize(result);

        Assert.Equal(
            """{"total":1,"messages":[{"id":"5","folder":"INBOX","from":"a@x.cz","to":["b@x.cz"],"subject":"Hi","date":null,"is_read":false,"has_attachments":true}]}""",
            json);
    }

    private static ImapConnectionService CreateConnection(FakeImapSessionFactory factory, out SearchEmailsTool tool)
    {
        var settings = new MailSettings
        {
            OAuthListenAddress = "127.0.0.1",
            MaxBodyBytes = 262144,
            MaxAttachmentBytes = 10485760,
            MaxPageSize = 100,
            ConnectTimeout = 15,
            OperationTimeout = 60,
        };
        var connection = new ImapConnectionService(settings, factory, new FakeMailProvider(), new CapturingLogger<ImapConnectionService>());
        tool = new SearchEmailsTool(new MailSearchService(connection, settings));
        return connection;
    }

    private sealed class EmailSummaryComparer : IEqualityComparer<EmailSummary>
    {
        public static readonly EmailSummaryComparer Instance = new();

        public bool Equals(EmailSummary? x, EmailSummary? y) =>
            x is not null && y is not null
            && x.Id == y.Id && x.Folder == y.Folder && x.From == y.From && x.To.SequenceEqual(y.To)
            && x.Subject == y.Subject && x.Date == y.Date && x.IsRead == y.IsRead && x.HasAttachments == y.HasAttachments;

        public int GetHashCode(EmailSummary obj) => obj.Id.GetHashCode(StringComparison.Ordinal);
    }
}
