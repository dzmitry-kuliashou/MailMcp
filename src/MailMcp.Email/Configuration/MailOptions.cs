namespace MailMcp.Email.Configuration;

public class MailOptions
{
    public string? ImapHost { get; set; }

    public string? ImapPort { get; set; }

    public string? ImapUsername { get; set; }

    public string? ImapPassword { get; set; }

    public string? MaxBodyBytes { get; set; }

    public string? MaxAttachmentBytes { get; set; }

    public string? MaxPageSize { get; set; }

    public string? ImapConnectTimeoutSeconds { get; set; }

    public string? ImapOperationTimeoutSeconds { get; set; }
}
