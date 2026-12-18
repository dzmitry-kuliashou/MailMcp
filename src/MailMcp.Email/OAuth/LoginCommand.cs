using MailMcp.Email.Errors;
using MailMcp.Email.Providers;

namespace MailMcp.Email.OAuth;

public sealed record LoginSettings(string ListenAddress);

public sealed class LoginCommand(
    IMailProvider provider,
    OAuthTokenClient tokenClient,
    ITokenStore store,
    IBrowserLauncher browser,
    LoginSettings settings)
{
    private static readonly TimeSpan SignInTimeout = TimeSpan.FromMinutes(5);

    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var descriptor = provider.OAuth;
        var pkce = Pkce.Create();
        var state = Pkce.Create().Verifier;
        var authorizeUrl = BuildAuthorizeUrl(descriptor, state, pkce.Challenge);

        Console.Error.WriteLine("Open this URL to sign in:");
        Console.Error.WriteLine(authorizeUrl);
        if (!browser.TryOpen(authorizeUrl))
        {
            Console.Error.WriteLine("Could not open a browser. Open the URL above manually.");
        }

        string query;
        try
        {
            var listener = new LoopbackLoginListener(settings.ListenAddress);
            query = await listener.WaitForRedirectAsync(descriptor.RedirectUri, SignInTimeout, cancellationToken);
        }
        catch (Exception exception) when (exception is TimeoutException or System.Net.Sockets.SocketException)
        {
            Console.Error.WriteLine(exception is TimeoutException
                ? "Sign-in timed out. Run the login again."
                : "Could not listen for the sign-in response on the redirect address.");
            return 1;
        }

        var callback = AuthorizationCallback.Parse(query, state);
        if (callback.Code is null)
        {
            Console.Error.WriteLine(callback.Error);
            return 1;
        }

        try
        {
            var tokens = await tokenClient.ExchangeCodeAsync(callback.Code, pkce.Verifier, cancellationToken);
            var username = await provider.GetUsernameAsync(tokens.AccessToken, cancellationToken);
            await store.SaveAsync(new StoredCredentials(username, tokens.RefreshToken), cancellationToken);
        }
        catch (MailAccessException exception)
        {
            Console.Error.WriteLine(exception.Message);
            return 1;
        }

        Console.Error.WriteLine($"Signed in to {provider.Name}. The refresh token is saved.");
        return 0;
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
