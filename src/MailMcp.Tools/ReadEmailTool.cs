using System.ComponentModel;
using System.Globalization;
using System.Text.Json.Serialization;
using MailMcp.Email.Errors;
using MailMcp.Email.Messages;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace MailMcp.Tools;

[McpServerToolType]
public sealed class ReadEmailTool(IMailMessageService messageService)
{
    private const string OutputDateFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    [McpServerTool(Name = "read_email", ReadOnly = true)]
    [Description("Reads one message (read-only; the message is never marked as read and attachment content is never downloaded). Returns headers, the decoded plain-text and HTML bodies (null when the message has none), and attachment metadata. Each body is capped by the server's body-size limit (default 256 KiB); truncated is true when either body was cut. An attachment size is its encoded size on the server. Use an attachment id with get_attachment. Missing or malformed headers yield null or empty values; a missing subject is an empty string.")]
    public async Task<ReadEmailResult> ReadEmailAsync(
        [Description("Full folder name as returned by list_folders.")]
        string folder,
        [Description("Message id as returned by search_emails.")]
        string id,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var message = await messageService.ReadAsync(folder, id, cancellationToken);
            return ToResult(message);
        }
        catch (Exception exception) when (exception is MailArgumentException or MailAccessException)
        {
            throw new McpException(exception.Message);
        }
    }

    private static ReadEmailResult ToResult(MailMessageContent message) => new(
        message.Id,
        message.Folder,
        ToAddress(message.From),
        [.. message.To.Select(address => new EmailAddress(address.Name, address.Address))],
        [.. message.Cc.Select(address => new EmailAddress(address.Name, address.Address))],
        message.Subject,
        message.Date?.UtcDateTime.ToString(OutputDateFormat, CultureInfo.InvariantCulture),
        message.TextBody,
        message.HtmlBody,
        message.IsRead,
        message.Truncated,
        [.. message.Attachments.Select(attachment => new EmailAttachment(
            attachment.Id,
            attachment.FileName,
            attachment.ContentType,
            attachment.Size))]);

    private static EmailAddress? ToAddress(MailAddressInfo? address) =>
        address is null ? null : new EmailAddress(address.Name, address.Address);
}

public sealed record ReadEmailResult(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("folder")] string Folder,
    [property: JsonPropertyName("from")] EmailAddress? From,
    [property: JsonPropertyName("to")] IReadOnlyList<EmailAddress> To,
    [property: JsonPropertyName("cc")] IReadOnlyList<EmailAddress> Cc,
    [property: JsonPropertyName("subject")] string Subject,
    [property: JsonPropertyName("date")] string? Date,
    [property: JsonPropertyName("text_body")] string? TextBody,
    [property: JsonPropertyName("html_body")] string? HtmlBody,
    [property: JsonPropertyName("is_read")] bool IsRead,
    [property: JsonPropertyName("truncated")] bool Truncated,
    [property: JsonPropertyName("attachments")] IReadOnlyList<EmailAttachment> Attachments);

public sealed record EmailAddress(
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("address")] string Address);

public sealed record EmailAttachment(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("filename")] string? FileName,
    [property: JsonPropertyName("content_type")] string ContentType,
    [property: JsonPropertyName("size")] long Size);
