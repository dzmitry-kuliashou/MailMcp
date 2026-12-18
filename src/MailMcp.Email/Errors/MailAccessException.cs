namespace MailMcp.Email.Errors;

public enum MailAccessErrorKind
{
    AuthenticationFailed,
    ConnectionFailed,
    Timeout,
    FolderNotFound,
    ImapError,
    AuthorizationRequired,
}

public sealed class MailAccessException : Exception
{
    public MailAccessException(MailAccessErrorKind kind, string? folderName = null)
        : base(DescribeKind(kind, folderName))
    {
        Kind = kind;
        FolderName = folderName;
    }

    public MailAccessErrorKind Kind { get; }

    public string? FolderName { get; }

    internal bool IsConnectionLevel => Kind == MailAccessErrorKind.ConnectionFailed;

    private static string DescribeKind(MailAccessErrorKind kind, string? folderName) => kind switch
    {
        MailAccessErrorKind.AuthenticationFailed => "Authentication with the IMAP server failed.",
        MailAccessErrorKind.ConnectionFailed => "Could not connect to the IMAP server.",
        MailAccessErrorKind.Timeout => "The IMAP operation timed out.",
        MailAccessErrorKind.FolderNotFound => $"Folder '{RequireFolderName(folderName)}' was not found.",
        MailAccessErrorKind.ImapError => "The IMAP server returned an error.",
        MailAccessErrorKind.AuthorizationRequired => "Not signed in to the mail provider. Run `MailMcp login`.",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    private static string RequireFolderName(string? folderName)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(folderName);
        return folderName;
    }
}
