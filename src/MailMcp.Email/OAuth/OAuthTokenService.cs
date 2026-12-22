using MailMcp.Email.Errors;

namespace MailMcp.Email.OAuth;

public sealed class OAuthTokenService(OAuthTokenClient client, ITokenStore store, TimeProvider timeProvider)
{
    private static readonly TimeSpan RefreshMargin = TimeSpan.FromSeconds(60);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private OAuthTokens? _current;

    public Task<string> GetAccessTokenAsync(CancellationToken cancellationToken) =>
        GetAsync(forceRefresh: false, cancellationToken);

    public Task<string> ForceRefreshAsync(CancellationToken cancellationToken) =>
        GetAsync(forceRefresh: true, cancellationToken);

    /// <summary>
    /// Runs an operation that replaces or removes the stored credential. No refresh overlaps it, so a rotated
    /// token of the old credential cannot be saved over the result, and the cached access token is dropped.
    /// </summary>
    public async Task<T> ChangeCredentialAsync<T>(Func<Task<T>> change)
    {
        // Not cancellable: a logout must still remove the credential when its caller gives up.
        await _gate.WaitAsync(CancellationToken.None);
        try
        {
            return await change();
        }
        finally
        {
            _current = null;
            _gate.Release();
        }
    }

    private async Task<string> GetAsync(bool forceRefresh, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (!forceRefresh && _current is { } current && current.ExpiresAt - timeProvider.GetUtcNow() > RefreshMargin)
            {
                return current.AccessToken;
            }

            var stored = await store.LoadAsync(cancellationToken)
                ?? throw new MailAccessException(MailAccessErrorKind.AuthorizationRequired);

            var refreshed = await client.RefreshAsync(stored.RefreshToken, cancellationToken);
            if (refreshed.RefreshToken != stored.RefreshToken)
            {
                await store.SaveAsync(stored with { RefreshToken = refreshed.RefreshToken }, cancellationToken);
            }

            _current = refreshed;
            return refreshed.AccessToken;
        }
        finally
        {
            _gate.Release();
        }
    }
}
