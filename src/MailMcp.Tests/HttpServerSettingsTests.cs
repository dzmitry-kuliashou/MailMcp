using System.Security.Cryptography;
using Microsoft.Extensions.Configuration;
using MailMcp.Http;

namespace MailMcp.Tests;

public class HttpServerSettingsTests
{
    [Fact]
    public void RequiredSecretsAloneGiveTheDefaults()
    {
        Assert.True(HttpServerSettings.TryLoad(Configuration(ValidValues()), out var settings, out var errors));

        Assert.Empty(errors);
        Assert.Equal("http://127.0.0.1:5080", settings.PublicUrl);
        Assert.Equal("mail-mcp", settings.ClientId);
        Assert.Equal(["http://localhost:8765/callback"], settings.RedirectUris);
        Assert.Null(settings.PreviousEncryptionKey);
    }

    [Fact]
    public void EveryMissingSecretIsReported()
    {
        Assert.False(HttpServerSettings.TryLoad(Configuration([]), out var settings, out var errors));

        Assert.Null(settings);
        Assert.Equal(
            [
                "SEZNAM_OAUTH_CLIENT_ID is not set.",
                "SEZNAM_OAUTH_CLIENT_SECRET is not set.",
                "MAILMCP_TOKEN_ENCRYPTION_KEY is not set.",
                "MAILMCP_TOKEN_SIGNING_KEY is not set.",
            ],
            errors);
    }

    [Theory]
    [InlineData("MAILMCP_PUBLIC_URL", "http://mail.example.test")]
    [InlineData("MAILMCP_PUBLIC_URL", "http://127.0.0.1:5080/mail")]
    [InlineData("MAILMCP_ALLOWED_REDIRECT_URIS", "file:///callback")]
    [InlineData("MAILMCP_TOKEN_ENCRYPTION_KEY", "dG9vLXNob3J0")]
    [InlineData("MAILMCP_TOKEN_ENCRYPTION_KEY_PREVIOUS", "not-base64")]
    [InlineData("MAILMCP_TOKEN_SIGNING_KEY", "not-a-pem-key")]
    public void InvalidValueIsRejectedWithoutRepeatingIt(string name, string value)
    {
        var values = ValidValues();
        values[name] = value;

        Assert.False(HttpServerSettings.TryLoad(Configuration(values), out _, out var errors));

        var error = Assert.Single(errors);
        Assert.StartsWith(name + " ", error);
        Assert.DoesNotContain(value, error);
    }

    private static IConfiguration Configuration(Dictionary<string, string?> values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values).Build();

    private static Dictionary<string, string?> ValidValues()
    {
        using var signingKey = RSA.Create(2048);
        return new()
        {
            ["SEZNAM_OAUTH_CLIENT_ID"] = "client-id",
            ["SEZNAM_OAUTH_CLIENT_SECRET"] = "client-secret",
            ["MAILMCP_TOKEN_ENCRYPTION_KEY"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
            ["MAILMCP_TOKEN_SIGNING_KEY"] = signingKey.ExportPkcs8PrivateKeyPem(),
        };
    }
}
