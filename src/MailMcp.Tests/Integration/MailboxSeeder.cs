using System.Text;
using MailKit;
using MailKit.Net.Imap;
using MimeKit;

namespace MailMcp.Tests.Integration;

/// <summary>The ids of the seeded messages. <see cref="Archived"/> is in the order the messages were appended.</summary>
internal sealed record SeededMailbox(
    uint PlainText,
    uint HtmlOnly,
    uint Alternative,
    uint NonAscii,
    uint WithAttachments,
    uint HeaderLess,
    IReadOnlyList<uint> Archived,
    uint Nested);

/// <summary>Puts the same folders and messages into any empty mailbox.</summary>
internal static class MailboxSeeder
{
    public const string Inbox = "INBOX";
    public const string Archive = "Archive";
    public const string NestedFolder = "Archive/2024";
    public const int ArchivedCount = 7;

    public const string PlainTextSubject = "Quarterly report";
    public const string PlainTextBody = "The quarterly numbers are ready. The password of the day is marmalade.";
    public const string HtmlOnlySubject = "Newsletter";
    public const string HtmlOnlyBody = "<p>Fresh <b>news</b> from the orchard.</p>";
    public const string AlternativeSubject = "Meeting invitation";
    public const string AlternativeTextBody = "We meet on Friday.";
    public const string AlternativeHtmlBody = "<p>We meet on <i>Friday</i>.</p>";
    public const string NonAsciiSubject = "Příliš žluťoučký kůň";
    public const string NonAsciiBody = "Úpěl ďábelské ódy.";
    public const string AttachmentsSubject = "Invoice";
    public const string AttachmentsBody = "Both files are attached.";
    public const string HeaderLessBody = "This message has no sender, subject or date.";

    public const string Alice = "alice@example.test";
    public const string Bob = "bob@example.test";
    public const string Carol = "carol@example.test";
    public const string Dave = "dave@example.test";

    public const string SmallFileName = "small.bin";
    public const string LargeFileName = "large.bin";

    public static readonly byte[] SmallAttachment = Enumerable.Range(0, 200).Select(i => (byte)i).ToArray();
    public static readonly byte[] LargeAttachment = Enumerable.Range(0, 4096).Select(i => (byte)(i * 7)).ToArray();

    public static async Task<SeededMailbox> SeedAsync(ImapClient client, CancellationToken cancellationToken)
    {
        var root = client.GetFolder(client.PersonalNamespaces[0]);
        var archive = await GetOrCreateAsync(root, Archive, cancellationToken);
        var nested = await GetOrCreateAsync(archive, "2024", cancellationToken);
        var inbox = client.Inbox;

        var plainText = await AppendAsync(
            inbox, Message(Alice, Bob, PlainTextSubject, Text("plain", PlainTextBody)), On(1, 10), seen: true, cancellationToken);
        var htmlOnly = await AppendAsync(
            inbox, Message(Carol, Dave, HtmlOnlySubject, Text("html", HtmlOnlyBody)), On(2, 15), seen: false, cancellationToken);
        var alternative = await AppendAsync(
            inbox,
            Message(Alice, Dave, AlternativeSubject, new MultipartAlternative
            {
                Text("plain", AlternativeTextBody),
                Text("html", AlternativeHtmlBody),
            }),
            On(3, 20),
            seen: false,
            cancellationToken);
        var nonAscii = await AppendAsync(
            inbox, Message(Carol, Bob, NonAsciiSubject, Text("plain", NonAsciiBody)), On(4, 5), seen: true, cancellationToken);
        var withAttachments = await AppendAsync(
            inbox,
            Message(Alice, Bob, AttachmentsSubject, new Multipart("mixed")
            {
                Text("plain", AttachmentsBody),
                Attachment(SmallFileName, SmallAttachment),
                Attachment(LargeFileName, LargeAttachment),
            }),
            On(5, 1),
            seen: false,
            cancellationToken);

        var bare = new MimeMessage { Body = Text("plain", HeaderLessBody) };
        bare.To.Add(MailboxAddress.Parse(Bob));
        bare.Headers.Remove(HeaderId.From);
        bare.Headers.Remove(HeaderId.Subject);
        bare.Headers.Remove(HeaderId.Date);
        var headerLess = await AppendAsync(inbox, bare, On(6, 1), seen: true, cancellationToken);

        var archived = new List<uint>();
        for (var number = 1; number <= ArchivedCount; number++)
        {
            var message = Message(Dave, Bob, $"Archived {number}", Text("plain", $"Archived message {number}."));
            archived.Add(await AppendAsync(archive, message, On(7, number), seen: true, cancellationToken));
        }

        var nestedMessage = await AppendAsync(
            nested, Message(Dave, Bob, "Old contract", Text("plain", "Signed long ago.")), On(8, 1), seen: true, cancellationToken);

        return new SeededMailbox(plainText, htmlOnly, alternative, nonAscii, withAttachments, headerLess, archived, nestedMessage);

        MimeMessage Message(string from, string to, string subject, MimeEntity body)
        {
            var message = new MimeMessage { Subject = subject, Body = body };
            message.From.Add(MailboxAddress.Parse(from));
            message.To.Add(MailboxAddress.Parse(to));
            return message;
        }
    }

    /// <summary>The arrival date of a seeded message, at noon so that no time zone moves it to another day.</summary>
    private static DateTimeOffset On(int month, int day) => new(2024, month, day, 12, 0, 0, TimeSpan.Zero);

    private static TextPart Text(string subtype, string text)
    {
        var part = new TextPart(subtype);
        part.SetText(Encoding.UTF8, text);
        return part;
    }

    private static MimePart Attachment(string fileName, byte[] content) => new("application", "octet-stream")
    {
        Content = new MimeContent(new MemoryStream(content)),
        ContentDisposition = new ContentDisposition(ContentDisposition.Attachment),
        ContentTransferEncoding = ContentEncoding.Base64,
        FileName = fileName,
    };

    private static async Task<IMailFolder> GetOrCreateAsync(IMailFolder parent, string name, CancellationToken cancellationToken)
    {
        var children = await parent.GetSubfoldersAsync(StatusItems.None, subscribedOnly: false, cancellationToken);
        return children.FirstOrDefault(child => child.Name == name && !child.Attributes.HasFlag(FolderAttributes.NonExistent))
            ?? await parent.CreateAsync(name, isMessageFolder: true, cancellationToken)
            ?? throw new InvalidOperationException($"The folder {name} was not created.");
    }

    private static async Task<uint> AppendAsync(
        IMailFolder folder,
        MimeMessage message,
        DateTimeOffset date,
        bool seen,
        CancellationToken cancellationToken)
    {
        // The header-less message must stay without a Date header.
        if (message.Headers.Contains(HeaderId.Subject))
        {
            message.Date = date;
        }

        var request = new AppendRequest(message, seen ? MessageFlags.Seen : MessageFlags.None, date);
        var uid = await folder.AppendAsync(request, cancellationToken)
            ?? throw new InvalidOperationException("The server did not report the id of an appended message.");
        return uid.Id;
    }
}
