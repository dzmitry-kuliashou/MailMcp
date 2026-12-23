using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MailMcp.Http;

namespace MailMcp.Tests.Unit.Http;

public class RequestProtectionTests
{
    [Theory]
    [InlineData(null, HttpStatusCode.OK)]
    [InlineData("http://127.0.0.1:5080", HttpStatusCode.OK)]
    [InlineData("http://127.0.0.1:5081", HttpStatusCode.Forbidden)]
    [InlineData("http://localhost:5080", HttpStatusCode.Forbidden)]
    [InlineData("https://127.0.0.1:5080", HttpStatusCode.Forbidden)]
    [InlineData("https://example.test", HttpStatusCode.Forbidden)]
    [InlineData("null", HttpStatusCode.Forbidden)]
    public async Task OnlyTheServersOwnOriginIsAccepted(string? origin, HttpStatusCode expected)
    {
        await using var app = await StartServerAsync();
        using var client = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, app.Urls.Single() + "/");
        request.Headers.Host = "127.0.0.1:5080";
        if (origin is not null)
        {
            request.Headers.Add("Origin", origin);
        }

        var response = await client.SendAsync(request);

        Assert.Equal(expected, response.StatusCode);
    }

    [Theory]
    [InlineData("127.0.0.1:5080", HttpStatusCode.OK)]
    [InlineData("localhost:5080", HttpStatusCode.BadRequest)]
    [InlineData("rebound.example.test:5080", HttpStatusCode.BadRequest)]
    public async Task OnlyThePublicHostIsAccepted(string host, HttpStatusCode expected)
    {
        await using var app = await StartServerAsync();
        using var client = new HttpClient();
        using var request = new HttpRequestMessage(HttpMethod.Get, app.Urls.Single() + "/");
        request.Headers.Host = host;

        var response = await client.SendAsync(request);

        Assert.Equal(expected, response.StatusCode);
    }

    private static async Task<WebApplication> StartServerAsync()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(SignInServer.NewKeys()).Build();
        Assert.True(HttpServerSettings.TryLoad(configuration, out var settings, out _));

        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        // The restriction must hold even when configuration allows every host.
        builder.Configuration["AllowedHosts"] = "*";
        builder.Services.AddHostRestriction(settings);
        var app = builder.Build();
        app.UseOriginValidation(settings);
        app.MapGet("/", () => "reached");
        await app.StartAsync();
        return app;
    }
}
