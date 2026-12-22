using Microsoft.Extensions.Options;
using MailMcp.Email.DependencyInjection;
using MailMcp.Email.Seznam;
using MailMcp.Http;
using MailMcp.Tools;
using ModelContextProtocol.AspNetCore.Authentication;
using ModelContextProtocol.Authentication;

var builder = WebApplication.CreateBuilder(args);

// Added last, so a mounted secret wins over an environment variable.
builder.Configuration.AddKeyPerFile("/run/secrets", optional: true);

if (!HttpServerSettings.TryLoad(builder.Configuration, out var settings, out var errors))
{
    Console.Error.WriteLine("Configuration error:");
    foreach (var error in errors)
    {
        Console.Error.WriteLine(error);
    }

    return 1;
}

builder.Services.AddSingleton(settings);
builder.Services.AddMailAuthorizationServer(settings);
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton(new HttpClient());
builder.Services.AddMailOptions();
builder.Services.AddSeznamProvider(builder.Configuration);
builder.Services.AddMailImapPerRequest(TokenClaims.ReadIdentity);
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

builder.Services
    .AddMcpServer()
    .WithHttpTransport(options => options.Stateless = true)
    .WithToolsFromAssembly(typeof(ListFoldersTool).Assembly);

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();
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
