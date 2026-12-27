using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MailMcp.Email.OAuth;
using MailMcp.Email.Providers;
using MailMcp.Http;
using MailMcp.Http.SignIn;

namespace MailMcp.Tests.Unit.Http;

/// <summary>The sign-in and token endpoints on a local port, with the mail provider stubbed out.</summary>
internal sealed class SignInServer : IAsyncDisposable
{
    public const string Cookie = "mailmcp-signin-fake";

    private const string ClientRedirectUri = "http://localhost:8765/callback";

    private readonly WebApplication _app;
    private readonly HttpClient _client = new(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false });

    private SignInServer(WebApplication app, HttpServerSettings settings, StubProviderEndpoints provider, CapturedLog log)
    {
        _app = app;
        Settings = settings;
        Provider = provider;
        Log = log;
    }

    public HttpServerSettings Settings { get; }

    public StubProviderEndpoints Provider { get; }

    public CapturedLog Log { get; }

    public string Url => _app.Urls.Single();

    private string ProviderName => _app.Services.GetRequiredService<IMailProvider>().Name;

    public static Dictionary<string, string?> NewKeys()
    {
        using var signingKey = RSA.Create(2048);
        return new Dictionary<string, string?>
        {
            ["MAILMCP_TOKEN_ENCRYPTION_KEY"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            ["MAILMCP_TOKEN_SIGNING_KEY"] = signingKey.ExportPkcs8PrivateKeyPem(),
        };
    }

    public static async Task<SignInServer> StartAsync(
        string providerName = "fake",
        Dictionary<string, string?>? keys = null,
        string? requiredScope = null)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(keys ?? NewKeys()).Build();
        Assert.True(HttpServerSettings.TryLoad(configuration, out var settings, out _));

        var provider = new StubProviderEndpoints();
        var log = new CapturedLog();
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(log);
        // As in the server's own startup: request logs carry query strings.
        builder.Logging.AddFilter("Microsoft.AspNetCore.Hosting.Diagnostics", LogLevel.Warning);
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        // Keeps the antiforgery keys out of the profile of whoever runs the tests.
        builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
        builder.Services.AddSingleton(settings);
        builder.Services.AddSingleton<IMailProvider>(new NamedProvider(providerName, requiredScope));
        builder.Services.AddSingleton(new HttpClient(provider));
        builder.Services.AddMailAuthorizationServer(settings);
        builder.Services.AddProviderSignIn(settings);
        var app = builder.Build();
        app.UseAuthentication();
        app.MapProviderSignIn(providerName);
        await app.StartAsync();
        return new SignInServer(app, settings, provider, log);
    }

    public static string AuthorizePath(string? codeChallenge = null) =>
        "/authorize?response_type=code&client_id=mail-mcp&redirect_uri=" +
        Uri.EscapeDataString(ClientRedirectUri) + "&code_challenge_method=S256&code_challenge=" +
        (codeChallenge ?? Pkce.Create().Challenge);

    /// <summary>Accepts the consent page; the result is the state and cookie the provider's callback needs.</summary>
    public async Task<(string State, string Cookie)> StartSignInAsync(string? codeChallenge = null)
    {
        var consent = await SendAsync(HttpMethod.Get, AuthorizePath(codeChallenge), cookie: null);
        var fields = Regex
            .Matches(await consent.Content.ReadAsStringAsync(), "<input type=\"hidden\" name=\"([^\"]*)\" value=\"([^\"]*)\">")
            .Select(match => KeyValuePair.Create(
                WebUtility.HtmlDecode(match.Groups[1].Value),
                WebUtility.HtmlDecode(match.Groups[2].Value)))
            .ToArray();

        var redirect = await SendAsync(HttpMethod.Post, "/authorize", SetCookie(consent), new FormUrlEncodedContent(fields));

        Assert.Equal(HttpStatusCode.Redirect, redirect.StatusCode);
        Assert.Contains(
            "redirect_uri=" + Uri.EscapeDataString($"http://127.0.0.1:5080/oauth/{ProviderName}/callback/") + "&",
            redirect.Headers.Location!.Query);
        var state = Regex.Match(redirect.Headers.Location!.Query, "[?&]state=([^&]*)").Groups[1].Value;
        return (state, SetCookie(redirect));
    }

    /// <summary>The whole sign-in, from the consent page to the client's tokens.</summary>
    public async Task<JsonElement> SignInAsync()
    {
        var pkce = Pkce.Create();
        var (state, cookie) = await StartSignInAsync(pkce.Challenge);
        var callback = await SendAsync(HttpMethod.Get, $"/oauth/{ProviderName}/callback/?code=provider-code&state={state}", cookie);
        var answer = await SendAsync(HttpMethod.Get, callback.Headers.Location!.OriginalString, cookie);
        var code = Regex.Match(answer.Headers.Location!.Query, "[?&]code=([^&]*)").Groups[1].Value;

        var (status, body) = await PostAsync(
            "/token",
            ("grant_type", "authorization_code"),
            ("code", Uri.UnescapeDataString(code)),
            ("redirect_uri", ClientRedirectUri),
            ("code_verifier", pkce.Verifier));
        Assert.Equal(HttpStatusCode.OK, status);
        return body;
    }

    public Task<(HttpStatusCode Status, JsonElement Body)> RefreshAsync(string refreshToken) =>
        PostAsync("/token", ("grant_type", "refresh_token"), ("refresh_token", refreshToken));

    public Task<(HttpStatusCode Status, JsonElement Body)> RevokeAsync(string token) =>
        PostAsync("/revoke", ("token", token));

    public async Task<HttpResponseMessage> SendAsync(
        HttpMethod method, string path, string? cookie, HttpContent? content = null)
    {
        using var request = new HttpRequestMessage(method, Url + path) { Content = content };
        if (cookie is not null)
        {
            request.Headers.Add("Cookie", cookie);
        }

        return await _client.SendAsync(request);
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        await _app.DisposeAsync();
    }

    private async Task<(HttpStatusCode Status, JsonElement Body)> PostAsync(
        string path, params (string Name, string Value)[] fields)
    {
        var form = new FormUrlEncodedContent(fields
            .Append(("client_id", "mail-mcp"))
            .Select(field => KeyValuePair.Create(field.Item1, field.Item2)));
        var response = await SendAsync(HttpMethod.Post, path, cookie: null, form);
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, text.Length == 0 ? default : JsonDocument.Parse(text).RootElement);
    }

    private static string SetCookie(HttpResponseMessage response) =>
        Assert.Single(response.Headers.GetValues("Set-Cookie")).Split(';')[0];

    private sealed class NamedProvider(string name, string? requiredScope) : IMailProvider
    {
        private readonly FakeMailProvider _fake = new();

        public string Name => name;

        public string DisplayName => _fake.DisplayName;

        public ImapEndpoint ImapEndpoint => _fake.ImapEndpoint;

        public OAuthDescriptor OAuth => _fake.OAuth with { RequiredScope = requiredScope };

        public Task<string> GetUsernameAsync(string accessToken, CancellationToken cancellationToken) =>
            _fake.GetUsernameAsync(accessToken, cancellationToken);
    }
}

internal sealed record ProviderCall(string Path, string Body, string? Bearer);

/// <summary>Records the calls to the mail provider and answers them; nothing leaves the machine.</summary>
internal sealed class StubProviderEndpoints : HttpMessageHandler
{
    public List<ProviderCall> Calls { get; } = [];

    public Func<ProviderCall, HttpResponseMessage> Respond { get; set; } =
        _ => Tokens("provider-access-1", "provider-refresh-1");

    public static HttpResponseMessage Tokens(string accessToken, string refreshToken, int expiresIn = 3600) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(
                JsonSerializer.Serialize(new { access_token = accessToken, refresh_token = refreshToken, expires_in = expiresIn }),
                Encoding.UTF8,
                "application/json"),
        };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var call = new ProviderCall(
            request.RequestUri!.AbsolutePath,
            request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken),
            request.Headers.Authorization?.Parameter);
        Calls.Add(call);
        return Respond(call);
    }
}

internal sealed class CapturedLog : ILoggerProvider, ILogger
{
    public ConcurrentQueue<string> Lines { get; } = new();

    public ILogger CreateLogger(string categoryName) => this;

    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
        Lines.Enqueue($"{formatter(state, exception)} {exception}");

    public void Dispose()
    {
    }
}
