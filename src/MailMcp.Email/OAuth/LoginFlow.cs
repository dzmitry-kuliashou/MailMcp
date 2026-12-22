using System.Net.Sockets;
using MailMcp.Email.Abstractions;
using MailMcp.Email.Errors;
using MailMcp.Email.Providers;

namespace MailMcp.Email.OAuth;

public sealed record LoginSettings(string ListenAddress);

public sealed record LoginAttempt(Uri AuthorizeUrl, Task<LoginResult> Completion);

public sealed record LoginResult(string? Error)
{
    public static LoginResult Success { get; } = new((string?)null);
}

public sealed class LoginFlow(
    IMailProvider provider,
    OAuthTokenClient tokenClient,
    ITokenStore store,
    OAuthTokenService tokenService,
    IImapConnection connection,
    LoginSettings settings)
{
    private static readonly TimeSpan SignInTimeout = TimeSpan.FromMinutes(5);

    private readonly Lock _gate = new();
    private LoginAttempt? _pending;

    /// <summary>
    /// Starts listening for the sign-in redirect, or returns the attempt that is already pending.
    /// An attempt whose <see cref="LoginAttempt.Completion"/> is completed on return could not be started.
    /// </summary>
    /// <param name="cancellationToken">Cancels the whole attempt, so it must outlive this call.</param>
    public LoginAttempt Start(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_pending is { Completion.IsCompleted: false } pending)
            {
                return pending;
            }

            var descriptor = provider.OAuth;
            var pkce = Pkce.Create();
            var state = Pkce.Create().Verifier;

            // Runs synchronously until the port is open, so a busy port has already failed the task on return.
            var completion = CompleteAsync(descriptor, state, pkce.Verifier, cancellationToken);
            return _pending = new LoginAttempt(BuildAuthorizeUrl(descriptor, state, pkce.Challenge), completion);
        }
    }

    private async Task<LoginResult> CompleteAsync(
        OAuthDescriptor descriptor,
        string state,
        string codeVerifier,
        CancellationToken cancellationToken)
    {
        string query;
        try
        {
            var listener = new LoopbackLoginListener(settings.ListenAddress);
            query = await listener.WaitForRedirectAsync(descriptor.RedirectUri, SignInTimeout, cancellationToken);
        }
        catch (TimeoutException)
        {
            return new LoginResult("Sign-in timed out. Run the login again.");
        }
        catch (SocketException)
        {
            return new LoginResult("Could not listen for the sign-in response on the redirect address.");
        }

        var callback = AuthorizationCallback.Parse(query, state);
        if (callback.Code is null)
        {
            return new LoginResult(callback.Error);
        }

        try
        {
            var tokens = await tokenClient.ExchangeCodeAsync(callback.Code, codeVerifier, cancellationToken);
            var username = await provider.GetUsernameAsync(tokens.AccessToken, cancellationToken);
            await tokenService.ChangeCredentialAsync(async () =>
            {
                await store.SaveAsync(new StoredCredentials(username, tokens.RefreshToken), cancellationToken);
                return true;
            });
        }
        catch (MailAccessException exception)
        {
            return new LoginResult(exception.Message);
        }

        // Outside the token gate: a running mail operation may need that gate before it releases the session.
        await connection.ResetAsync();

        return LoginResult.Success;
    }

    private static Uri BuildAuthorizeUrl(OAuthDescriptor descriptor, string state, string challenge)
    {
        var parameters = new (string Name, string Value)[]
        {
            ("client_id", descriptor.ClientId),
            ("redirect_uri", descriptor.RedirectUri.AbsoluteUri),
            ("response_type", "code"),
            ("scope", string.Join(descriptor.ScopeSeparator, descriptor.Scopes)),
            ("state", state),
            ("code_challenge", challenge),
            ("code_challenge_method", "S256"),
        };
        var query = string.Join('&', parameters.Select(p => $"{Uri.EscapeDataString(p.Name)}={Uri.EscapeDataString(p.Value)}"));
        return new Uri($"{descriptor.AuthorizeUri}?{query}");
    }
}
