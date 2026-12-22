using System.Security.Cryptography;
using System.Text.Json;
using MailMcp.Email.Errors;

namespace MailMcp.Email.OAuth;

public sealed class FileTokenStore(string directory, string providerName) : ITokenStore
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private string FilePath => Path.Combine(directory, $"{providerName}.json");

    public static string DefaultDirectory()
    {
        if (OperatingSystem.IsWindows())
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MailMcp");
        }

        var dataHome = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
        var root = string.IsNullOrWhiteSpace(dataHome)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share")
            : dataHome;
        return Path.Combine(root, "MailMcp");
    }

    public async Task<StoredCredentials?> LoadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(FilePath))
        {
            return null;
        }

        var bytes = await File.ReadAllBytesAsync(FilePath, cancellationToken);

        StoredCredentials? credentials;
        try
        {
            var payload = OperatingSystem.IsWindows()
                ? ProtectedData.Unprotect(bytes, null, DataProtectionScope.CurrentUser)
                : bytes;
            credentials = JsonSerializer.Deserialize<StoredCredentials>(payload, JsonOptions);
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException)
        {
            throw new MailAccessException(MailAccessErrorKind.AuthorizationRequired);
        }

        if (credentials is null || string.IsNullOrEmpty(credentials.Username) || string.IsNullOrEmpty(credentials.RefreshToken))
        {
            throw new MailAccessException(MailAccessErrorKind.AuthorizationRequired);
        }

        return credentials;
    }

    public Task DeleteAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // File.Delete ignores a missing file but throws when the directory is missing.
        if (File.Exists(FilePath))
        {
            File.Delete(FilePath);
        }

        return Task.CompletedTask;
    }

    public async Task SaveAsync(StoredCredentials credentials, CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(directory);

        var payload = JsonSerializer.SerializeToUtf8Bytes(credentials, JsonOptions);
        var bytes = OperatingSystem.IsWindows()
            ? ProtectedData.Protect(payload, null, DataProtectionScope.CurrentUser)
            : payload;

        var temporaryPath = Path.Combine(directory, $"{providerName}.{Guid.NewGuid():N}.tmp");
        try
        {
            var options = new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
            };
            if (!OperatingSystem.IsWindows())
            {
                options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
            }
            await using (var stream = new FileStream(temporaryPath, options))
            {
                await stream.WriteAsync(bytes, cancellationToken);
            }

            File.Move(temporaryPath, FilePath, overwrite: true);
        }
        catch
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }

            throw;
        }
    }
}
