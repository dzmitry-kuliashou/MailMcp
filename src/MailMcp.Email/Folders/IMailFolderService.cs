namespace MailMcp.Email.Folders;

public interface IMailFolderService
{
    Task<IReadOnlyList<MailFolder>> ListFoldersAsync(bool includeSubfolders, CancellationToken cancellationToken);
}
