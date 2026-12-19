namespace MailMcp.Email.Messages;

internal static class AttachmentIds
{
    private const string Prefix = "attachment-";

    // Binding contract for get_attachment (Task-8): the id is "attachment-" followed by the MIME part specifier.
    public const string Pattern = @"^attachment-\d+(\.\d+)*$";

    public static string Format(string partSpecifier)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(partSpecifier);
        return Prefix + partSpecifier;
    }
}
