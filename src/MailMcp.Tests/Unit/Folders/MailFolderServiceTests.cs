using MailMcp.Email.Configuration;
using MailMcp.Email.Errors;
using MailMcp.Email.Folders;
using MailMcp.Email.Imap;

namespace MailMcp.Tests.Unit.Folders;

public class MailFolderServiceTests
{
    [Fact]
    public async Task ListFoldersAsync_WithFlatFolders_ReturnsNameAndFullName()
    {
        var factory = new FakeImapSessionFactory { FolderFullNames = ["INBOX", "Sent"] };
        await using var connection = CreateConnection(factory);
        var service = new MailFolderService(connection);

        var folders = await service.ListFoldersAsync(true, CancellationToken.None);

        Assert.Equal([new MailFolder("INBOX", "INBOX"), new MailFolder("Sent", "Sent")], folders);
    }

    [Fact]
    public async Task ListFoldersAsync_WithSubfolders_ReturnsWholeTree()
    {
        var factory = new FakeImapSessionFactory { FolderFullNames = ["INBOX", "Archive", "Archive/2024"] };
        await using var connection = CreateConnection(factory);
        var service = new MailFolderService(connection);

        var folders = await service.ListFoldersAsync(true, CancellationToken.None);

        Assert.Equal(
            [new MailFolder("INBOX", "INBOX"), new MailFolder("Archive", "Archive"), new MailFolder("2024", "Archive/2024")],
            folders);
    }

    [Fact]
    public async Task ListFoldersAsync_WithoutSubfolders_ReturnsTopLevelOnly()
    {
        var factory = new FakeImapSessionFactory { FolderFullNames = ["INBOX", "Archive", "Archive/2024"] };
        await using var connection = CreateConnection(factory);
        var service = new MailFolderService(connection);

        var folders = await service.ListFoldersAsync(false, CancellationToken.None);

        Assert.Equal([new MailFolder("INBOX", "INBOX"), new MailFolder("Archive", "Archive")], folders);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ListFoldersAsync_PassesIncludeSubfoldersToSession(bool includeSubfolders)
    {
        var factory = new FakeImapSessionFactory();
        await using var connection = CreateConnection(factory);
        var service = new MailFolderService(connection);

        await service.ListFoldersAsync(includeSubfolders, CancellationToken.None);

        Assert.Equal(includeSubfolders, factory.Sessions.Single().ListFoldersRequests.Single());
    }

    [Fact]
    public async Task ListFoldersAsync_WhenSessionFails_PropagatesMailAccessException()
    {
        var factory = new FakeImapSessionFactory();
        factory.ListFoldersFailures.Enqueue(new MailAccessException(MailAccessErrorKind.Timeout));
        await using var connection = CreateConnection(factory);
        var service = new MailFolderService(connection);

        var exception = await Assert.ThrowsAsync<MailAccessException>(
            () => service.ListFoldersAsync(true, CancellationToken.None));

        Assert.Equal(MailAccessErrorKind.Timeout, exception.Kind);
    }

    private static ImapConnectionService CreateConnection(FakeImapSessionFactory factory) =>
        new(
            new MailSettings
            {
                OAuthListenAddress = "127.0.0.1",
                MaxBodyBytes = 262144,
                MaxAttachmentBytes = 10485760,
                MaxPageSize = 100,
                ConnectTimeout = 15,
                OperationTimeout = 60,
            },
            factory,
            new FakeMailProvider(),
            new CapturingLogger<ImapConnectionService>());
}
