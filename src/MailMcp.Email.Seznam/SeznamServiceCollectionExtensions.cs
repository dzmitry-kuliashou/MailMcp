using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MailMcp.Email.Providers;

namespace MailMcp.Email.Seznam;

public static class SeznamServiceCollectionExtensions
{
    public static IServiceCollection AddSeznamProvider(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<SeznamOptions>()
            .Configure(options =>
            {
                options.ClientId = configuration["SEZNAM_OAUTH_CLIENT_ID"];
                options.ClientSecret = configuration["SEZNAM_OAUTH_CLIENT_SECRET"];
            })
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<SeznamOptions>, SeznamOptionsValidator>();
        services.AddSingleton<IMailProvider>(sp => new SeznamMailProvider(
            sp.GetRequiredService<HttpClient>(),
            sp.GetRequiredService<IOptions<SeznamOptions>>().Value));
        return services;
    }
}
