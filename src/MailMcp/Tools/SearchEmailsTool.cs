using System.ComponentModel;
using System.Globalization;
using System.Text.Json.Serialization;
using MailMcp.Email.Errors;
using MailMcp.Email.Search;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace MailMcp.Tools;

[McpServerToolType]
public sealed class SearchEmailsTool(IMailSearchService searchService)
{
    private const string DateFormat = "yyyy-MM-dd";
    private const string OutputDateFormat = "yyyy-MM-dd'T'HH:mm:ss'Z'";

    [McpServerTool(Name = "search_emails", ReadOnly = true)]
    [Description("Searches one mailbox folder (read-only; messages are never marked as read). All given filters are combined with AND; omitted filters are ignored. Returns the total number of matches and one page of message metadata (no bodies), newest first by arrival (IMAP UID descending). Use the returned id together with folder to refer to a message in other tools.")]
    public async Task<SearchEmailsResult> SearchEmailsAsync(
        [Description("Full folder name as returned by list_folders. Defaults to INBOX.")]
        string? folder = null,
        [Description("Only messages whose From header contains this text.")]
        string? from = null,
        [Description("Only messages whose To header contains this text.")]
        string? to = null,
        [Description("Only messages whose subject contains this text.")]
        string? subject = null,
        [Description("Only messages containing this text in the headers or body.")]
        string? text = null,
        [Description("Only messages delivered on or after this date (inclusive), format yyyy-MM-dd.")]
        string? after = null,
        [Description("Only messages delivered before this date (exclusive), format yyyy-MM-dd. Must not be earlier than after.")]
        string? before = null,
        [Description("When true, returns only unread messages. Default false.")]
        bool unread_only = false,
        [Description("Maximum number of messages to return. Default 20; values above the server's page-size cap (default 100) are reduced to the cap.")]
        int? limit = null,
        [Description("Number of matching messages to skip, for paging. Default 0.")]
        int offset = 0,
        CancellationToken cancellationToken = default)
    {
        var criteria = new MailSearchCriteria(
            from,
            to,
            subject,
            text,
            ParseDate(after, nameof(after)),
            ParseDate(before, nameof(before)),
            unread_only);

        try
        {
            var page = await searchService.SearchAsync(folder, criteria, limit, offset, cancellationToken);
            return new SearchEmailsResult(page.Total, [.. page.Messages.Select(ToEmailSummary)]);
        }
        catch (Exception exception) when (exception is MailSearchArgumentException or MailAccessException)
        {
            throw new McpException(exception.Message);
        }
    }

    private static DateOnly? ParseDate(string? value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (DateOnly.TryParseExact(value, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
        {
            return date;
        }

        throw new McpException($"{parameterName} must be a date in the format {DateFormat}.");
    }

    private static EmailSummary ToEmailSummary(MailMessageSummary message) => new(
        message.Id,
        message.Folder,
        message.From,
        [.. message.To],
        message.Subject,
        message.Date?.UtcDateTime.ToString(OutputDateFormat, CultureInfo.InvariantCulture),
        message.IsRead,
        message.HasAttachments);
}

public sealed record SearchEmailsResult(
    [property: JsonPropertyName("total")] int Total,
    [property: JsonPropertyName("messages")] IReadOnlyList<EmailSummary> Messages);

public sealed record EmailSummary(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("folder")] string Folder,
    [property: JsonPropertyName("from")] string From,
    [property: JsonPropertyName("to")] IReadOnlyList<string> To,
    [property: JsonPropertyName("subject")] string Subject,
    [property: JsonPropertyName("date")] string? Date,
    [property: JsonPropertyName("is_read")] bool IsRead,
    [property: JsonPropertyName("has_attachments")] bool HasAttachments);
