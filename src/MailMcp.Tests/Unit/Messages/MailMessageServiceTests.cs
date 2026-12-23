using MailMcp.Email.Configuration;
using MailMcp.Email.Errors;
using MailMcp.Email.Imap;
using MailMcp.Email.Messages;

namespace MailMcp.Tests.Unit.Messages;

public class MailMessageServiceTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task ReadAsync_WithBlankFolder_ThrowsAndSkipsSession(string? folder)
    {
        var factory = new FakeImapSessionFactory();
        var service = CreateService(factory, out var connection);
        await using var _ = connection;

        await Assert.ThrowsAsync<MailArgumentException>(
            () => service.ReadAsync(folder, "1", CancellationToken.None));

        Assert.Empty(factory.Sessions);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("+1")]
    [InlineData("4294967296")]
    public async Task ReadAsync_WithInvalidId_ThrowsAndSkipsSession(string? id)
    {
        var factory = new FakeImapSessionFactory();
        var service = CreateService(factory, out var connection);
        await using var _ = connection;

        await Assert.ThrowsAsync<MailArgumentException>(
            () => service.ReadAsync("INBOX", id, CancellationToken.None));

        Assert.Empty(factory.Sessions);
    }

    [Fact]
    public async Task ReadAsync_WithUnknownMessage_ThrowsMessageNotFound()
    {
        var factory = new FakeImapSessionFactory();
        var service = CreateService(factory, out var connection);
        await using var _ = connection;

        var exception = await Assert.ThrowsAsync<MailAccessException>(
            () => service.ReadAsync("INBOX", "42", CancellationToken.None));

        Assert.Equal(MailAccessErrorKind.MessageNotFound, exception.Kind);
        Assert.Equal("INBOX", exception.FolderName);
        Assert.Equal("42", exception.MessageId);
    }

    [Fact]
    public async Task ReadAsync_WithExistingMessage_ReturnsContentAndPassesUidAndBodyLimit()
    {
        var factory = new FakeImapSessionFactory();
        var content = new MailMessageContent(
            "42", "Archive/2024", null, [], [], "Subject", null, "text", null, false, false, []);
        factory.Messages[42] = content;
        var service = CreateService(factory, out var connection, maxBodyBytes: 1234);
        await using var _ = connection;

        var result = await service.ReadAsync("Archive/2024", "42", CancellationToken.None);

        Assert.Same(content, result);
        var request = factory.Sessions.Single().FetchMessageRequests.Single();
        Assert.Equal("Archive/2024", request.Folder);
        Assert.Equal(42u, request.Uid);
        Assert.Equal(1234, request.MaxBodyBytes);
        Assert.Equal(["Archive/2024"], factory.Sessions.Single().OpenedFolders);
    }

    [Fact]
    public async Task ReadAsync_WhenFolderMissing_PropagatesMailAccessException()
    {
        var factory = new FakeImapSessionFactory();
        factory.OpenFolderFailures.Enqueue(new MailAccessException(MailAccessErrorKind.FolderNotFound, "Nope"));
        var service = CreateService(factory, out var connection);
        await using var _ = connection;

        var exception = await Assert.ThrowsAsync<MailAccessException>(
            () => service.ReadAsync("Nope", "1", CancellationToken.None));

        Assert.Equal(MailAccessErrorKind.FolderNotFound, exception.Kind);
    }

    [Fact]
    public async Task ReadAsync_WhenFetchFails_PropagatesMailAccessException()
    {
        var factory = new FakeImapSessionFactory();
        factory.FetchMessageFailures.Enqueue(new MailAccessException(MailAccessErrorKind.Timeout));
        var service = CreateService(factory, out var connection);
        await using var _ = connection;

        var exception = await Assert.ThrowsAsync<MailAccessException>(
            () => service.ReadAsync("INBOX", "1", CancellationToken.None));

        Assert.Equal(MailAccessErrorKind.Timeout, exception.Kind);
    }

    private static MailMessageService CreateService(FakeImapSessionFactory factory, out ImapConnectionService connection, int maxBodyBytes = 262144)
    {
        var settings = new MailSettings
        {
            OAuthListenAddress = "127.0.0.1",
            MaxBodyBytes = maxBodyBytes,
            MaxAttachmentBytes = 10485760,
            MaxPageSize = 100,
            ConnectTimeout = 15,
            OperationTimeout = 60,
        };
        connection = new ImapConnectionService(settings, factory, new FakeMailProvider(), new CapturingLogger<ImapConnectionService>());
        return new MailMessageService(connection, settings);
    }
}
