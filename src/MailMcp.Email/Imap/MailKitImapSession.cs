using System.Globalization;
using System.Text;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Security;
using MimeKit;
using Microsoft.Extensions.Logging;
using MailMcp.Email.Abstractions;
using MailMcp.Email.Errors;
using MailMcp.Email.Configuration;
using MailMcp.Email.Messages;
using MailMcp.Email.Providers;
using MailMcp.Email.Search;
using IImapFolder = MailMcp.Email.Abstractions.IImapFolder;
using MailFolder = MailMcp.Email.Folders.MailFolder;

namespace MailMcp.Email.Imap;

internal sealed class MailKitImapSession(MailSettings settings, IMailProvider mailProvider, IImapAuthenticator authenticator, ILogger<MailKitImapSession> logger) : IImapSession
{
    private const int DisconnectTimeoutSeconds = 5;
    private const int ReadChunkChars = 8192;

    private readonly ImapClient _client = new() { Timeout = settings.OperationTimeout * 1000 };

    public bool IsConnected => _client.IsConnected;

    public Task ConnectAsync(CancellationToken cancellationToken) =>
        RunAsync(
            token => _client.ConnectAsync(mailProvider.ImapEndpoint.Host, mailProvider.ImapEndpoint.Port, SecureSocketOptions.SslOnConnect, token),
            settings.ConnectTimeout,
            cancellationToken);

    public Task AuthenticateAsync(CancellationToken cancellationToken) =>
        RunAsync(
            token => authenticator.AuthenticateAsync(_client, token),
            settings.ConnectTimeout,
            cancellationToken);

    public Task<IImapFolder> OpenFolderReadOnlyAsync(string folderName, CancellationToken cancellationToken) =>
        RunValueAsync(
            async token =>
            {
                var folder = await _client.GetFolderAsync(folderName, token);
                await folder.OpenAsync(FolderAccess.ReadOnly, token);
                return (IImapFolder)new MailKitFolder(folder.FullName, folder.Count, folder.UidValidity);
            },
            settings.OperationTimeout,
            cancellationToken,
            folderName);

    public Task<IReadOnlyList<MailFolder>> ListFoldersAsync(bool includeSubfolders, CancellationToken cancellationToken) =>
        RunValueAsync(
            async token =>
            {
                var personalNamespace = _client.PersonalNamespaces.FirstOrDefault()
                    ?? throw new InvalidOperationException("The IMAP server reported no personal namespace.");

                var result = new List<MailFolder>();
                await CollectFoldersAsync(_client.GetFolder(personalNamespace), includeSubfolders, result, token);
                return (IReadOnlyList<MailFolder>)result;
            },
            settings.OperationTimeout,
            cancellationToken);

    public Task<MailSearchPage> SearchMessagesAsync(string folderName, MailSearchCriteria criteria, int offset, int limit, CancellationToken cancellationToken) =>
        RunValueAsync(
            async token =>
            {
                var folder = await _client.GetFolderAsync(folderName, token);
                await folder.OpenAsync(FolderAccess.ReadOnly, token);

                var found = await folder.SearchAsync(MailKitSearchQueryBuilder.Build(criteria), token);
                var (total, pageUids) = SearchPaging.Page(found.Select(uid => uid.Id).ToArray(), offset, limit);
                if (pageUids.Count == 0)
                {
                    return new MailSearchPage(total, []);
                }

                var summaries = await folder.FetchAsync(
                    pageUids.Select(uid => new UniqueId(uid)).ToArray(),
                    MessageSummaryItems.UniqueId | MessageSummaryItems.Envelope | MessageSummaryItems.Flags | MessageSummaryItems.BodyStructure,
                    token);

                var byUid = summaries.ToDictionary(summary => summary.UniqueId.Id);
                var messages = pageUids
                    .Where(byUid.ContainsKey)
                    .Select(uid => ToSummary(folder.FullName, byUid[uid]))
                    .ToList();
                return new MailSearchPage(total, messages);
            },
            settings.OperationTimeout,
            cancellationToken,
            folderName);

