namespace MailMcp.Email.Abstractions;

// Not a record: a generated ToString would put the access token into logs.
public sealed class MailRequestIdentity(string username, string accessToken)
{
    public string Username { get; } = username;

    public string AccessToken { get; } = accessToken;
}
