using MailKit;

namespace MailMcp.Email.Imap;

internal static class AttachmentSelection
{
    public static List<BodyPartBasic> Select(IMessageSummary summary)
    {
        var attachments = summary.Attachments.ToList();
        attachments.AddRange(summary.BodyParts.Where(part =>
            !part.IsAttachment && part.FileName is not null && !attachments.Contains(part)));

        return attachments
            .Where(part => !ReferenceEquals(part, summary.TextBody) && !ReferenceEquals(part, summary.HtmlBody))
            .ToList();
    }
}
