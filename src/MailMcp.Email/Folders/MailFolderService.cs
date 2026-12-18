using MailMcp.Email.Abstractions;

namespace MailMcp.Email.Folders;

internal sealed class MailFolderService(IImapConnection connection) : IMailFolderService
{
    public Task<IReadOnlyList<MailFolder>> ListFoldersAsync(bool includeSubfolders, CancellationToken cancellationToken) =>
        connection.RunAsync((session, token) => session.ListFoldersAsync(includeSubfolders, token), cancellationToken);
}
