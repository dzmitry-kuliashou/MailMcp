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

    public static bool TryParse(string? attachmentId, out string partSpecifier)
    {
        partSpecifier = string.Empty;
        if (attachmentId is null || !attachmentId.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return false;
        }

        var specifier = attachmentId.AsSpan(Prefix.Length);
        var expectDigit = true;
        foreach (var c in specifier)
        {
            if (c is >= '0' and <= '9')
            {
                expectDigit = false;
            }
            else if (c == '.' && !expectDigit)
            {
                expectDigit = true;
            }
            else
            {
                return false;
            }
        }

        if (expectDigit)
        {
            return false;
        }

        partSpecifier = specifier.ToString();
        return true;
    }
}
