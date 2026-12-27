using Microsoft.Extensions.Options;
using MailMcp.Email.DependencyInjection;
using MailMcp.Email.Gmail;
using MailMcp.Email.Providers;
using MailMcp.Email.Seznam;
using MailMcp.Http;
using MailMcp.Http.SignIn;
using MailMcp.Http.Tokens;
using MailMcp.Tools;
using ModelContextProtocol.AspNetCore.Authentication;
using ModelContextProtocol.Authentication;

var builder = WebApplication.CreateBuilder(args);

// Added last, so a mounted secret wins over an environment variable.
builder.Configuration.AddKeyPerFile("/run/secrets", optional: true);

var selection = ProviderSelector.Select(
    builder.Configuration["provider"],
    builder.Configuration["MAILMCP_PROVIDER"],
    new Dictionary<string, bool>
    {
        ["seznam"] = !string.IsNullOrWhiteSpace(builder.Configuration["SEZNAM_OAUTH_CLIENT_ID"]),
        ["gmail"] = !string.IsNullOrWhiteSpace(builder.Configuration["GMAIL_OAUTH_CLIENT_ID"]),
    });

if (!HttpServerSettings.TryLoad(builder.Configuration, out var settings, out var errors) || selection.Error is not null)
{
    Console.Error.WriteLine("Configuration error:");
    foreach (var error in selection.Error is null ? errors : [selection.Error, .. errors])
    {
        Console.Error.WriteLine(error);
    }

    return 1;
}

builder.Services.AddSingleton(settings);
builder.Services.AddHostRestriction(settings);
builder.Services.AddMailAuthorizationServer(settings);
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton(new HttpClient());
builder.Services.AddMailOptions();
if (selection.Name == "seznam")
{
    builder.Services.AddSeznamProvider(builder.Configuration);
}
else if (selection.Name == "gmail")
{
    builder.Services.AddGmailProvider(builder.Configuration);
}

builder.Services.AddMailImapPerRequest(TokenClaims.ReadIdentity);
builder.Services.AddProviderSignIn(settings);
// Request logs include the query string, which on the sign-in callback carries the provider's code.
builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
var publicUrl = settings.PublicUrl;

// An explicit address, from --urls or ASPNETCORE_URLS, wins: in a container the server listens on another interface.
if (string.IsNullOrEmpty(builder.Configuration["urls"]))
{
    builder.WebHost.UseUrls(publicUrl);
}

// The MCP scheme only answers challenges; tokens are checked by the scheme it forwards to.
builder.Services
    .AddAuthentication(McpAuthenticationDefaults.AuthenticationScheme)
    .AddMcp(options =>
    {
        options.ForwardAuthenticate = AuthorizationServer.TokenScheme;
        options.ResourceMetadata = new ProtectedResourceMetadata
        {
            Resource = $"{publicUrl}/mcp",
            AuthorizationServers = { $"{publicUrl}/" },
            ScopesSupported = ["offline_access"],
        };
    });
builder.Services.AddAuthorization();

builder.Services.AddMailServerInstructions();
builder.Services
    .AddMcpServer()
    .WithHttpTransport(options => options.Stateless = true)
    .WithToolsFromAssembly(typeof(ListFoldersTool).Assembly);

var app = builder.Build();

app.UseOriginValidation(settings);
app.UseAuthentication();
app.UseAuthorization();
app.MapProviderSignIn(selection.Name!);
app.MapMcp("/mcp").RequireAuthorization();

try
{
    await app.RunAsync();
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
