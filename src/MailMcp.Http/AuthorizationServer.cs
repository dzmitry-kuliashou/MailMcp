using Microsoft.IdentityModel.Tokens;
using OpenIddict.Validation.AspNetCore;
using MailMcp.Http.Tokens;
using static OpenIddict.Abstractions.OpenIddictConstants;
using static OpenIddict.Server.OpenIddictServerEvents;

namespace MailMcp.Http;

/// <summary>
/// OAuth server in OpenIddict degraded mode: nothing is stored, so codes and tokens carry everything themselves,
/// and the checks a database would back (client, redirect URI) are done by the handlers here.
/// </summary>
public static class AuthorizationServer
{
    /// <summary>The authentication scheme that checks access tokens issued here.</summary>
    public const string TokenScheme = OpenIddictValidationAspNetCoreDefaults.AuthenticationScheme;

    public static IServiceCollection AddMailAuthorizationServer(this IServiceCollection services, HttpServerSettings settings)
    {
        // Clients differ in whether they keep a trailing slash on the resource.
        string[] resources = [$"{settings.PublicUrl}/mcp", $"{settings.PublicUrl}/mcp/"];

        services.AddOpenIddict()
            .AddServer(options =>
            {
                options.EnableDegradedMode();
                options.SetIssuer(new Uri(settings.PublicUrl));
                options.SetAuthorizationEndpointUris("authorize")
                    .SetTokenEndpointUris("token")
                    .SetRevocationEndpointUris("revoke");

                options.AllowAuthorizationCodeFlow()
                    .AllowRefreshTokenFlow()
                    .RequireProofKeyForCodeExchange();
                options.Configure(server => server.CodeChallengeMethods.Remove(CodeChallengeMethods.Plain));
                options.RegisterScopes(Scopes.OfflineAccess);
                options.RegisterResources(resources);

                // The first key that was added encrypts new tokens; the previous one still reads old ones.
                options.AddEncryptionKey(new SymmetricSecurityKey(settings.EncryptionKey));
                if (settings.PreviousEncryptionKey is { } previous)
                {
                    options.AddEncryptionKey(new SymmetricSecurityKey(previous));
                }

                options.AddSigningKey(new RsaSecurityKey(settings.SigningKey));

                var aspNetCore = options.UseAspNetCore()
                    .EnableAuthorizationEndpointPassthrough()
                    .EnableTokenEndpointPassthrough();
                // The settings accept plain HTTP for a loopback address only.
                if (settings.PublicUrl.StartsWith("http://", StringComparison.Ordinal))
                {
                    aspNetCore.DisableTransportSecurityRequirement();
                }

                options.AddEventHandler<ValidateAuthorizationRequestContext>(handler => handler.UseInlineHandler(context =>
                {
                    if (context.ClientId != settings.ClientId)
                    {
                        context.Reject(Errors.InvalidClient, "Unknown client.");
                    }
                    else if (!settings.RedirectUris.Contains(context.RedirectUri, StringComparer.Ordinal))
                    {
                        context.Reject(Errors.InvalidRequest, "The redirect URI is not allowed.");
                    }

                    return default;
                }));
                options.AddEventHandler<ValidateTokenRequestContext>(handler => handler.UseInlineHandler(context =>
                {
                    if (context.ClientId != settings.ClientId)
                    {
                        context.Reject(Errors.InvalidClient, "Unknown client.");
                    }

                    return default;
                }));
                options.AddEventHandler<ValidateRevocationRequestContext>(handler => handler.UseInlineHandler(context =>
                {
                    if (context.ClientId != settings.ClientId)
                    {
                        context.Reject(Errors.InvalidClient, "Unknown client.");
                    }

                    return default;
                }));

                options.AddEventHandler<HandleRevocationRequestContext>(handler =>
                    handler.UseSingletonHandler<TokenRevocation>());

                // The client is public, which OpenIddict does not advertise by itself.
                options.AddEventHandler<HandleConfigurationRequestContext>(handler => handler.UseInlineHandler(context =>
                {
                    context.TokenEndpointAuthenticationMethods.Add(ClientAuthenticationMethods.None);
                    context.RevocationEndpointAuthenticationMethods.Add(ClientAuthenticationMethods.None);
                    return default;
                }));
            })
            .AddValidation(options =>
            {
                options.UseLocalServer();
                options.AddAudiences(resources);
                options.UseAspNetCore();
            });

        return services;
    }
}
