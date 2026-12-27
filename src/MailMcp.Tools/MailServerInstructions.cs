using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;
using MailMcp.Email.Providers;

namespace MailMcp.Tools;

public static class MailServerInstructions
{
    /// <summary>Tells the client which mailbox this server reads, so two servers with the same tools can be told apart.</summary>
    public static IServiceCollection AddMailServerInstructions(this IServiceCollection services)
    {
        services.AddOptions<McpServerOptions>().Configure<IMailProvider>((options, provider) =>
            options.ServerInstructions = $"Read-only access to the user's {provider.DisplayName} mailbox.");
        return services;
    }
}