    public Task<MailMessageContent?> FetchMessageAsync(string folderName, uint uid, int maxBodyBytes, CancellationToken cancellationToken) =>
        RunValueAsync(
            async token =>
            {
                var folder = await _client.GetFolderAsync(folderName, token);
                await folder.OpenAsync(FolderAccess.ReadOnly, token);

                var uniqueId = new UniqueId(uid);
                var summaries = await folder.FetchAsync(
                    [uniqueId],
                    MessageSummaryItems.UniqueId | MessageSummaryItems.Envelope | MessageSummaryItems.Flags | MessageSummaryItems.BodyStructure,
                    token);
                var summary = summaries.FirstOrDefault();
                if (summary is null)
                {
                    return null;
                }

                var text = await ReadBodyAsync(folder, uniqueId, summary.TextBody, maxBodyBytes, token);
                var html = await ReadBodyAsync(folder, uniqueId, summary.HtmlBody, maxBodyBytes, token);
                var headers = MessageHeaderMapper.Map(summary.Envelope);

                return new MailMessageContent(
                    uid.ToString(CultureInfo.InvariantCulture),
                    folder.FullName,
                    headers.From,
                    headers.To,
                    headers.Cc,
                    headers.Subject,
                    headers.Date,
                    text.Text,
                    html.Text,
                    summary.Flags?.HasFlag(MessageFlags.Seen) ?? false,
                    text.Truncated || html.Truncated,
                    ToAttachments(summary));
            },
            settings.OperationTimeout,
            cancellationToken,
            folderName);

    public Task<MailAttachmentContent?> FetchAttachmentAsync(
        string folderName,
        uint uid,
        string partSpecifier,
        int maxBytes,
        CancellationToken cancellationToken) =>
        RunValueAsync(
            async token =>
            {
                var folder = await _client.GetFolderAsync(folderName, token);
                await folder.OpenAsync(FolderAccess.ReadOnly, token);

                var uniqueId = new UniqueId(uid);
                var summaries = await folder.FetchAsync([uniqueId], MessageSummaryItems.UniqueId | MessageSummaryItems.BodyStructure, token);
                var summary = summaries.FirstOrDefault();
                if (summary is null)
                {
                    return null;
                }

                var part = AttachmentSelection.Select(summary).FirstOrDefault(p => p.PartSpecifier == partSpecifier)
                    ?? throw new MailAccessException(
                        MailAccessErrorKind.AttachmentNotFound,
                        folder.FullName,
                        uid.ToString(CultureInfo.InvariantCulture),
                        AttachmentIds.Format(partSpecifier));

                var encoding = ParseEncoding(part.ContentTransferEncoding);
                var minimum = AttachmentSizeLimits.MinimumDecodedSize(encoding, part.Octets);
                if (minimum > maxBytes)
                {
                    throw new MailAccessException(
                        MailAccessErrorKind.AttachmentTooLarge,
                        attachmentSizeBytes: minimum,
                        attachmentSizeKind: AttachmentSizeKind.About,
                        limitBytes: maxBytes);
                }

                using var stream = await folder.GetStreamAsync(
                    uniqueId, partSpecifier, 0, AttachmentSizeLimits.MaxEncodedBytes(encoding, maxBytes), token);
                var bytes = await AttachmentDecoder.DecodeAsync(stream, encoding, maxBytes, token)
                    ?? throw new MailAccessException(
                        MailAccessErrorKind.AttachmentTooLarge,
                        attachmentSizeBytes: maxBytes,
                        attachmentSizeKind: AttachmentSizeKind.MoreThan,
                        limitBytes: maxBytes);

                return new MailAttachmentContent(part.FileName, part.ContentType.MimeType.ToLowerInvariant(), bytes);
            },
            settings.OperationTimeout,
            cancellationToken,
            folderName);

    private static ContentEncoding ParseEncoding(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "base64" => ContentEncoding.Base64,
        "quoted-printable" => ContentEncoding.QuotedPrintable,
        "x-uuencode" or "uuencode" or "x-uue" => ContentEncoding.UUEncode,
        "8bit" => ContentEncoding.EightBit,
        "binary" => ContentEncoding.Binary,
        _ => ContentEncoding.SevenBit,
    };

    private static async Task<(string? Text, bool Truncated)> ReadBodyAsync(
        MailKit.IMailFolder folder,
        UniqueId uid,
        BodyPartText? part,
        int maxBodyBytes,
        CancellationToken cancellationToken)
    {
        if (part is null)
        {
            return (null, false);
        }

        if (await folder.GetBodyPartAsync(uid, part, cancellationToken) is not TextPart textPart)
        {
            return (null, false);
        }

        if (textPart.Content is null)
        {
            return (string.Empty, false);
        }

        using var stream = textPart.Content.Open();
        using var reader = new StreamReader(stream, ResolveEncoding(textPart), detectEncodingFromByteOrderMarks: false);

        var limit = (long)maxBodyBytes + 1;
        var builder = new StringBuilder();
        var buffer = new char[ReadChunkChars];
        while (builder.Length < limit)
        {
            var wanted = (int)Math.Min(buffer.Length, limit - builder.Length);
            var read = await reader.ReadAsync(buffer.AsMemory(0, wanted), cancellationToken);
            if (read == 0)
            {
                break;
            }

            builder.Append(buffer, 0, read);
        }

        var (text, truncated) = BodyTruncation.Truncate(builder.ToString(), maxBodyBytes);
        return (text, truncated);
    }

