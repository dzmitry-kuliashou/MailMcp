using System.Collections.Immutable;
using System.Security.Claims;
using Microsoft.AspNetCore;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.Extensions.Options;
using OpenIddict.Abstractions;
using OpenIddict.Server.AspNetCore;
using MailMcp.Email.Errors;
using MailMcp.Email.OAuth;
using MailMcp.Email.Providers;
using MailMcp.Http.Tokens;

namespace MailMcp.Http.SignIn;

/// <summary>
/// The sign-in behind the authorization endpoint: consent, then the mail provider, then back to the same authorization
/// request, which is answered with a code.
/// </summary>
public static class ProviderSignIn
{
    // Browsers share cookies across ports, so each provider's server needs its own names.
    private static string BrowserCookie(string providerName) => $"mailmcp-signin-{providerName}";

    public static IServiceCollection AddProviderSignIn(this IServiceCollection services, HttpServerSettings settings)
    {
        services.AddAntiforgery();
        services.AddOptions<AntiforgeryOptions>().Configure<IMailProvider>(
            (options, provider) => options.Cookie.Name = $"mailmcp-antiforgery-{provider.Name}");
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<SingleUseStore<PendingSignIn>>();
        services.AddSingleton<SingleUseStore<CompletedSignIn>>();
        services.AddSingleton(sp =>
        {
            var descriptor = Descriptor(sp.GetRequiredService<IMailProvider>(), settings);
            return new OAuthTokenClient(
                sp.GetRequiredService<HttpClient>(),
                descriptor,
                descriptor.ClientId,
                descriptor.ClientSecret,
                sp.GetRequiredService<TimeProvider>());
        });
        return services;
    }

    public static void MapProviderSignIn(this IEndpointRouteBuilder endpoints, string providerName)
    {
        endpoints.MapMethods("/authorize", [HttpMethods.Get, HttpMethods.Post], AuthorizeAsync);
        endpoints.MapGet(CallbackPath(providerName), CallbackAsync);
        endpoints.MapPost("/token", TokenEndpoint.HandleAsync);
    }

    private static string CallbackPath(string providerName) => $"/oauth/{providerName}/callback/";

    private static OAuthDescriptor Descriptor(IMailProvider provider, HttpServerSettings settings) =>
        provider.OAuth with { RedirectUri = new Uri(settings.PublicUrl + CallbackPath(provider.Name)) };

    // OpenIddict has already checked the client, the redirect URI and PKCE when this runs.
    private static async Task<IResult> AuthorizeAsync(
        HttpContext context,
        IAntiforgery antiforgery,
        IOptions<AntiforgeryOptions> antiforgeryOptions,
        IMailProvider provider,
        HttpServerSettings settings,
        SingleUseStore<PendingSignIn> pendingSignIns,
        SingleUseStore<CompletedSignIn> completedSignIns)
    {
        var request = context.GetOpenIddictServerRequest()!;
        var parameters = request.GetParameters()
            .Where(parameter => parameter.Key != antiforgeryOptions.Value.FormFieldName)
            .SelectMany(
                parameter => (ImmutableArray<string?>?)parameter.Value ?? [],
                (parameter, value) => new KeyValuePair<string, string>(parameter.Key, value ?? string.Empty))
            .ToArray();
        // Identifies this authorization request, so that a sign-in cannot complete a different one.
        var query = QueryString.Create(parameters.Select(p => KeyValuePair.Create(p.Key, (string?)p.Value))).Value!;

        if (HttpMethods.IsGet(context.Request.Method)
            && completedSignIns.Take(query, context.Request.Cookies[BrowserCookie(provider.Name)]) is { } completed)
        {
            return IssueCode(request, completed, provider, settings);
        }

        if (HttpMethods.IsPost(context.Request.Method) && await antiforgery.IsRequestValidAsync(context))
        {
            var descriptor = Descriptor(provider, settings);
            var pkce = Pkce.Create();
            var state = Pkce.Create().Verifier;
            var browser = Pkce.Create().Verifier;

            pendingSignIns.Add(state, browser, new PendingSignIn(query, pkce.Verifier));
            context.Response.Cookies.Append(BrowserCookie(provider.Name), browser, new CookieOptions
            {
                HttpOnly = true,
                IsEssential = true,
                // Lax, so that the cookie comes back with the redirect from the provider.
                SameSite = SameSiteMode.Lax,
                Secure = context.Request.IsHttps,
                MaxAge = SingleUseStore<PendingSignIn>.Lifetime,
            });
            return Results.Redirect(LoginFlow.BuildAuthorizeUrl(descriptor, state, pkce.Challenge).AbsoluteUri);
        }

        var tokens = antiforgery.GetAndStoreTokens(context);
        context.Response.Headers.ContentSecurityPolicy =
            "default-src 'none'; style-src 'unsafe-inline'; frame-ancestors 'none'";
        return Results.Content(
            ConsentPage.Render(provider.DisplayName, request.ClientId!, request.RedirectUri!, parameters, tokens.FormFieldName, tokens.RequestToken!),
            "text/html; charset=utf-8");
    }

