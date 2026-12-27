using MailMcp.Email.Providers;

namespace MailMcp.Tests.Unit.Fakes;

internal sealed class FakeMailProvider : IMailProvider
{
    public string Name => "fake";

    public string DisplayName => "Fake";

    public ImapEndpoint ImapEndpoint { get; } = new("imap.seznam.cz", 993);

    public OAuthDescriptor OAuth { get; } = new(
        new Uri("https://example.test/oauth/auth"),
        new Uri("https://example.test/oauth/token"),
        new Uri("https://example.test/oauth/revoke"),
        new Uri("http://127.0.0.1:47321/callback/"),
        ["identity", "email"],
        ",",
        "client-id",
        "client-secret")
    {
        RevocationFormat = RevocationFormat.JsonWithBearer,
    };

    public Task<string> GetUsernameAsync(string accessToken, CancellationToken cancellationToken) =>
        Task.FromResult("user@example.test");
}
