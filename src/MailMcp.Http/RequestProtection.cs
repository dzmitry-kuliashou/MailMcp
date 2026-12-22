using Microsoft.AspNetCore.HostFiltering;
using Microsoft.Net.Http.Headers;

namespace MailMcp.Http;

/// <summary>
/// Keeps web pages from reaching the server: a request must be addressed to the public host, and one that a browser
/// sends on behalf of a page must come from the server's own pages. This also covers DNS rebinding.
/// </summary>
public static class RequestProtection
{
    public static IServiceCollection AddHostRestriction(this IServiceCollection services, HttpServerSettings settings)
    {
        var host = new Uri(settings.PublicUrl).Host;
        // PostConfigure, so that an AllowedHosts setting cannot widen it.
        services.PostConfigure<HostFilteringOptions>(options => options.AllowedHosts = [host]);
        return services;
    }

    /// <summary>Must run before authentication, which already answers the token and revocation endpoints.</summary>
    public static IApplicationBuilder UseOriginValidation(this IApplicationBuilder app, HttpServerSettings settings) =>
        app.Use((context, next) =>
        {
            // Clients that are not browsers send no Origin.
            if (context.Request.Headers.TryGetValue(HeaderNames.Origin, out var origin)
                && !string.Equals(origin.ToString(), settings.PublicUrl, StringComparison.OrdinalIgnoreCase))
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            }

            return next(context);
        });
}