    private static Encoding ResolveEncoding(TextPart part)
    {
        try
        {
            var encoding = part.ContentType.CharsetEncoding;
            return encoding is null
                ? Encoding.UTF8
                : Encoding.GetEncoding(encoding.CodePage, EncoderFallback.ReplacementFallback, DecoderFallback.ReplacementFallback);
        }
        catch (Exception exception) when (exception is NotSupportedException or ArgumentException)
        {
            return Encoding.UTF8;
        }
    }

    private static List<MailAttachmentInfo> ToAttachments(IMessageSummary summary)
    {
        return AttachmentSelection.Select(summary)
            .Select(part => new MailAttachmentInfo(
                AttachmentIds.Format(part.PartSpecifier),
                part.FileName,
                part.ContentType.MimeType.ToLowerInvariant(),
                part.Octets))
            .ToList();
    }

    private static MailMessageSummary ToSummary(string folderFullName, IMessageSummary summary)
    {
        var envelope = summary.Envelope;
        return new MailMessageSummary(
            summary.UniqueId.Id.ToString(CultureInfo.InvariantCulture),
            folderFullName,
            envelope?.From.Mailboxes.FirstOrDefault()?.Address ?? string.Empty,
            envelope?.To.Mailboxes.Select(mailbox => mailbox.Address).ToList() ?? [],
            envelope?.Subject ?? string.Empty,
            envelope?.Date,
            summary.Flags?.HasFlag(MessageFlags.Seen) ?? false,
            summary.Body is not null && summary.Attachments.Any());
    }

    private static async Task CollectFoldersAsync(
        MailKit.IMailFolder parent,
        bool recurse,
        List<MailFolder> result,
        CancellationToken cancellationToken)
    {
        var children = await parent.GetSubfoldersAsync(StatusItems.None, subscribedOnly: false, cancellationToken);

        foreach (var child in children)
        {
            if (child.Attributes.HasFlag(FolderAttributes.NonExistent))
            {
                continue;
            }

            result.Add(new MailFolder(child.Name, child.FullName));

            if (recurse && !child.Attributes.HasFlag(FolderAttributes.NoInferiors))
            {
                await CollectFoldersAsync(child, recurse, result, cancellationToken);
            }
        }
    }

    public Task DisconnectAsync(CancellationToken cancellationToken) =>
        RunAsync(
            token => _client.DisconnectAsync(quit: true, token),
            DisconnectTimeoutSeconds,
            cancellationToken);

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_client.IsConnected)
            {
                await DisconnectAsync(CancellationToken.None);
            }
        }
        catch (MailAccessException exception)
        {
            logger.LogDebug("IMAP disconnect during disposal failed: {Kind}", exception.Kind);
        }
        finally
        {
            _client.Dispose();
        }
    }

    private Task RunAsync(Func<CancellationToken, Task> operation, int timeoutSeconds, CancellationToken callerToken) =>
        RunValueAsync(
            async token =>
            {
                await operation(token);
                return true;
            },
            timeoutSeconds,
            callerToken);

    private async Task<T> RunValueAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        int timeoutSeconds,
        CancellationToken callerToken,
        string? folderName = null)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(callerToken);
        linked.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        try
        {
            return await operation(linked.Token);
        }
        catch (OperationCanceledException) when (!callerToken.IsCancellationRequested)
        {
            logger.LogDebug("IMAP operation timed out: {Kind}", MailAccessErrorKind.Timeout);
            throw new MailAccessException(MailAccessErrorKind.Timeout);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            var mapped = ImapExceptionMapper.Map(exception, folderName);
            logger.LogDebug("IMAP operation failed: {Kind}, {ExceptionType}", mapped.Kind, exception.GetType().Name);
            throw mapped;
        }
    }

    private sealed record MailKitFolder(string FullName, int MessageCount, uint UidValidity) : IImapFolder;
}
