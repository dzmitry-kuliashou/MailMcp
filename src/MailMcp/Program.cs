using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using MailMcp.Email.Configuration;
using MailMcp.Email.DependencyInjection;
using MailMcp.Email.OAuth;
using MailMcp.Email.Seznam;
using MailMcp;

var builder = Host.CreateApplicationBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);

var selection = ProviderSelector.Select(
    builder.Configuration["provider"],
    builder.Configuration["MAILMCP_PROVIDER"],
    new Dictionary<string, bool>
    {
        ["seznam"] = !string.IsNullOrWhiteSpace(builder.Configuration["SEZNAM_OAUTH_CLIENT_ID"]),
    });
if (selection.Error is not null)
{
    Console.Error.WriteLine("Configuration error:");
    Console.Error.WriteLine(selection.Error);
    return 1;
}

builder.Services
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
builder.Services.AddSingleton<IValidateOptions<MailOptions>, MailOptionsValidator>();
builder.Services.AddSingleton(sp => MailOptionsValidator.Resolve(sp.GetRequiredService<IOptions<MailOptions>>().Value));
builder.Services.AddMailImap();
if (selection.Name == "seznam")
{
    builder.Services.AddSeznamProvider(builder.Configuration);
}

if (args is ["login", ..])
{
    builder.Services.AddMailLogin();
    using var loginHost = builder.Build();
    try
    {
        _ = loginHost.Services.GetRequiredService<IOptions<MailOptions>>().Value;
        await loginHost.StartAsync();
        return await loginHost.Services.GetRequiredService<LoginCommand>().RunAsync(CancellationToken.None);
    }
    catch (OptionsValidationException exception)
    {
        Console.Error.WriteLine("Configuration error:");
        foreach (var failure in exception.Failures)
        {
            Console.Error.WriteLine(failure);
        }

        return 1;
    }
}

builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly()
    .WithListToolsHandler((_, _) => ValueTask.FromResult(new ListToolsResult { Tools = [] }));

var host = builder.Build();

try
{
    _ = host.Services.GetRequiredService<IOptions<MailOptions>>().Value;
    await host.RunAsync();
    return 0;
}
catch (OptionsValidationException exception)
{
    Console.Error.WriteLine("Configuration error:");
    foreach (var failure in exception.Failures)
    {
        Console.Error.WriteLine(failure);
    }

    return 1;
}
