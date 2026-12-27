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
        LoginResult result;
        try
        {
            var listener = new LoopbackLoginListener(settings.ListenAddress);
            result = await listener.WaitForRedirectAsync(
                descriptor.RedirectUri,
                SignInTimeout,
                query => SignInAsync(query, state, codeVerifier, cancellationToken),
                cancellationToken);
        }
        catch (TimeoutException)
        {
            return new LoginResult("Sign-in timed out. Run the login again.");
        }
        catch (SocketException)
        {
            return new LoginResult("Could not listen for the sign-in response on the redirect address.");
        }

        if (result == LoginResult.Success)
        {
            // Outside the token gate: a running mail operation may need that gate before it releases the session.
            await connection.ResetAsync();
        }

        return result;
    }

    private async Task<(LoginResult Result, string Page)> SignInAsync(
        string query,
        string state,
        string codeVerifier,
        CancellationToken cancellationToken)
    {
        var callback = AuthorizationCallback.Parse(query, state);
        if (callback.Code is null)
        {
            return (new LoginResult(callback.Error), LoopbackLoginListener.FailurePage);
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
            // Other messages name tools of the MCP client, so only this one is shown in the browser.
            var page = exception.Kind == MailAccessErrorKind.MailScopeNotGranted
                ? exception.Message
                : LoopbackLoginListener.FailurePage;
            return (new LoginResult(exception.Message), page);
        }
        // An OperationCanceledException the caller did not ask for is an HTTP timeout.
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return (
                new LoginResult("The mail provider did not respond in time. Run the login again."),
                LoopbackLoginListener.FailurePage);
        }

        return (LoginResult.Success, "Sign-in finished. You can close this tab.");
    }

    public static Uri BuildAuthorizeUrl(OAuthDescriptor descriptor, string state, string challenge)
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
        var query = string.Join('&', parameters
            .Concat(descriptor.AuthorizeParameters.Select(p => (Name: p.Key, Value: p.Value)))
            .Select(p => $"{Uri.EscapeDataString(p.Name)}={Uri.EscapeDataString(p.Value)}"));
        return new Uri($"{descriptor.AuthorizeUri}?{query}");
    }
}
