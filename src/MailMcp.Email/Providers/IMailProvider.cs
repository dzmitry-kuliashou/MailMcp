namespace MailMcp.Email.Providers;

public interface IMailProvider
{
    string Name { get; }

    /// <summary>The name shown to users.</summary>
    string DisplayName { get; }

    ImapEndpoint ImapEndpoint { get; }

    OAuthDescriptor OAuth { get; }

    Task<string> GetUsernameAsync(string accessToken, CancellationToken cancellationToken);
}

public sealed record ImapEndpoint(string Host, int Port);

public sealed record OAuthDescriptor(
    Uri AuthorizeUri,
    Uri TokenUri,
    Uri RevocationUri,
    Uri RedirectUri,
    IReadOnlyList<string> Scopes,
    string ScopeSeparator,
    string ClientId,
    string ClientSecret);
