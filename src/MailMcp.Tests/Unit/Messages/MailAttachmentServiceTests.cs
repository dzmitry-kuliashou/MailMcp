using MailMcp.Email.Configuration;
using MailMcp.Email.Errors;
using MailMcp.Email.Imap;
using MailMcp.Email.Messages;

namespace MailMcp.Tests.Unit.Messages;

public class MailAttachmentServiceTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task GetAsync_WithBlankFolder_ThrowsAndSkipsSession(string? folder)
    {
        var factory = new FakeImapSessionFactory();
        var service = CreateService(factory, out var connection);
        await using var _ = connection;

        await Assert.ThrowsAsync<MailArgumentException>(
            () => service.GetAsync(folder, "1", "attachment-1", CancellationToken.None));

        Assert.Empty(factory.Sessions);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("4294967296")]
    public async Task GetAsync_WithInvalidEmailId_ThrowsAndSkipsSession(string? emailId)
    {
        var factory = new FakeImapSessionFactory();
        var service = CreateService(factory, out var connection);
        await using var _ = connection;

        await Assert.ThrowsAsync<MailArgumentException>(
            () => service.GetAsync("INBOX", emailId, "attachment-1", CancellationToken.None));

        Assert.Empty(factory.Sessions);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1")]
    [InlineData("attachment-")]
    [InlineData("attachment-1.")]
    [InlineData("attachment-a")]
    public async Task GetAsync_WithMalformedAttachmentId_ThrowsAndSkipsSession(string? attachmentId)
    {
        var factory = new FakeImapSessionFactory();
        var service = CreateService(factory, out var connection);
        await using var _ = connection;

        await Assert.ThrowsAsync<MailArgumentException>(
            () => service.GetAsync("INBOX", "1", attachmentId, CancellationToken.None));

        Assert.Empty(factory.Sessions);
    }

    [Fact]
    public async Task GetAsync_WithUnknownMessage_ThrowsMessageNotFound()
    {
        var factory = new FakeImapSessionFactory();
        var service = CreateService(factory, out var connection);
        await using var _ = connection;

        var exception = await Assert.ThrowsAsync<MailAccessException>(
            () => service.GetAsync("INBOX", "42", "attachment-1", CancellationToken.None));

        Assert.Equal(MailAccessErrorKind.MessageNotFound, exception.Kind);
        Assert.Equal("INBOX", exception.FolderName);
        Assert.Equal("42", exception.MessageId);
    }

    [Fact]
    public async Task GetAsync_WithExistingAttachment_ReturnsContentAndPassesUidSpecifierAndLimit()
    {
        var factory = new FakeImapSessionFactory();
        var content = new MailAttachmentContent("a.txt", "text/plain", [1, 2, 3]);
        factory.Attachments[(42u, "2.1")] = content;
        var service = CreateService(factory, out var connection, maxAttachmentBytes: 5678);
        await using var _ = connection;

        var result = await service.GetAsync("Archive/2024", "42", "attachment-2.1", CancellationToken.None);

        Assert.Same(content, result);
        var request = factory.Sessions.Single().FetchAttachmentRequests.Single();
        Assert.Equal("Archive/2024", request.Folder);
        Assert.Equal(42u, request.Uid);
        Assert.Equal("2.1", request.PartSpecifier);
        Assert.Equal(5678, request.MaxBytes);
        Assert.Equal(["Archive/2024"], factory.Sessions.Single().OpenedFolders);
    }

    [Fact]
    public async Task GetAsync_WhenSessionReportsAttachmentNotFound_PassesExceptionThrough()
    {
        var factory = new FakeImapSessionFactory();
        factory.FetchAttachmentFailures.Enqueue(
            new MailAccessException(MailAccessErrorKind.AttachmentNotFound, "INBOX", "1", "attachment-9"));
        var service = CreateService(factory, out var connection);
        await using var _ = connection;

        var exception = await Assert.ThrowsAsync<MailAccessException>(
            () => service.GetAsync("INBOX", "1", "attachment-9", CancellationToken.None));

        Assert.Equal(MailAccessErrorKind.AttachmentNotFound, exception.Kind);
        Assert.Equal("attachment-9", exception.AttachmentId);
    }

    [Fact]
    public async Task GetAsync_WhenSessionReportsAttachmentTooLarge_PassesExceptionThrough()
    {
        var factory = new FakeImapSessionFactory();
        factory.FetchAttachmentFailures.Enqueue(new MailAccessException(
            MailAccessErrorKind.AttachmentTooLarge,
            attachmentSizeBytes: 100,
            attachmentSizeKind: AttachmentSizeKind.MoreThan,
            limitBytes: 100));
        var service = CreateService(factory, out var connection);
        await using var _ = connection;

        var exception = await Assert.ThrowsAsync<MailAccessException>(
            () => service.GetAsync("INBOX", "1", "attachment-1", CancellationToken.None));

        Assert.Equal(MailAccessErrorKind.AttachmentTooLarge, exception.Kind);
        Assert.Equal("Attachment is more than 100 bytes; the limit is 100 bytes.", exception.Message);
    }

    private static MailAttachmentService CreateService(FakeImapSessionFactory factory, out ImapConnectionService connection, int maxAttachmentBytes = 10485760)
    {
        var settings = new MailSettings
        {
            OAuthListenAddress = "127.0.0.1",
            MaxBodyBytes = 262144,
            MaxAttachmentBytes = maxAttachmentBytes,
            MaxPageSize = 100,
            ConnectTimeout = 15,
            OperationTimeout = 60,
        };
        connection = new ImapConnectionService(settings, factory, new FakeMailProvider(), new CapturingLogger<ImapConnectionService>());
        return new MailAttachmentService(connection, settings);
    }
}
