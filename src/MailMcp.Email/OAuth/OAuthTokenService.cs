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