    private static async Task<IResult> CallbackAsync(
        HttpContext context,
        IMailProvider provider,
        OAuthTokenClient tokenClient,
        SingleUseStore<PendingSignIn> pendingSignIns,
        SingleUseStore<CompletedSignIn> completedSignIns)
    {
        var browser = context.Request.Cookies[BrowserCookie(provider.Name)];
        var state = context.Request.Query["state"].ToString();
        if (pendingSignIns.Take(state, browser) is not { } pending)
        {
            return Failed("This sign-in is unknown or has expired. Start it again from your application.");
        }

        var callback = AuthorizationCallback.Parse(context.Request.QueryString.Value ?? string.Empty, state);
        if (callback.Code is null)
        {
            return Failed(callback.Error!);
        }

        CompletedSignIn completed;
        try
        {
            var tokens = await tokenClient.ExchangeCodeAsync(callback.Code, pending.CodeVerifier, context.RequestAborted);
            var username = await provider.GetUsernameAsync(tokens.AccessToken, context.RequestAborted);
            completed = new CompletedSignIn(username, tokens);
        }
        // An OperationCanceledException the caller did not ask for is an HTTP timeout.
        catch (Exception exception) when (exception is MailAccessException
            || (exception is OperationCanceledException && !context.RequestAborted.IsCancellationRequested))
        {
            // Other exception texts name tools of the desktop host, so they are not shown.
            return Failed(exception is MailAccessException { Kind: MailAccessErrorKind.MailScopeNotGranted }
                ? exception.Message
                : $"Sign-in with {provider.DisplayName} failed. Start it again from your application.");
        }

        completedSignIns.Add(pending.AuthorizeRequest, browser!, completed);
        return Results.Redirect("/authorize" + pending.AuthorizeRequest);
    }

    private static IResult IssueCode(
        OpenIddictRequest request,
        CompletedSignIn completed,
        IMailProvider provider,
        HttpServerSettings settings)
    {
        var identity = new ClaimsIdentity(provider.Name);
        identity.SetClaim(TokenClaims.Username, completed.Username);
        identity.SetClaim(TokenClaims.Provider, provider.Name);

        var principal = new ClaimsPrincipal(identity);
        TokenClaims.SetProviderTokens(principal, completed.Tokens);
        principal.SetScopes(OpenIddictConstants.Scopes.OfflineAccess);
        var resources = request.GetResources();
        principal.SetResources(resources.Length > 0 ? resources : [$"{settings.PublicUrl}/mcp"]);

        return Results.SignIn(principal, null, OpenIddictServerAspNetCoreDefaults.AuthenticationScheme);
    }

    private static IResult Failed(string message) =>
        Results.Text(message, "text/plain; charset=utf-8", statusCode: StatusCodes.Status400BadRequest);

    // Classes, not records: both hold secrets that a generated ToString would print.
    public sealed class PendingSignIn(string authorizeRequest, string codeVerifier)
    {
        public string AuthorizeRequest { get; } = authorizeRequest;

        public string CodeVerifier { get; } = codeVerifier;
    }

    public sealed class CompletedSignIn(string username, OAuthTokens tokens)
    {
        public string Username { get; } = username;

        public OAuthTokens Tokens { get; } = tokens;
    }
}
