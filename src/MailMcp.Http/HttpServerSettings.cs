using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

namespace MailMcp.Http;

// Not a record: a generated ToString would put the keys into logs.
public sealed class HttpServerSettings
{
    private const int EncryptionKeyBytes = 32;
    private const int MinimumSigningKeyBits = 2048;

    private HttpServerSettings()
    {
    }

    /// <summary>Scheme, host and port only, without a trailing slash.</summary>
    public required string PublicUrl { get; init; }

    public required string ClientId { get; init; }

    public required IReadOnlyList<string> RedirectUris { get; init; }

    public required byte[] EncryptionKey { get; init; }

    public byte[]? PreviousEncryptionKey { get; init; }

    public required RSA SigningKey { get; init; }

    /// <summary>Errors name the setting and never repeat its value.</summary>
    public static bool TryLoad(
        IConfiguration configuration,
        [NotNullWhen(true)] out HttpServerSettings? settings,
        out IReadOnlyList<string> errors)
    {
        var failures = new List<string>();

        var publicUrl = ReadPublicUrl(configuration, failures);
        var clientId = Read(configuration, "MAILMCP_CLIENT_ID") ?? "mail-mcp";
        var redirectUris = ReadRedirectUris(configuration, failures);

        // The Seznam provider reads these itself; checking here reports every missing secret at once.
        Require(configuration, "SEZNAM_OAUTH_CLIENT_ID", failures);
        Require(configuration, "SEZNAM_OAUTH_CLIENT_SECRET", failures);

        var encryptionKey = Require(configuration, "MAILMCP_TOKEN_ENCRYPTION_KEY", failures) is { } current
            ? ReadEncryptionKey("MAILMCP_TOKEN_ENCRYPTION_KEY", current, failures)
            : null;
        var previousKey = Read(configuration, "MAILMCP_TOKEN_ENCRYPTION_KEY_PREVIOUS") is { } previous
            ? ReadEncryptionKey("MAILMCP_TOKEN_ENCRYPTION_KEY_PREVIOUS", previous, failures)
            : null;
        var signingKey = Require(configuration, "MAILMCP_TOKEN_SIGNING_KEY", failures) is { } pem
            ? ReadSigningKey(pem, failures)
            : null;

        errors = failures;
        settings = failures.Count > 0
            ? null
            : new HttpServerSettings
            {
                PublicUrl = publicUrl!,
                ClientId = clientId,
                RedirectUris = redirectUris,
                EncryptionKey = encryptionKey!,
                PreviousEncryptionKey = previousKey,
                SigningKey = signingKey!,
            };
        return settings is not null;
    }

    private static string? Read(IConfiguration configuration, string name) =>
        configuration[name]?.Trim() is { Length: > 0 } value ? value : null;

    private static string? Require(IConfiguration configuration, string name, List<string> failures)
    {
        var value = Read(configuration, name);
        if (value is null)
        {
            failures.Add($"{name} is not set.");
        }

        return value;
    }

    private static string? ReadPublicUrl(IConfiguration configuration, List<string> failures)
    {
        var value = Read(configuration, "MAILMCP_PUBLIC_URL") ?? "http://127.0.0.1:5080";
        if (Uri.TryCreate(value, UriKind.Absolute, out var url)
            && (url.Scheme == Uri.UriSchemeHttps || (url.Scheme == Uri.UriSchemeHttp && url.IsLoopback))
            && url.PathAndQuery == "/"
            && url.Fragment.Length == 0
            && url.UserInfo.Length == 0)
        {
            return url.GetLeftPart(UriPartial.Authority);
        }

        failures.Add("MAILMCP_PUBLIC_URL must be an https address, or an http loopback address, without a path.");
        return null;
    }

    private static string[] ReadRedirectUris(IConfiguration configuration, List<string> failures)
    {
        var values = (Read(configuration, "MAILMCP_ALLOWED_REDIRECT_URIS") ?? "http://localhost:8765/callback")
            .Split([' ', ','], StringSplitOptions.RemoveEmptyEntries);
        // On Linux a rooted path such as /callback parses as an absolute file URI.
        if (values.Length == 0 || !values.All(value => Uri.TryCreate(value, UriKind.Absolute, out var uri) && !uri.IsFile))
        {
            failures.Add("MAILMCP_ALLOWED_REDIRECT_URIS must list absolute addresses, separated by spaces or commas.");
        }

        return values;
    }

    private static byte[]? ReadEncryptionKey(string name, string value, List<string> failures)
    {
        var key = new byte[value.Length];
        if (Convert.TryFromBase64String(value, key, out var length) && length == EncryptionKeyBytes)
        {
            return key[..length];
        }

        failures.Add($"{name} must be {EncryptionKeyBytes} bytes in base64.");
        return null;
    }

    private static RSA? ReadSigningKey(string pem, List<string> failures)
    {
        var key = RSA.Create();
        try
        {
            key.ImportFromPem(pem);
            // Fails for a public key, which could not sign anything.
            key.ExportParameters(includePrivateParameters: true);
            if (key.KeySize >= MinimumSigningKeyBits)
            {
                return key;
            }
        }
        catch (Exception exception) when (exception is ArgumentException or CryptographicException)
        {
        }

        key.Dispose();
        failures.Add($"MAILMCP_TOKEN_SIGNING_KEY must be an RSA private key of at least {MinimumSigningKeyBits} bits in PEM format.");
        return null;
    }
}
