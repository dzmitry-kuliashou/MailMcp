namespace MailMcp.Email.OAuth;

public sealed record StoredCredentials(string Username, string RefreshToken);

public interface ITokenStore
{
    Task<StoredCredentials?> LoadAsync(CancellationToken cancellationToken);

    Task SaveAsync(StoredCredentials credentials, CancellationToken cancellationToken);

    Task DeleteAsync(CancellationToken cancellationToken);
}
