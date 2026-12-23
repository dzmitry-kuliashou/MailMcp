using Microsoft.Extensions.DependencyInjection;
using MailMcp.Email.Errors;
using MailMcp.Email.Folders;

namespace MailMcp.Tests.Integration;

[Collection(DovecotCollection.Name)]
[Trait("Category", "Integration")]
public sealed class ConnectionIntegrationTests(DovecotFixture dovecot)
{
    private const string UserName = "connection@example.test";

    [Fact]
    public async Task ValidLoginListsTheInbox()
    {
        await using var services = dovecot.BuildServices(UserName);

        var folders = await ListFoldersAsync(services);

        Assert.Contains(folders, folder => folder.FullName == MailboxSeeder.Inbox);
    }

    [Fact]
    public async Task WrongPasswordFailsAuthentication()
    {
        await using var services = dovecot.BuildServices(UserName, password: "wrong-password");

        var exception = await Assert.ThrowsAsync<MailAccessException>(() => ListFoldersAsync(services));

        Assert.Equal(MailAccessErrorKind.AuthenticationFailed, exception.Kind);
    }

    /// <summary>The server's certificate is self-signed, so only the pinned test client may accept it.</summary>
    [Fact]
    public async Task ProductionClientRejectsTheCertificate()
    {
        await using var services = dovecot.BuildServices(UserName, pinCertificate: false);

        var exception = await Assert.ThrowsAsync<MailAccessException>(() => ListFoldersAsync(services));

        Assert.Equal(MailAccessErrorKind.ConnectionFailed, exception.Kind);
    }

    private static Task<IReadOnlyList<MailFolder>> ListFoldersAsync(IServiceProvider services) =>
        services.GetRequiredService<IMailFolderService>().ListFoldersAsync(false, CancellationToken.None);
}
