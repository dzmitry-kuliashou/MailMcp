using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MailMcp.Email.Providers;

namespace MailMcp.Email.Gmail;

public static class GmailServiceCollectionExtensions
{
    public static IServiceCollection AddGmailProvider(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<GmailOptions>()
            .Configure(options =>
            {
                options.ClientId = configuration["GMAIL_OAUTH_CLIENT_ID"];
                options.ClientSecret = configuration["GMAIL_OAUTH_CLIENT_SECRET"];
            })
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<GmailOptions>, GmailOptionsValidator>();
        services.AddSingleton<IMailProvider>(sp => new GmailMailProvider(
            sp.GetRequiredService<HttpClient>(),
            sp.GetRequiredService<IOptions<GmailOptions>>().Value));
        return services;
    }
}
