using System.Net;
using System.Text;
using MailMcp.Email.Errors;
using MailMcp.Email.OAuth;
using MailMcp.Email.Providers;

namespace MailMcp.Tests.Unit.OAuth;

public class OAuthTokenServiceTests
{
    private static readonly OAuthDescriptor Descriptor = new(
        new Uri("https://login.example.test/auth"),
        new Uri("https://login.example.test/token"),
        new Uri("https://login.example.test/revoke"),
        new Uri("http://127.0.0.1:47321/callback/"),
        ["identity", "email"],
        ",",
        "client-id",
        "client-secret")
    {
        RevocationFormat = RevocationFormat.JsonWithBearer,
    };

    [Fact]
    public async Task FirstCall_RefreshesStoredToken()
    {
        var handler = RefreshHandler();
        var store = new InMemoryTokenStore(new StoredCredentials("user@seznam.cz", "refresh-1"));
        var service = CreateService(handler, store, new ManualTimeProvider(DateTimeOffset.UtcNow));

        var token = await service.GetAccessTokenAsync(CancellationToken.None);

        Assert.Equal("access-1", token);
        Assert.Equal("refresh-1", Form(handler.RequestBodies.Single())["refresh_token"]);
    }

    [Fact]
    public async Task SecondCall_WithinValidity_ReusesAccessToken()
    {
        var handler = RefreshHandler();
        var service = CreateService(handler, new InMemoryTokenStore(Credentials("refresh-1")), new ManualTimeProvider(DateTimeOffset.UtcNow));

        var first = await service.GetAccessTokenAsync(CancellationToken.None);
        var second = await service.GetAccessTokenAsync(CancellationToken.None);

        Assert.Equal(first, second);
        Assert.Single(handler.RequestBodies);
    }

    [Fact]
    public async Task Call_WhenLessThanSixtySecondsRemain_Refreshes()
    {
        var time = new ManualTimeProvider(DateTimeOffset.UtcNow);
        var handler = RefreshHandler(expiresIn: 100);
        var service = CreateService(handler, new InMemoryTokenStore(Credentials("refresh-1")), time);
        await service.GetAccessTokenAsync(CancellationToken.None);

        time.Now = time.Now.AddSeconds(50);
        var token = await service.GetAccessTokenAsync(CancellationToken.None);

        Assert.Equal("access-2", token);
        Assert.Equal(2, handler.RequestBodies.Count);
    }

    [Fact]
    public async Task RotatedRefreshToken_IsSavedWithTheSameUsername()
    {
        var handler = RefreshHandler(rotatedRefreshToken: "refresh-2");
        var store = new InMemoryTokenStore(Credentials("refresh-1"));
        var service = CreateService(handler, store, new ManualTimeProvider(DateTimeOffset.UtcNow));

        await service.GetAccessTokenAsync(CancellationToken.None);

        var saved = Assert.Single(store.Saved);
        Assert.Equal(new StoredCredentials("user@seznam.cz", "refresh-2"), saved);
    }

    [Fact]
    public async Task UnchangedRefreshToken_IsNotSaved()
    {
        var store = new InMemoryTokenStore(Credentials("refresh-1"));
        var service = CreateService(RefreshHandler(), store, new ManualTimeProvider(DateTimeOffset.UtcNow));

        await service.GetAccessTokenAsync(CancellationToken.None);

        Assert.Empty(store.Saved);
    }

    [Fact]
    public async Task Refresh_RereadsStoreBeforeRefreshing()
    {
        var handler = RefreshHandler();
        var store = new InMemoryTokenStore(Credentials("refresh-1"));
        var service = CreateService(handler, store, new ManualTimeProvider(DateTimeOffset.UtcNow));
        await service.GetAccessTokenAsync(CancellationToken.None);

        store.Current = Credentials("refresh-from-another-process");
        await service.ForceRefreshAsync(CancellationToken.None);

        Assert.Equal("refresh-from-another-process", Form(handler.RequestBodies.Last())["refresh_token"]);
    }

    [Fact]
    public async Task ForceRefresh_RefreshesEvenWhenTokenIsValid()
    {
        var handler = RefreshHandler();
        var service = CreateService(handler, new InMemoryTokenStore(Credentials("refresh-1")), new ManualTimeProvider(DateTimeOffset.UtcNow));
        await service.GetAccessTokenAsync(CancellationToken.None);

        var token = await service.ForceRefreshAsync(CancellationToken.None);

        Assert.Equal("access-2", token);
        Assert.Equal(2, handler.RequestBodies.Count);
    }

    [Fact]
    public async Task ConcurrentCalls_RefreshOnlyOnce()
    {
        var handler = RefreshHandler();
        var service = CreateService(handler, new InMemoryTokenStore(Credentials("refresh-1")), new ManualTimeProvider(DateTimeOffset.UtcNow));

        var tokens = await Task.WhenAll(
            service.GetAccessTokenAsync(CancellationToken.None),
            service.GetAccessTokenAsync(CancellationToken.None),
            service.GetAccessTokenAsync(CancellationToken.None));

        Assert.All(tokens, token => Assert.Equal("access-1", token));
        Assert.Single(handler.RequestBodies);
    }

    [Fact]
    public async Task WhenNoCredentialsAreStored_ThrowsAuthorizationRequired()
    {
        var handler = RefreshHandler();
        var service = CreateService(handler, new InMemoryTokenStore(null), new ManualTimeProvider(DateTimeOffset.UtcNow));

        var exception = await Assert.ThrowsAsync<MailAccessException>(() => service.GetAccessTokenAsync(CancellationToken.None));

        Assert.Equal(MailAccessErrorKind.AuthorizationRequired, exception.Kind);
        Assert.Empty(handler.RequestBodies);
    }

    private static StoredCredentials Credentials(string refreshToken) => new("user@seznam.cz", refreshToken);

    private static OAuthTokenService CreateService(StubHttpMessageHandler handler, ITokenStore store, TimeProvider time) =>
        new(new OAuthTokenClient(new HttpClient(handler), Descriptor, "client-id", "client-secret", time), store, time);

    private static StubHttpMessageHandler RefreshHandler(string? rotatedRefreshToken = null, int expiresIn = 3600)
    {
        var count = 0;
        return new StubHttpMessageHandler((_, _) =>
        {
            count++;
            var refresh = rotatedRefreshToken is null ? string.Empty : $",\"refresh_token\":\"{rotatedRefreshToken}\"";
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    $"{{\"access_token\":\"access-{count}\"{refresh},\"expires_in\":{expiresIn}}}",
                    Encoding.UTF8,
                    "application/json"),
            };
        });
    }

    private static Dictionary<string, string> Form(string body) =>
        body.Split('&', StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split('=', 2))
            .ToDictionary(
                pair => Uri.UnescapeDataString(pair[0]),
                pair => Uri.UnescapeDataString(pair[1].Replace('+', ' ')));

    private sealed class InMemoryTokenStore(StoredCredentials? initial) : ITokenStore
    {
        public StoredCredentials? Current { get; set; } = initial;

        public List<StoredCredentials> Saved { get; } = [];

        public Task<StoredCredentials?> LoadAsync(CancellationToken cancellationToken) => Task.FromResult(Current);

        public Task SaveAsync(StoredCredentials credentials, CancellationToken cancellationToken)
        {
            Current = credentials;
            Saved.Add(credentials);
            return Task.CompletedTask;
        }

        public Task DeleteAsync(CancellationToken cancellationToken)
        {
            Current = null;
            return Task.CompletedTask;
        }
    }

    private sealed class ManualTimeProvider(DateTimeOffset start) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = start;

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
