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
    private readonly StubHttpMessageHandler _handler;
    private readonly LoginFlow _flow;
    private readonly LoginTool _tool;
    private Func<HttpResponseMessage> _tokenResponse = () => Tokens("openid mail");

    public LoginToolTests()
    {
        _handler = new StubHttpMessageHandler((_, _) => _tokenResponse());
        var client = new OAuthTokenClient(
            new HttpClient(_handler), _provider.OAuth, _provider.OAuth.ClientId, _provider.OAuth.ClientSecret, TimeProvider.System);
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
        var (completion, redirectUri) = await StartSignInAsync();

        var saving = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _store.BeforeSave = () =>
        {
            saving.SetResult();
            return release.Task;
        };

        var response = GetPageAsync(redirectUri);
        await saving.Task.WaitAsync(Timeout);

        // The browser is answered only after the credential is saved.
        await Task.Delay(TimeSpan.FromMilliseconds(200));
        Assert.False(response.IsCompleted);
        release.SetResult();

        Assert.Contains("Sign-in finished. You can close this tab.", await response);
        Assert.Equal(new StoredCredentials("user@example.test", "refresh-1"), _store.Credentials);
        Assert.Equal(LoginResult.Success, await completion.WaitAsync(Timeout));
        Assert.Equal(1, _connection.Resets);
    }

    [Fact]
    public async Task MissingMailScopeIsShownInTheBrowserAndSavesNothing()
    {
        _tokenResponse = () => Tokens("openid");
        var (completion, redirectUri) = await StartSignInAsync();

        var page = await GetPageAsync(redirectUri);

        var result = await completion.WaitAsync(Timeout);
        Assert.Equal("Mailbox access was not granted. Sign in again and allow access to your mail.", result.Error);
        Assert.Contains(result.Error!, page);
        Assert.Null(_store.Credentials);
        Assert.Equal(0, _connection.Resets);
        // The code exchange is the only request: nothing is revoked.
        Assert.Single(_handler.RequestBodies);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task FailedExchangeShowsAGenericPage(bool timesOut)
    {
        _tokenResponse = () => timesOut
            ? throw new TaskCanceledException()
            : new HttpResponseMessage(HttpStatusCode.InternalServerError);
        var (completion, redirectUri) = await StartSignInAsync();

        var page = await GetPageAsync(redirectUri);

        Assert.Contains("Sign-in failed. You can close this tab.", page);
        Assert.NotNull((await completion.WaitAsync(Timeout)).Error);
        Assert.Null(_store.Credentials);
    }

    [Fact]
    public async Task UnexpectedFailureShowsAGenericPageAndFaultsTheAttempt()
    {
        _store.BeforeSave = () => throw new InvalidOperationException("disk");
        var (completion, redirectUri) = await StartSignInAsync();

        var page = await GetPageAsync(redirectUri);

        Assert.Contains("Sign-in failed. You can close this tab.", page);
        await Assert.ThrowsAsync<InvalidOperationException>(() => completion.WaitAsync(Timeout));
    }

    [Fact]
    public async Task ClosedTabDoesNotFailASavedSignIn()
    {
        var saving = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _store.BeforeSave = () =>
        {
            saving.SetResult();
            return release.Task;
        };
        var (completion, redirectUri) = await StartSignInAsync();

        using (var tab = new TcpClient())
        {
            await tab.ConnectAsync(IPAddress.Loopback, redirectUri.Port).WaitAsync(Timeout);
            await tab.GetStream().WriteAsync(Encoding.ASCII.GetBytes($"GET {redirectUri.PathAndQuery} HTTP/1.1\r\n\r\n"));
            await saving.Task.WaitAsync(Timeout);
            // Resets the connection, so that writing the response fails.
            tab.LingerState = new LingerOption(true, 0);
        }

        release.SetResult();

        Assert.Equal(LoginResult.Success, await completion.WaitAsync(Timeout));
        Assert.NotNull(_store.Credentials);
        Assert.Equal(1, _connection.Resets);
    }

    private async Task<(Task<LoginResult> Completion, Uri RedirectUri)> StartSignInAsync()
    {
        var result = await _tool.LoginAsync();
        // While an attempt is pending, Start hands out that attempt.
        var completion = _flow.Start(_lifetime.ApplicationStopping).Completion;
        var state = new Uri(result.AuthorizeUrl).Query.TrimStart('?')
            .Split('&')
            .Single(part => part.StartsWith("state=", StringComparison.Ordinal));
        return (completion, new Uri($"{_provider.OAuth.RedirectUri}?code=code-1&{state}"));
    }

    private static async Task<string> GetPageAsync(Uri redirectUri)
    {
        using var redirect = new HttpClient(new SocketsHttpHandler { UseProxy = false });
        return await redirect.GetStringAsync(redirectUri).WaitAsync(Timeout);
    }

    private static HttpResponseMessage Tokens(string scope) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(
            $$"""{"access_token":"access-1","refresh_token":"refresh-1","expires_in":3600,"scope":"{{scope}}"}""",
            Encoding.UTF8,
            "application/json"),
    };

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

        public OAuthDescriptor OAuth => _fake.OAuth with { RedirectUri = new Uri($"http://127.0.0.1:{port}/callback/"), RequiredScope = "mail" };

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

    public Func<Task>? BeforeSave { get; set; }

    public Task<StoredCredentials?> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(Credentials);

    public async Task SaveAsync(StoredCredentials credentials, CancellationToken cancellationToken)
    {
        if (BeforeSave is not null)
        {
            await BeforeSave();
        }

        Credentials = credentials;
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
