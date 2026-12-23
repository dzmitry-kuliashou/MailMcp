using System.Text.Json;
using MailMcp.Email.Configuration;
using MailMcp.Email.Errors;
using MailMcp.Email.Folders;
using MailMcp.Email.Imap;
using MailMcp.Tools;
using ModelContextProtocol;

namespace MailMcp.Tests.Unit.Tools;

public class ListFoldersToolTests
{
    [Fact]
    public async Task ListFoldersAsync_WithFlatFolders_MapsNameAndFullName()
    {
        var factory = new FakeImapSessionFactory { FolderFullNames = ["INBOX", "Sent"] };
        await using var connection = CreateConnection(factory);
        var tool = new ListFoldersTool(new MailFolderService(connection));

        var result = await tool.ListFoldersAsync(true, CancellationToken.None);

        Assert.Equal([new FolderInfo("INBOX", "INBOX"), new FolderInfo("Sent", "Sent")], result.Folders);
    }

    [Fact]
    public async Task ListFoldersAsync_WithNestedFolders_MapsNameAndFullName()
    {
        var factory = new FakeImapSessionFactory { FolderFullNames = ["INBOX", "Archive/2024"] };
        await using var connection = CreateConnection(factory);
        var tool = new ListFoldersTool(new MailFolderService(connection));

        var result = await tool.ListFoldersAsync(true, CancellationToken.None);

        Assert.Equal([new FolderInfo("INBOX", "INBOX"), new FolderInfo("2024", "Archive/2024")], result.Folders);
    }

    [Fact]
    public async Task ListFoldersAsync_WithDefaultArguments_IncludesSubfolders()
    {
        var factory = new FakeImapSessionFactory();
        await using var connection = CreateConnection(factory);
        var tool = new ListFoldersTool(new MailFolderService(connection));

        await tool.ListFoldersAsync();

        Assert.True(factory.Sessions.Single().ListFoldersRequests.Single());
    }

    [Fact]
    public async Task ListFoldersAsync_WithIncludeSubfoldersFalse_ListsTopLevelOnly()
    {
        var factory = new FakeImapSessionFactory { FolderFullNames = ["INBOX", "Archive/2024"] };
        await using var connection = CreateConnection(factory);
        var tool = new ListFoldersTool(new MailFolderService(connection));

        var result = await tool.ListFoldersAsync(false, CancellationToken.None);

        Assert.Equal([new FolderInfo("INBOX", "INBOX")], result.Folders);
        Assert.False(factory.Sessions.Single().ListFoldersRequests.Single());
    }

    [Fact]
    public void ListFoldersResult_Serializes_WithSnakeCaseNames()
    {
        var result = new ListFoldersResult([new FolderInfo("2024", "Archive/2024")]);

        var json = JsonSerializer.Serialize(result);

        Assert.Equal("""{"folders":[{"name":"2024","full_name":"Archive/2024"}]}""", json);
    }

    [Theory]
    [InlineData(MailAccessErrorKind.AuthenticationFailed, "Authentication with the IMAP server failed.")]
    [InlineData(MailAccessErrorKind.Timeout, "The IMAP operation timed out.")]
    public async Task ListFoldersAsync_WhenMailAccessFails_ThrowsMcpExceptionWithSafeMessage(
        MailAccessErrorKind kind,
        string expectedMessage)
    {
        var factory = new FakeImapSessionFactory();
        factory.ListFoldersFailures.Enqueue(new MailAccessException(kind));
        await using var connection = CreateConnection(factory);
        var tool = new ListFoldersTool(new MailFolderService(connection));

        var exception = await Assert.ThrowsAsync<McpException>(() => tool.ListFoldersAsync(true, CancellationToken.None));

        Assert.Equal(expectedMessage, exception.Message);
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
