using System.Text;

namespace MailMcp.Email.Messages;

internal static class BodyTruncation
{
    public static (string Text, bool Truncated) Truncate(string text, int maxBytes)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);

        var bytes = 0;
        var index = 0;
        foreach (var rune in text.EnumerateRunes())
        {
            bytes += rune.Utf8SequenceLength;
            if (bytes > maxBytes)
            {
                return (text[..index], true);
            }

            index += rune.Utf16SequenceLength;
        }

        return (text, false);
    }
}
