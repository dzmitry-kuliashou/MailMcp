using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MailMcp.Email.Providers;
using MailMcp.Http;
using MailMcp.Http.SignIn;

namespace MailMcp.Tests.Unit.Http;

public class AuthorizationServerTests
{
    private const string Redirect = "http://localhost:8765/callback";

    [Theory]
    [InlineData("other-client", Redirect, HttpStatusCode.Unauthorized, "invalid_client")]
    [InlineData("mail-mcp", "http://localhost:9999/callback", HttpStatusCode.BadRequest, "invalid_request")]
    // Passes the checks and reaches the sign-in endpoint, which this server does not map.
    [InlineData("mail-mcp", Redirect, HttpStatusCode.NotFound, null)]
    public async Task OnlyTheKnownClientAndRedirectUriPass(string clientId, string redirectUri, HttpStatusCode status, string? error)
    {
        await using var app = await StartServerAsync();
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false });

        var response = await client.GetAsync(
            $"{app.Urls.Single()}/authorize?response_type=code&client_id={clientId}&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
            $"&code_challenge={new string('a', 43)}&code_challenge_method=S256");

        Assert.Equal(status, response.StatusCode);
        Assert.Null(response.Headers.Location);
        if (error is not null)
        {
            Assert.Contains(error, await response.Content.ReadAsStringAsync());
        }
    }

    private static async Task<WebApplication> StartServerAsync()
    {
        using var signingKey = RSA.Create(2048);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["SEZNAM_OAUTH_CLIENT_ID"] = "client-id",
            ["SEZNAM_OAUTH_CLIENT_SECRET"] = "client-secret",
            ["MAILMCP_TOKEN_ENCRYPTION_KEY"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            ["MAILMCP_TOKEN_SIGNING_KEY"] = signingKey.ExportPkcs8PrivateKeyPem(),
        }).Build();
        Assert.True(HttpServerSettings.TryLoad(configuration, out var settings, out _));

        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        // The Development environment validates every service on build, so the revocation handler's needs are here too.
        builder.Services.AddSingleton<IMailProvider>(new FakeMailProvider());
        builder.Services.AddSingleton(new HttpClient());
        builder.Services.AddMailAuthorizationServer(settings);
        builder.Services.AddProviderSignIn(settings);
        var app = builder.Build();
        app.UseAuthentication();
        await app.StartAsync();
        return app;
    }
}
