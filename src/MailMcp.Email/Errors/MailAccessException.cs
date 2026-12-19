namespace MailMcp.Email.Errors;

public enum MailAccessErrorKind
{
    AuthenticationFailed,
    ConnectionFailed,
    Timeout,
    FolderNotFound,
    ImapError,
    AuthorizationRequired,
    MessageNotFound,
}

public sealed class MailAccessException : Exception
{
    public MailAccessException(MailAccessErrorKind kind, string? folderName = null, string? messageId = null)
        : base(DescribeKind(kind, folderName, messageId))
    {
        Kind = kind;
        FolderName = folderName;
        MessageId = messageId;
    }

    public MailAccessErrorKind Kind { get; }

    public string? FolderName { get; }

    public string? MessageId { get; }

    internal bool IsConnectionLevel => Kind == MailAccessErrorKind.ConnectionFailed;

    private static string DescribeKind(MailAccessErrorKind kind, string? folderName, string? messageId) => kind switch
    {
        MailAccessErrorKind.AuthenticationFailed => "Authentication with the IMAP server failed.",
        MailAccessErrorKind.ConnectionFailed => "Could not connect to the IMAP server.",
        MailAccessErrorKind.Timeout => "The IMAP operation timed out.",
        MailAccessErrorKind.FolderNotFound => $"Folder '{RequireFolderName(folderName)}' was not found.",
        MailAccessErrorKind.ImapError => "The IMAP server returned an error.",
        MailAccessErrorKind.AuthorizationRequired => "Not signed in to the mail provider. Run `MailMcp login`.",
        MailAccessErrorKind.MessageNotFound =>
            $"Message '{RequireMessageId(messageId)}' was not found in folder '{RequireFolderName(folderName)}'.",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    private static string RequireFolderName(string? folderName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderName);
        return folderName;
    }

    private static string RequireMessageId(string? messageId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(messageId);
        return messageId;
    }
}
