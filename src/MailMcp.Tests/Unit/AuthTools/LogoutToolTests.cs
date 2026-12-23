using System.Net;
using System.Text;
using ModelContextProtocol;
using MailMcp.AuthTools;
using MailMcp.Email.OAuth;
using MailMcp.Email.Providers;

namespace MailMcp.Tests.Unit.AuthTools;

public class LogoutToolTests
{
    private static readonly OAuthDescriptor Descriptor = new FakeMailProvider().OAuth;

    private readonly CountingImapConnection _connection = new();

    [Fact]
    public async Task SuccessfulRevocationSignsOut()
    {
        var store = SignedInStore();

        var result = await CreateTool(store, HttpStatusCode.OK).LogoutAsync();

        Assert.True(result.Revoked);
        Assert.Null(store.Credentials);
        Assert.Equal(1, _connection.Resets);
    }

    [Fact]
    public async Task FailedRevocationIsReported()
    {
        var store = SignedInStore();

        var result = await CreateTool(store, HttpStatusCode.InternalServerError).LogoutAsync();

        Assert.False(result.Revoked);
        Assert.Null(store.Credentials);
        Assert.Equal(1, _connection.Resets);
    }

    [Fact]
    public async Task TokenThatCannotBeDeletedIsAnError()
    {
        var store = SignedInStore(new IOException("The file is in use."));

        await Assert.ThrowsAsync<McpException>(() => CreateTool(store, HttpStatusCode.OK).LogoutAsync());

        Assert.Equal(1, _connection.Resets);
    }

    private static MemoryTokenStore SignedInStore(Exception? deleteFailure = null) => new()
    {
        Credentials = new StoredCredentials("user@example.test", "refresh-1"),
        DeleteFailure = deleteFailure,
    };

    private LogoutTool CreateTool(MemoryTokenStore store, HttpStatusCode revokeStatus)
    {
        var handler = new StubHttpMessageHandler((request, _) => request.RequestUri == Descriptor.RevocationUri
            ? new HttpResponseMessage(revokeStatus)
            : new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(
                    """{"access_token":"access-1","expires_in":3600}""", Encoding.UTF8, "application/json"),
            });
        var client = new OAuthTokenClient(
            new HttpClient(handler), Descriptor, Descriptor.ClientId, Descriptor.ClientSecret, TimeProvider.System);
        var service = new LogoutService(client, store, new OAuthTokenService(client, store, TimeProvider.System));
        return new LogoutTool(service, _connection);
    }
}
