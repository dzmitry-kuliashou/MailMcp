using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MailMcp.Email.Configuration;
using MailMcp.Email.DependencyInjection;
using MailMcp.Email.Gmail;
using MailMcp.Email.OAuth;
using MailMcp.Email.Seznam;
using MailMcp.Email.Providers;
using MailMcp.Tools;

var builder = Host.CreateApplicationBuilder(args);

builder.Logging.ClearProviders();
builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace);

var selection = ProviderSelector.Select(
    builder.Configuration["provider"],
    builder.Configuration["MAILMCP_PROVIDER"],
    new Dictionary<string, bool>
    {
        ["seznam"] = !string.IsNullOrWhiteSpace(builder.Configuration["SEZNAM_OAUTH_CLIENT_ID"]),
        ["gmail"] = !string.IsNullOrWhiteSpace(builder.Configuration["GMAIL_OAUTH_CLIENT_ID"]),
    });
if (selection.Error is not null)
{
    Console.Error.WriteLine("Configuration error:");
    Console.Error.WriteLine(selection.Error);
    return 1;
}

builder.Services.AddMailOptions();
builder.Services.AddMailImap();
if (selection.Name == "seznam")
{
    builder.Services.AddSeznamProvider(builder.Configuration);
}
else if (selection.Name == "gmail")
{
    builder.Services.AddGmailProvider(builder.Configuration);
}

builder.Services.AddMailLogin();

if (args is ["login", ..])
{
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

builder.Services.AddMailServerInstructions();
builder.Services
    .AddMcpServer()
    .WithStdioServerTransport()
    .WithToolsFromAssembly()
    .WithToolsFromAssembly(typeof(ListFoldersTool).Assembly);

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
