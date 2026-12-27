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
    AttachmentNotFound,
    AttachmentTooLarge,
    MailScopeNotGranted,
}

public enum AttachmentSizeKind
{
    Exact,
    MoreThan,
    About,
}

public sealed class MailAccessException : Exception
{
    public MailAccessException(
        MailAccessErrorKind kind,
        string? folderName = null,
        string? messageId = null,
        string? attachmentId = null,
        long? attachmentSizeBytes = null,
        AttachmentSizeKind attachmentSizeKind = AttachmentSizeKind.Exact,
        long? limitBytes = null)
        : base(DescribeKind(kind, folderName, messageId, attachmentId, attachmentSizeBytes, attachmentSizeKind, limitBytes))
    {
        Kind = kind;
        FolderName = folderName;
        MessageId = messageId;
        AttachmentId = attachmentId;
        AttachmentSizeBytes = attachmentSizeBytes;
        AttachmentSizeKind = attachmentSizeKind;
        LimitBytes = limitBytes;
    }

    public MailAccessErrorKind Kind { get; }

    public string? FolderName { get; }

    public string? MessageId { get; }

    public string? AttachmentId { get; }

    public long? AttachmentSizeBytes { get; }

    public AttachmentSizeKind AttachmentSizeKind { get; }

    public long? LimitBytes { get; }

    internal bool IsConnectionLevel => Kind == MailAccessErrorKind.ConnectionFailed;

    private static string DescribeKind(
        MailAccessErrorKind kind,
        string? folderName,
        string? messageId,
        string? attachmentId,
        long? sizeBytes,
        AttachmentSizeKind sizeKind,
        long? limitBytes) => kind switch
    {
        MailAccessErrorKind.AuthenticationFailed => "Authentication with the IMAP server failed.",
        MailAccessErrorKind.ConnectionFailed => "Could not connect to the IMAP server.",
        MailAccessErrorKind.Timeout => "The IMAP operation timed out.",
        MailAccessErrorKind.FolderNotFound => $"Folder '{RequireFolderName(folderName)}' was not found.",
        MailAccessErrorKind.ImapError => "The IMAP server returned an error.",
        MailAccessErrorKind.AuthorizationRequired => "Not signed in to the mail provider. Use the `login` tool.",
        MailAccessErrorKind.MessageNotFound =>
            $"Message '{RequireMessageId(messageId)}' was not found in folder '{RequireFolderName(folderName)}'.",
        MailAccessErrorKind.AttachmentNotFound =>
            $"Attachment '{RequireAttachmentId(attachmentId)}' was not found in message '{RequireMessageId(messageId)}' of folder '{RequireFolderName(folderName)}'.",
        MailAccessErrorKind.AttachmentTooLarge =>
            $"Attachment is {DescribeSize(sizeBytes, sizeKind)} bytes; the limit is {(limitBytes ?? throw new ArgumentNullException(nameof(limitBytes))).ToString(System.Globalization.CultureInfo.InvariantCulture)} bytes.",
        MailAccessErrorKind.MailScopeNotGranted =>
            "Mailbox access was not granted. Sign in again and allow access to your mail.",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    private static string DescribeSize(long? sizeBytes, AttachmentSizeKind sizeKind)
    {
        var size = (sizeBytes ?? throw new ArgumentNullException(nameof(sizeBytes)))
            .ToString(System.Globalization.CultureInfo.InvariantCulture);
        return sizeKind switch
        {
            AttachmentSizeKind.Exact => size,
            AttachmentSizeKind.MoreThan => $"more than {size}",
            AttachmentSizeKind.About => $"about {size}",
            _ => throw new ArgumentOutOfRangeException(nameof(sizeKind), sizeKind, null),
        };
    }

    private static string RequireAttachmentId(string? attachmentId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(attachmentId);
        return attachmentId;
    }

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
