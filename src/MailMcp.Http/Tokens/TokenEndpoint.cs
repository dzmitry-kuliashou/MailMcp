using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Authentication;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using MailMcp.Email.Errors;
using MailMcp.Email.OAuth;
using MailMcp.Email.Providers;

namespace MailMcp.Http.Tokens;

/// <summary>Exchanges a code or a refresh token of this server for new tokens.</summary>
public static class TokenEndpoint
{
    // OpenIddict has already checked the client, PKCE and the code or refresh token when this runs.
    public static async Task<IResult> HandleAsync(
        HttpContext context,
        IMailProvider provider,
        OAuthTokenClient tokenClient,
        TimeProvider timeProvider)
    {
        var request = context.GetOpenIddictServerRequest()!;
        var principal = (await context.AuthenticateAsync(OpenIddictServerAspNetCoreDefaults.AuthenticationScheme)).Principal!;

        // Servers for different providers may share keys, and a refresh token must not reach the other one.
        if (principal.GetClaim(TokenClaims.Provider) != provider.Name)
        {
            return InvalidGrant();
        }

        if (request.IsRefreshTokenGrantType())
        {
            try
            {
                var tokens = await tokenClient.RefreshAsync(
                    principal.GetClaim(TokenClaims.RefreshToken)!,
                    context.RequestAborted);
                TokenClaims.SetProviderTokens(principal, tokens);
            }
            catch (MailAccessException exception) when (exception.Kind == MailAccessErrorKind.AuthorizationRequired)
            {
                return InvalidGrant();
            }
            // An OperationCanceledException the caller did not ask for is an HTTP timeout.
            catch (Exception exception) when (exception is MailAccessException
                || (exception is OperationCanceledException && !context.RequestAborted.IsCancellationRequested))
            {
                // Not a rejection: the client keeps its refresh token and can try again.
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            }
        }

        var expiresAt = DateTimeOffset.FromUnixTimeSeconds(
            long.Parse(principal.GetClaim(TokenClaims.ExpiresAt)!, CultureInfo.InvariantCulture));
        var remaining = expiresAt - timeProvider.GetUtcNow();
        if (remaining <= TimeSpan.Zero)
        {
            return InvalidGrant();
        }

        principal.SetAccessTokenLifetime(remaining);
        return Results.SignIn(principal, null, OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    private static IResult InvalidGrant() =>
        Results.Forbid(
            new AuthenticationProperties(new Dictionary<string, string?>
            {
                [OpenIddictServerAspNetCoreConstants.Properties.Error] = OpenIddictConstants.Errors.InvalidGrant,
                [OpenIddictServerAspNetCoreConstants.Properties.ErrorDescription] = "Sign in again.",
            }),
            [OpenIddictServerAspNetCoreDefaults.AuthenticationScheme]);
}
