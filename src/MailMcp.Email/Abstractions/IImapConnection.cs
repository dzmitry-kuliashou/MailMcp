namespace MailMcp.Email.Abstractions;

public interface IImapConnection
{
    Task<T> RunAsync<T>(Func<IImapSession, CancellationToken, Task<T>> operation, CancellationToken cancellationToken);

    /// <summary>Closes the open session after any running operation, so the next one authenticates again.</summary>
    Task ResetAsync();
}
