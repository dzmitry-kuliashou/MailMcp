using System.Reflection;
using MailMcp.Email.Abstractions;
using MailMcp.Email.Errors;
using MailMcp.Email.Search;

namespace MailMcp.Tests.Unit.Architecture;

public class ReadOnlyGuaranteeTests
{
    private static readonly string[] AllowedSessionMembers =
    [
        nameof(IImapSession.IsConnected),
        "get_IsConnected",
        nameof(IImapSession.ConnectAsync),
        nameof(IImapSession.AuthenticateAsync),
        nameof(IImapSession.OpenFolderReadOnlyAsync),
        nameof(IImapSession.ListFoldersAsync),
        nameof(IImapSession.SearchMessagesAsync),
        nameof(IImapSession.FetchMessageAsync),
        nameof(IImapSession.FetchAttachmentAsync),
        nameof(IImapSession.DisconnectAsync),
    ];

    [Fact]
    public void ImapSession_DeclaresOnlyReadOnlyMembers()
    {
        Assert.Empty(UnexpectedMembers(typeof(IImapSession)));
    }

    [Fact]
    public void ImapSession_InheritsOnlyAsyncDisposable()
    {
        Assert.Equal([typeof(IAsyncDisposable)], typeof(IImapSession).GetInterfaces());
    }

    [Fact]
    public void UnexpectedMembers_FlagsMutatingMember()
    {
        Assert.Equal([nameof(IMutatingSession.AddFlagsAsync)], UnexpectedMembers(typeof(IMutatingSession)));
    }

    [Fact]
    public async Task SearchMessagesAsync_OpensFolderOnlyThroughReadOnlyOpen()
    {
        var factory = new FakeImapSessionFactory();
        factory.OpenFolderFailures.Enqueue(new MailAccessException(MailAccessErrorKind.Timeout));
        await using var session = factory.CreateSession();

        await Assert.ThrowsAsync<MailAccessException>(
            () => session.SearchMessagesAsync("INBOX", new MailSearchCriteria(), 0, 10, CancellationToken.None));

        Assert.Empty(((FakeImapSession)session).SearchRequests);
    }

    [Fact]
    public async Task SearchMessagesAsync_RecordsOpenedFolderViaReadOnlyOpen()
    {
        var factory = new FakeImapSessionFactory();
        await using var session = factory.CreateSession();

        await session.SearchMessagesAsync("Archive", new MailSearchCriteria(), 0, 10, CancellationToken.None);

        Assert.Equal(["Archive"], ((FakeImapSession)session).OpenedFolders);
    }

    private static string[] UnexpectedMembers(Type type) =>
        [.. type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly).Select(member => member.Name).Where(name => !AllowedSessionMembers.Contains(name))];

    private interface IMutatingSession
    {
        Task AddFlagsAsync();

        Task ListFoldersAsync();
    }
}
