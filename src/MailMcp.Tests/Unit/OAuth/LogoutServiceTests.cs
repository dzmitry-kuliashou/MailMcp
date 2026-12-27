using System.Net;
using System.Text;
using MailMcp.Email.Errors;
using MailMcp.Email.OAuth;
using MailMcp.Email.Providers;

namespace MailMcp.Tests.Unit.OAuth;

public class LogoutServiceTests : IDisposable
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

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "mailmcp-tests", Guid.NewGuid().ToString("N"));

    private string TokenFile => Path.Combine(_directory, "seznam.json");

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task Logout_RevokesTheRefreshToken_AndDeletesTheFile()
    {
        var store = await CreateSignedInStoreAsync();
        var handler = Handler(revokeStatus: HttpStatusCode.OK);

        var revoked = await CreateService(handler, store).LogoutAsync(CancellationToken.None);

        Assert.True(revoked);
        Assert.Equal("""{"token_type_hint":"refresh_token","token":"refresh-1"}""", handler.RequestBodies[^1]);
        Assert.False(File.Exists(TokenFile));
    }

    [Fact]
    public async Task Logout_WhenRevocationFails_DeletesTheFile_AndReportsIt()
    {
        var store = await CreateSignedInStoreAsync();
        var handler = Handler(revokeStatus: HttpStatusCode.InternalServerError);

        var revoked = await CreateService(handler, store).LogoutAsync(CancellationToken.None);

        Assert.False(revoked);
        Assert.False(File.Exists(TokenFile));
    }

    [Fact]
    public async Task Logout_WhenTheFileIsUnreadable_DeletesIt_AndReportsIt()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(TokenFile, "not a token file");
        var handler = Handler(revokeStatus: HttpStatusCode.OK);

        var revoked = await CreateService(handler, new FileTokenStore(_directory, "seznam"))
            .LogoutAsync(CancellationToken.None);

        Assert.False(revoked);
        Assert.False(File.Exists(TokenFile));
        Assert.Empty(handler.RequestBodies);
    }

    [Fact]
    public async Task Logout_DropsTheCachedAccessToken()
    {
        var store = await CreateSignedInStoreAsync();
        var handler = Handler(revokeStatus: HttpStatusCode.OK);
        var client = CreateClient(handler);
        var tokens = new OAuthTokenService(client, store, TimeProvider.System);
        await tokens.GetAccessTokenAsync(CancellationToken.None);

        await new LogoutService(client, store, tokens).LogoutAsync(CancellationToken.None);

        var exception = await Assert.ThrowsAsync<MailAccessException>(() =>
            tokens.GetAccessTokenAsync(CancellationToken.None));
        Assert.Equal(MailAccessErrorKind.AuthorizationRequired, exception.Kind);
    }

    [Fact]
    public async Task Logout_DuringARefreshThatRotatesTheToken_LeavesNoFile()
    {
        var store = new HeldSaveStore(await CreateSignedInStoreAsync());
        var client = CreateClient(Handler(revokeStatus: HttpStatusCode.OK, rotatedRefreshToken: "refresh-2"));
        var tokens = new OAuthTokenService(client, store, TimeProvider.System);
        var refresh = tokens.GetAccessTokenAsync(CancellationToken.None);
        await store.SaveStarted.Task;

        var logout = new LogoutService(client, store, tokens).LogoutAsync(CancellationToken.None);
        // Time for a logout that does not wait for the refresh to delete the file before the held save lands.
        await Task.WhenAny(logout, Task.Delay(TimeSpan.FromMilliseconds(200)));
        store.ReleaseSave.SetResult();
        await Task.WhenAll(refresh, logout);

        Assert.False(File.Exists(TokenFile));
    }

    private async Task<FileTokenStore> CreateSignedInStoreAsync()
    {
        var store = new FileTokenStore(_directory, "seznam");
        await store.SaveAsync(new StoredCredentials("user@seznam.cz", "refresh-1"), CancellationToken.None);
        return store;
    }

    private static OAuthTokenClient CreateClient(StubHttpMessageHandler handler) =>
        new(new HttpClient(handler), Descriptor, "client-id", "client-secret", TimeProvider.System);

    private static LogoutService CreateService(StubHttpMessageHandler handler, ITokenStore store)
    {
        var client = CreateClient(handler);
        return new LogoutService(client, store, new OAuthTokenService(client, store, TimeProvider.System));
    }

    private static StubHttpMessageHandler Handler(HttpStatusCode revokeStatus, string? rotatedRefreshToken = null)
    {
        var refresh = rotatedRefreshToken is null ? string.Empty : $",\"refresh_token\":\"{rotatedRefreshToken}\"";
        return new((request, _) => request.RequestUri == Descriptor.RevocationUri
            ? new HttpResponseMessage(revokeStatus)
            : new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    $"{{\"access_token\":\"access-1\"{refresh},\"expires_in\":3600}}", Encoding.UTF8, "application/json"),
            });
    }

    /// <summary>Holds a save open, so a test can act while a refresh is still running.</summary>
    private sealed class HeldSaveStore(ITokenStore inner) : ITokenStore
    {
        public TaskCompletionSource SaveStarted { get; } = new();

        public TaskCompletionSource ReleaseSave { get; } = new();

        public Task<StoredCredentials?> LoadAsync(CancellationToken cancellationToken) => inner.LoadAsync(cancellationToken);

        public async Task SaveAsync(StoredCredentials credentials, CancellationToken cancellationToken)
        {
            SaveStarted.SetResult();
            await ReleaseSave.Task;
            await inner.SaveAsync(credentials, cancellationToken);
        }

        public Task DeleteAsync(CancellationToken cancellationToken) => inner.DeleteAsync(cancellationToken);
    }
}
