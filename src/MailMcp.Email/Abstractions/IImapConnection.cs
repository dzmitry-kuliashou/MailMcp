namespace MailMcp.Email.Abstractions;

public interface IImapConnection
{
    Task<T> RunAsync<T>(Func<IImapSession, CancellationToken, Task<T>> operation, CancellationToken cancellationToken);
}
