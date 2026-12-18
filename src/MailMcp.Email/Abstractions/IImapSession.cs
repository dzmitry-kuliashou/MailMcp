namespace MailMcp.Email.Abstractions;

public interface IImapSession : IAsyncDisposable
{
    bool IsConnected { get; }

    Task ConnectAsync(CancellationToken cancellationToken);

    Task AuthenticateAsync(CancellationToken cancellationToken);

    Task<IImapFolder> OpenFolderReadOnlyAsync(string folderName, CancellationToken cancellationToken);

    Task DisconnectAsync(CancellationToken cancellationToken);
}
