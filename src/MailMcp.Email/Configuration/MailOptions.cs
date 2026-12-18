namespace MailMcp.Email.Configuration;

public class MailOptions
{
    public string? OAuthListenAddress { get; set; }

    public string? MaxBodyBytes { get; set; }

    public string? MaxAttachmentBytes { get; set; }

    public string? MaxPageSize { get; set; }

    public string? ImapConnectTimeoutSeconds { get; set; }

    public string? ImapOperationTimeoutSeconds { get; set; }
}
