using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MailMcp.Email.Abstractions;
using MailMcp.Email.Configuration;
using MailMcp.Email.Folders;
using MailMcp.Email.Imap;
using MailMcp.Email.Messages;
using MailMcp.Email.OAuth;
using MailMcp.Email.Providers;
using MailMcp.Email.Search;

namespace MailMcp.Email.DependencyInjection;

public static class EmailServiceCollectionExtensions
{
    public static IServiceCollection AddMailOptions(this IServiceCollection services)
    {
        services
            .AddOptions<MailOptions>()
            .Configure<IConfiguration>((options, configuration) =>
            {
                options.MaxBodyBytes = configuration["MAILMCP_MAX_BODY_BYTES"];
                options.MaxAttachmentBytes = configuration["MAILMCP_MAX_ATTACHMENT_BYTES"];
                options.MaxPageSize = configuration["MAILMCP_MAX_PAGE_SIZE"];
                options.ImapConnectTimeoutSeconds = configuration["MAILMCP_IMAP_CONNECT_TIMEOUT_SECONDS"];
                options.ImapOperationTimeoutSeconds = configuration["MAILMCP_IMAP_OPERATION_TIMEOUT_SECONDS"];
                options.OAuthListenAddress = configuration["MAILMCP_OAUTH_LISTEN_ADDRESS"];
            })
            .ValidateOnStart();
        services.AddSingleton<IValidateOptions<MailOptions>, MailOptionsValidator>();
        services.AddSingleton(sp => MailOptionsValidator.Resolve(sp.GetRequiredService<IOptions<MailOptions>>().Value));
        return services;
    }

    public static IServiceCollection AddMailLogin(this IServiceCollection services)
    {
        services.AddSingleton(sp => new LoginSettings(sp.GetRequiredService<MailSettings>().OAuthListenAddress));
        services.AddSingleton<IBrowserLauncher, SystemBrowserLauncher>();
        services.AddSingleton<LoginFlow>();
        services.AddSingleton<LoginCommand>();
        return services;
    }

    public static IServiceCollection AddMailImap(this IServiceCollection services)
    {
        services.AddSingleton(new HttpClient());
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<ITokenStore>(sp => new FileTokenStore(
            FileTokenStore.DefaultDirectory(),
            sp.GetRequiredService<IMailProvider>().Name));
        services.AddSingleton(sp =>
        {
            var provider = sp.GetRequiredService<IMailProvider>();
            return new OAuthTokenClient(
                sp.GetRequiredService<HttpClient>(),
                provider.OAuth,
                provider.OAuth.ClientId,
                provider.OAuth.ClientSecret,
                sp.GetRequiredService<TimeProvider>());
        });
        services.AddSingleton<OAuthTokenService>();
        services.AddSingleton<LogoutService>();
        services.AddSingleton<IImapAuthenticator, OAuthImapAuthenticator>();
        services.AddSingleton<IImapClientFactory, ImapClientFactory>();
        services.AddSingleton<IImapSessionFactory, MailKitImapSessionFactory>();
        services.AddSingleton<IImapConnection, ImapConnectionService>();
        services.AddSingleton<IMailFolderService, MailFolderService>();
        services.AddSingleton<IMailSearchService, MailSearchService>();
        services.AddSingleton<IMailMessageService, MailMessageService>();
        services.AddSingleton<IMailAttachmentService, MailAttachmentService>();
        return services;
    }

    /// <summary>
    /// Mail access for a host where every request brings its own token. Everything that holds a session is scoped,
    /// so no request can reach another one's mailbox. The scope has to be disposed asynchronously.
    /// </summary>
    public static IServiceCollection AddMailImapPerRequest(
        this IServiceCollection services,
        Func<IServiceProvider, MailRequestIdentity> identity)
    {
        services.AddScoped(identity);
        services.AddScoped<IImapAuthenticator, RequestImapAuthenticator>();
        services.AddSingleton<IImapClientFactory, ImapClientFactory>();
        services.AddScoped<IImapSessionFactory, MailKitImapSessionFactory>();
        services.AddScoped<IImapConnection, ImapConnectionService>();
        services.AddScoped<IMailFolderService, MailFolderService>();
        services.AddScoped<IMailSearchService, MailSearchService>();
        services.AddScoped<IMailMessageService, MailMessageService>();
        services.AddScoped<IMailAttachmentService, MailAttachmentService>();
        return services;
    }
}
