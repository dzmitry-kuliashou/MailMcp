using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using ModelContextProtocol;
using MailMcp.AuthTools;
using MailMcp.Email.Abstractions;
using MailMcp.Email.OAuth;
using MailMcp.Email.Providers;

namespace MailMcp.Tests.Unit.AuthTools;

public sealed class LoginToolTests : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    private readonly MemoryTokenStore _store = new();
    private readonly CountingImapConnection _connection = new();
    private readonly FakeBrowser _browser = new();
    private readonly FakeLifetime _lifetime = new();
    private readonly LoopbackProvider _provider = new(FreePort());
    private readonly LoginFlow _flow;
    private readonly LoginTool _tool;

    public LoginToolTests()
    {
        var handler = new StubHttpMessageHandler((_, _) => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(
                """{"access_token":"access-1","refresh_token":"refresh-1","expires_in":3600}""",
                Encoding.UTF8,
                "application/json"),
        });
        var client = new OAuthTokenClient(
            new HttpClient(handler), _provider.OAuth, _provider.OAuth.ClientId, _provider.OAuth.ClientSecret, TimeProvider.System);
        _flow = new LoginFlow(
            _provider,
            client,
            _store,
            new OAuthTokenService(client, _store, TimeProvider.System),
            _connection,
            new LoginSettings("127.0.0.1"));
        _tool = new LoginTool(_flow, _browser, _lifetime, NullLogger<LoginTool>.Instance);
    }

    /// <summary>Ends a pending attempt, so that its port is released.</summary>
    public void Dispose() => _lifetime.StopApplication();

    [Fact]
    public async Task ReturnsTheUrlThatItOpensInTheBrowser()
    {
        var result = await _tool.LoginAsync();

        var opened = Assert.Single(_browser.Opened);
        Assert.Equal(opened.AbsoluteUri, result.AuthorizeUrl);
        Assert.StartsWith(_provider.OAuth.AuthorizeUri.AbsoluteUri, result.AuthorizeUrl);
    }

    [Fact]
    public async Task SecondCallWhilePendingReturnsTheSameUrl()
    {
        var first = await _tool.LoginAsync();

        var second = await _tool.LoginAsync();

        Assert.Equal(first.AuthorizeUrl, second.AuthorizeUrl);
    }

    [Fact]
    public async Task OccupiedRedirectPortIsReported()
    {
        using var occupant = new TcpListener(IPAddress.Loopback, _provider.OAuth.RedirectUri.Port);
        occupant.Start();

        await Assert.ThrowsAsync<McpException>(() => _tool.LoginAsync());

        Assert.Empty(_browser.Opened);
    }

    [Fact]
    public async Task RedirectWithACodeSavesTheCredentialAndResetsTheConnection()
    {
        var result = await _tool.LoginAsync();
        // While an attempt is pending, Start hands out that attempt.
        var completion = _flow.Start(_lifetime.ApplicationStopping).Completion;
        var state = new Uri(result.AuthorizeUrl).Query.TrimStart('?')
            .Split('&')
            .Single(part => part.StartsWith("state=", StringComparison.Ordinal));

        using var redirect = new HttpClient(new SocketsHttpHandler { UseProxy = false });
        using var response = await redirect.GetAsync($"{_provider.OAuth.RedirectUri}?code=code-1&{state}")
            .WaitAsync(Timeout);

        Assert.Equal(LoginResult.Success, await completion.WaitAsync(Timeout));
        Assert.Equal(new StoredCredentials("user@example.test", "refresh-1"), _store.Credentials);
        Assert.Equal(1, _connection.Resets);
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }

    private sealed class LoopbackProvider(int port) : IMailProvider
    {
        private readonly FakeMailProvider _fake = new();

        public string Name => _fake.Name;

        public string DisplayName => _fake.DisplayName;

        public ImapEndpoint ImapEndpoint => _fake.ImapEndpoint;

        public OAuthDescriptor OAuth => _fake.OAuth with { RedirectUri = new Uri($"http://127.0.0.1:{port}/callback/") };

        public Task<string> GetUsernameAsync(string accessToken, CancellationToken cancellationToken) =>
            _fake.GetUsernameAsync(accessToken, cancellationToken);
    }

    private sealed class FakeBrowser : IBrowserLauncher
    {
        public List<Uri> Opened { get; } = [];

        public bool TryOpen(Uri uri)
        {
            Opened.Add(uri);
            return true;
        }
    }

    private sealed class FakeLifetime : IHostApplicationLifetime
    {
        private readonly CancellationTokenSource _stopping = new();

        public CancellationToken ApplicationStarted => CancellationToken.None;

        public CancellationToken ApplicationStopping => _stopping.Token;

        public CancellationToken ApplicationStopped => CancellationToken.None;

        public void StopApplication() => _stopping.Cancel();
    }
}

internal sealed class MemoryTokenStore : ITokenStore
{
    public StoredCredentials? Credentials { get; set; }

    public Exception? DeleteFailure { get; init; }

    public Task<StoredCredentials?> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(Credentials);

    public Task SaveAsync(StoredCredentials credentials, CancellationToken cancellationToken)
    {
        Credentials = credentials;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(CancellationToken cancellationToken)
    {
        if (DeleteFailure is not null)
        {
            return Task.FromException(DeleteFailure);
        }

        Credentials = null;
        return Task.CompletedTask;
    }
}

internal sealed class CountingImapConnection : IImapConnection
{
    public int Resets { get; private set; }

    public Task<T> RunAsync<T>(Func<IImapSession, CancellationToken, Task<T>> operation, CancellationToken cancellationToken) =>
        throw new NotSupportedException();

    public Task ResetAsync()
    {
        Resets++;
        return Task.CompletedTask;
    }
}
