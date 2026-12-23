using MailMcp.Email.Errors;
using MailMcp.Email.OAuth;

namespace MailMcp.Tests.Unit.OAuth;

public class FileTokenStoreTests : IDisposable
{
    private const string Username = "user@seznam.cz";
    private const string RefreshToken = "refresh-token-value";

    private readonly string _directory = Path.Combine(Path.GetTempPath(), "mailmcp-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_directory))
        {
            Directory.Delete(_directory, recursive: true);
        }
    }

    [Fact]
    public async Task SaveThenLoad_ReturnsSameCredentials()
    {
        var store = new FileTokenStore(_directory, "seznam");

        await store.SaveAsync(new StoredCredentials(Username, RefreshToken), CancellationToken.None);
        var loaded = await store.LoadAsync(CancellationToken.None);

        Assert.Equal(new StoredCredentials(Username, RefreshToken), loaded);
    }

    [Fact]
    public async Task Load_WhenNoFileExists_ReturnsNull()
    {
        var store = new FileTokenStore(_directory, "seznam");

        Assert.Null(await store.LoadAsync(CancellationToken.None));
    }

    [Fact]
    public async Task Load_WhenFileIsCorrupt_ThrowsAuthorizationRequired()
    {
        Directory.CreateDirectory(_directory);
        await File.WriteAllTextAsync(Path.Combine(_directory, "seznam.json"), "not a token file");
        var store = new FileTokenStore(_directory, "seznam");

        var exception = await Assert.ThrowsAsync<MailAccessException>(() => store.LoadAsync(CancellationToken.None));

        Assert.Equal(MailAccessErrorKind.AuthorizationRequired, exception.Kind);
    }

    [Fact]
    public async Task Save_OnWindows_DoesNotWriteRefreshTokenInPlainText()
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var store = new FileTokenStore(_directory, "seznam");
        await store.SaveAsync(new StoredCredentials(Username, RefreshToken), CancellationToken.None);

        var bytes = await File.ReadAllBytesAsync(Path.Combine(_directory, "seznam.json"));
        Assert.DoesNotContain(RefreshToken, System.Text.Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public async Task Save_OnUnix_RestrictsFileToOwner()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var store = new FileTokenStore(_directory, "seznam");
        await store.SaveAsync(new StoredCredentials(Username, RefreshToken), CancellationToken.None);

        var mode = File.GetUnixFileMode(Path.Combine(_directory, "seznam.json"));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, mode);
    }
}
