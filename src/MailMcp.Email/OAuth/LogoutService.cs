using MailMcp.Email.Errors;

namespace MailMcp.Email.OAuth;

public sealed class LogoutService(OAuthTokenClient client, ITokenStore store, OAuthTokenService tokenService)
{
    /// <summary>
    /// Always removes the stored credential. Returns <see langword="false"/> when its token could not be
    /// revoked and may therefore still be valid at the provider.
    /// </summary>
    public Task<bool> LogoutAsync(CancellationToken cancellationToken) =>
        tokenService.ChangeCredentialAsync(() => RevokeAndDeleteAsync(cancellationToken));

    private async Task<bool> RevokeAndDeleteAsync(CancellationToken cancellationToken)
    {
        try
        {
            if (await store.LoadAsync(cancellationToken) is { } stored)
            {
                // Revocation is authorized by an access token, which only a refresh can provide here.
                var tokens = await client.RefreshAsync(stored.RefreshToken, cancellationToken);
                await client.RevokeAsync(tokens.AccessToken, tokens.RefreshToken, "refresh_token", cancellationToken);
            }

            return true;
        }
        // An OperationCanceledException the caller did not ask for is an HTTP timeout.
        catch (Exception exception) when (exception is MailAccessException or IOException or UnauthorizedAccessException
            || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return false;
        }
        finally
        {
            await store.DeleteAsync(CancellationToken.None);
        }
    }
}
