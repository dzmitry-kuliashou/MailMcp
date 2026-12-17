using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Protocol;
using SeznamMailMcp.Email;

var builder = Host.CreateApplicationBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);

builder.Services
    .AddOptions<SeznamMailOptions>()
    .Configure<IConfiguration>((options, configuration) =>
    {
        options.ImapHost = configuration["SEZNAM_IMAP_HOST"];
        options.ImapPort = configuration["SEZNAM_IMAP_PORT"];
        options.ImapUsername = configuration["SEZNAM_IMAP_USERNAME"];
        options.ImapPassword = configuration["SEZNAM_IMAP_PASSWORD"];
        options.MaxBodyBytes = configuration["SEZNAM_MAX_BODY_BYTES"];
        options.MaxAttachmentBytes = configuration["SEZNAM_MAX_ATTACHMENT_BYTES"];
        options.MaxPageSize = configuration["SEZNAM_MAX_PAGE_SIZE"];
        options.ImapConnectTimeoutSeconds = configuration["SEZNAM_IMAP_CONNECT_TIMEOUT_SECONDS"];
        options.ImapOperationTimeoutSeconds = configuration["SEZNAM_IMAP_OPERATION_TIMEOUT_SECONDS"];
    })
    .ValidateOnStart();
builder.Services.AddSingleton<IValidateOptions<SeznamMailOptions>, SeznamMailOptionsValidator>();
builder.Services.AddSingleton(sp => SeznamMailOptionsValidator.Resolve(sp.GetRequiredService<IOptions<SeznamMailOptions>>().Value));
builder.Services.AddSeznamMailImap();

builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly()
    .WithListToolsHandler((_, _) => ValueTask.FromResult(new ListToolsResult { Tools = [] }));

var host = builder.Build();

try
{
    _ = host.Services.GetRequiredService<IOptions<SeznamMailOptions>>().Value;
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
