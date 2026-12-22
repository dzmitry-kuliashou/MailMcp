using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MailMcp.Email.Providers;
using MailMcp.Http;

namespace MailMcp.Tests;

public class ProviderSignInTests
{
    private const string AuthorizePath =
        "/authorize?response_type=code&client_id=mail-mcp&redirect_uri=http%3A%2F%2Flocalhost%3A8765%2Fcallback" +
        "&code_challenge=aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa&code_challenge_method=S256";

    private const string SignInCookie = "mailmcp-signin";

    [Fact]
    public async Task ACallbackWithoutTheMatchingCookieOrStateIssuesNothing()
    {
        using var provider = new StubProviderEndpoints();
        await using var app = await StartServerAsync(provider);
        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });
        var server = app.Urls.Single();
        var (state, cookie) = await StartSignInAsync(client, server);
        var callback = $"{server}/oauth/fake/callback/?code=provider-code&state=";

        await AssertRejectedAsync(client, callback + state, cookie: null);
        await AssertRejectedAsync(client, callback + state, $"{SignInCookie}=another-browser");
        await AssertRejectedAsync(client, callback + "another-state", cookie);
        Assert.Equal(0, provider.Requests);

        // The same sign-in still completes, so the rejections above were due to what each request lacked.
        var accepted = await SendAsync(client, HttpMethod.Get, callback + state, cookie);
        Assert.Equal(HttpStatusCode.Redirect, accepted.StatusCode);
        Assert.StartsWith("/authorize?", accepted.Headers.Location!.OriginalString);
        Assert.Equal(1, provider.Requests);

        // And only the browser that signed in gets the code.
        var other = await SendAsync(client, HttpMethod.Get, server + accepted.Headers.Location.OriginalString, cookie: null);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
        Assert.Null(other.Headers.Location);

        var own = await SendAsync(client, HttpMethod.Get, server + accepted.Headers.Location.OriginalString, cookie);
        Assert.Equal(HttpStatusCode.Redirect, own.StatusCode);
        Assert.StartsWith("http://localhost:8765/callback?code=", own.Headers.Location!.OriginalString);
    }

    private static async Task<(string State, string Cookie)> StartSignInAsync(HttpClient client, string server)
    {
        var consent = await SendAsync(client, HttpMethod.Get, server + AuthorizePath, cookie: null);
        var fields = Regex
            .Matches(await consent.Content.ReadAsStringAsync(), "<input type=\"hidden\" name=\"([^\"]*)\" value=\"([^\"]*)\">")
            .Select(match => KeyValuePair.Create(
                WebUtility.HtmlDecode(match.Groups[1].Value),
                WebUtility.HtmlDecode(match.Groups[2].Value)))
            .ToArray();

        var redirect = await SendAsync(
            client, HttpMethod.Post, server + "/authorize", SetCookie(consent), new FormUrlEncodedContent(fields));

        Assert.Equal(HttpStatusCode.Redirect, redirect.StatusCode);
        Assert.Contains(
            "redirect_uri=" + Uri.EscapeDataString("http://127.0.0.1:5080/oauth/fake/callback/") + "&",
            redirect.Headers.Location!.Query);
        var state = Regex.Match(redirect.Headers.Location!.Query, "[?&]state=([^&]*)").Groups[1].Value;
        return (state, SetCookie(redirect));
    }

    private static async Task AssertRejectedAsync(HttpClient client, string url, string? cookie)
    {
        var response = await SendAsync(client, HttpMethod.Get, url, cookie);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(response.Headers.Location);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client, HttpMethod method, string url, string? cookie, HttpContent? content = null)
    {
        using var request = new HttpRequestMessage(method, url) { Content = content };
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        return await client.SendAsync(request);
    }

    private static string SetCookie(HttpResponseMessage response) =>
        Assert.Single(response.Headers.GetValues("Set-Cookie")).Split(';')[0];

    private static async Task<WebApplication> StartServerAsync(StubProviderEndpoints provider)
    {
        using var signingKey = RSA.Create(2048);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["MAILMCP_TOKEN_ENCRYPTION_KEY"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            ["MAILMCP_TOKEN_SIGNING_KEY"] = signingKey.ExportPkcs8PrivateKeyPem(),
        }).Build();
        Assert.True(HttpServerSettings.TryLoad(configuration, out var settings, out _));

        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        // Keeps the antiforgery keys out of the profile of whoever runs the tests.
        builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        builder.Services.AddSingleton(settings);
        builder.Services.AddSingleton<IMailProvider, FakeMailProvider>();
        builder.Services.AddSingleton(new HttpClient(provider, disposeHandler: false));
        builder.Services.AddMailAuthorizationServer(settings);
        builder.Services.AddProviderSignIn(settings);
        var app = builder.Build();
        app.UseAuthentication();
        app.MapProviderSignIn("fake");
        await app.StartAsync();
        return app;
    }

    /// <summary>Answers the code exchange and counts the calls; nothing leaves the machine.</summary>
    private sealed class StubProviderEndpoints : HttpMessageHandler
    {
        public int Requests { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"access_token":"access","refresh_token":"refresh","expires_in":3600}""",
                    Encoding.UTF8,
                    "application/json"),
            });
        }
    }
}
