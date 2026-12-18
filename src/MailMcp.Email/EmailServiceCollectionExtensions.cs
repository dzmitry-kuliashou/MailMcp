using Microsoft.Extensions.DependencyInjection;

namespace MailMcp.Email;

public static class EmailServiceCollectionExtensions
{
    public static IServiceCollection AddSeznamMailImap(this IServiceCollection services)
    {
        services.AddSingleton<IImapSessionFactory, MailKitImapSessionFactory>();
        services.AddSingleton<IImapConnection, ImapConnectionService>();
        return services;
    }
}
