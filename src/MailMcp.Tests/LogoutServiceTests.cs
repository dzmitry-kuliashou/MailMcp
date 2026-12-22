using System.Net;
using System.Text;
using MailMcp.Email.OAuth;
using MailMcp.Email.Providers;

namespace MailMcp.Tests;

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
        "client-secret");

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

    private async Task<FileTokenStore> CreateSignedInStoreAsync()
    {
        var store = new FileTokenStore(_directory, "seznam");
        await store.SaveAsync(new StoredCredentials("user@seznam.cz", "refresh-1"), CancellationToken.None);
        return store;
    }

    private static LogoutService CreateService(StubHttpMessageHandler handler, ITokenStore store) =>
        new(new OAuthTokenClient(new HttpClient(handler), Descriptor, "client-id", "client-secret", TimeProvider.System), store);

    private static StubHttpMessageHandler Handler(HttpStatusCode revokeStatus) =>
        new((request, _) => request.RequestUri == Descriptor.RevocationUri
            ? new HttpResponseMessage(revokeStatus)
            : new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"access_token":"access-1","expires_in":3600}""", Encoding.UTF8, "application/json"),
            });
}
