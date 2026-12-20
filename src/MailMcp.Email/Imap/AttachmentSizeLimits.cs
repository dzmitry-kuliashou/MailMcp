using MimeKit;

namespace MailMcp.Email.Imap;

internal static class AttachmentSizeLimits
{
    private const long Base64OverheadAllowance = 8;

    // Base64 carries CRLF line breaks, so the decoded size is a bit below octets * 3 / 4.
    // 7/10 stays a lower bound for any sane line length, and the constant covers padding and the trailing line break,
    // which keeps the pre-check from rejecting valid attachments (including tiny ones).
    public static long MinimumDecodedSize(ContentEncoding encoding, long octets) => encoding switch
    {
        ContentEncoding.Base64 => Math.Max(0, octets - Base64OverheadAllowance) * 7 / 10,
        ContentEncoding.SevenBit or ContentEncoding.EightBit or ContentEncoding.Binary => octets,
        _ => 0,
    };

    // Generous upper bound on the encoded length of content that decodes to at most maxBytes,
    // plus one byte so that overrun is detectable.
    public static int MaxEncodedBytes(ContentEncoding encoding, int maxBytes)
    {
        var bound = encoding switch
        {
            ContentEncoding.Base64 => (long)maxBytes * 3 / 2,
            ContentEncoding.QuotedPrintable => (long)maxBytes * 4,
            ContentEncoding.UUEncode => (long)maxBytes * 2,
            _ => maxBytes,
        };

        return (int)Math.Min((long)int.MaxValue, bound + 1);
    }
}
