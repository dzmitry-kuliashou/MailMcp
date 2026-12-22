using System.ComponentModel;
using System.Text.Json.Serialization;
using MailMcp.Email.Errors;
using MailMcp.Email.Messages;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace MailMcp.Tools;

[McpServerToolType]
public sealed class GetAttachmentTool(IMailAttachmentService attachmentService)
{
    [McpServerTool(Name = "get_attachment", ReadOnly = true)]
    [Description("Downloads one attachment (read-only; the message is never marked as read and nothing is written to disk). The content is returned inline as Base64 in content_base64; size is the decoded size in bytes. Attachments larger than the server's limit (default 10 MiB) are rejected with an error and no partial content. Use the attachment id returned by read_email.")]
    public async Task<GetAttachmentResult> GetAttachmentAsync(
        [Description("Full folder name as returned by list_folders.")]
        string folder,
        [Description("Message id as returned by search_emails.")]
        string email_id,
        [Description("Attachment id as returned by read_email.")]
        string attachment_id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var attachment = await attachmentService.GetAsync(folder, email_id, attachment_id, cancellationToken);
            return new GetAttachmentResult(
                attachment.FileName,
                attachment.ContentType,
                attachment.Content.Length,
                Convert.ToBase64String(attachment.Content));
        }
        catch (Exception exception) when (exception is MailArgumentException or MailAccessException)
        {
            throw new McpException(exception.Message);
        }
    }
}

public sealed record GetAttachmentResult(
    [property: JsonPropertyName("filename")] string? FileName,
    [property: JsonPropertyName("content_type")] string ContentType,
    [property: JsonPropertyName("size")] long Size,
    [property: JsonPropertyName("content_base64")] string ContentBase64);
