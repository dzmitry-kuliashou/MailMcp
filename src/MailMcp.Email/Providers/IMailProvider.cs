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
    string ClientSecret)
{
    /// <summary>Provider-specific query parameters of the authorize URL, appended in this order.</summary>
    public IReadOnlyList<KeyValuePair<string, string>> AuthorizeParameters { get; init; } = [];

    public RevocationFormat RevocationFormat { get; init; } = RevocationFormat.JsonWithBearer;

    /// <summary>A scope the code exchange must grant, or the sign-in fails.</summary>
    public string? RequiredScope { get; init; }
}

// FormTokenOnly is the RFC 7009 standard; Seznam's JSON body is the exception. A new variation is a new value
// here. Replace the enum with a delegate only when a provider needs custom logic.
public enum RevocationFormat
{
    /// <summary>JSON body with the token, and the same token as a bearer credential.</summary>
    JsonWithBearer,

    /// <summary>Form-encoded body with the token as the only field.</summary>
    FormTokenOnly,
}
