using OpenIddict.Abstractions;
using OpenIddict.Server;
using MailMcp.Email.Errors;
using MailMcp.Email.OAuth;
using MailMcp.Email.Providers;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace MailMcp.Http.Tokens;

/// <summary>Revokes at the mail provider what a token of this server gives access to.</summary>
/// <remarks>Nothing is stored, so the token of this server itself stays readable until it expires.</remarks>
public sealed class TokenRevocation(IMailProvider provider, OAuthTokenClient tokenClient)
    : IOpenIddictServerHandler<HandleRevocationRequestContext>
{
    public async ValueTask HandleAsync(HandleRevocationRequestContext context)
    {
        // A token of another provider's server must not be sent to this one.
        if (context.GenericTokenPrincipal is not { } principal
            || principal.GetClaim(TokenClaims.Provider) != provider.Name)
        {
            return;
        }

        try
        {
            if (principal.GetClaim(TokenClaims.RefreshToken) is { } refreshToken)
            {
                await RevokeRefreshTokenAsync(refreshToken, context.CancellationToken);
            }
            else
            {
                await RevokeAccessTokenAsync(principal.GetClaim(TokenClaims.AccessToken)!, context.CancellationToken);
            }
        }
        // An OperationCanceledException the caller did not ask for is an HTTP timeout.
        catch (Exception exception) when (exception is MailAccessException
            || (exception is OperationCanceledException && !context.CancellationToken.IsCancellationRequested))
        {
            context.Reject(
                OpenIddictConstants.Errors.TemporarilyUnavailable,
                "The access could not be revoked and may still be valid.");
        }
    }

    private async Task RevokeAccessTokenAsync(string accessToken, CancellationToken cancellationToken)
    {
        try
        {
            await tokenClient.RevokeAsync(accessToken, accessToken, "access_token", cancellationToken);
        }
        catch (MailAccessException exception) when (exception.Kind == MailAccessErrorKind.AuthorizationRequired)
        {
            // The token no longer works. Clients revoke the refresh token first, which already ends the access token.
        }
    }

    private async Task RevokeRefreshTokenAsync(string refreshToken, CancellationToken cancellationToken)
    {
        OAuthTokens tokens;
        try
        {
            // Revocation is authorized by an access token, which only a refresh can provide here.
            tokens = await tokenClient.RefreshAsync(refreshToken, cancellationToken);
        }
        catch (MailAccessException exception) when (exception.Kind == MailAccessErrorKind.AuthorizationRequired)
        {
            // The provider no longer accepts the refresh token, so there is nothing left to revoke.
            return;
        }

        await tokenClient.RevokeAsync(tokens.AccessToken, tokens.RefreshToken, "refresh_token", cancellationToken);
    }
}
