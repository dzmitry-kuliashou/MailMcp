using MailMcp.Email.Folders;
using MailMcp.Email.Messages;
using MailMcp.Email.Search;

namespace MailMcp.Email.Abstractions;

public interface IImapSession : IAsyncDisposable
{
    bool IsConnected { get; }

    Task ConnectAsync(CancellationToken cancellationToken);

    Task AuthenticateAsync(CancellationToken cancellationToken);

    Task<IImapFolder> OpenFolderReadOnlyAsync(string folderName, CancellationToken cancellationToken);

    Task<IReadOnlyList<MailFolder>> ListFoldersAsync(bool includeSubfolders, CancellationToken cancellationToken);

    Task<MailSearchPage> SearchMessagesAsync(string folderName, MailSearchCriteria criteria, int offset, int limit, CancellationToken cancellationToken);

    Task<MailMessageContent?> FetchMessageAsync(string folderName, uint uid, int maxBodyBytes, CancellationToken cancellationToken);

    Task<MailAttachmentContent?> FetchAttachmentAsync(string folderName, uint uid, string partSpecifier, int maxBytes, CancellationToken cancellationToken);

    Task DisconnectAsync(CancellationToken cancellationToken);
}
