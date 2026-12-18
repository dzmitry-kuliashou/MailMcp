using Microsoft.Extensions.DependencyInjection;
using MailMcp.Email.Abstractions;
using MailMcp.Email.Imap;

namespace MailMcp.Email.DependencyInjection;

public static class EmailServiceCollectionExtensions
{
    public static IServiceCollection AddMailImap(this IServiceCollection services)
    {
        services.AddSingleton<IImapSessionFactory, MailKitImapSessionFactory>();
        services.AddSingleton<IImapConnection, ImapConnectionService>();
        return services;
    }
}
