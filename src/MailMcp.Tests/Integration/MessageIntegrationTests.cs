using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using MailMcp.Email.Configuration;
using MailMcp.Email.Errors;
using MailMcp.Email.Messages;

namespace MailMcp.Tests.Integration;

[Collection(DovecotCollection.Name)]
[Trait("Category", "Integration")]
public sealed class MessageIntegrationTests(DovecotFixture dovecot)
{
    private const string UserName = "messages@example.test";

    /// <summary>Between the sizes of the two seeded attachments.</summary>
    private const string AttachmentLimit = "1024";

    [Fact]
    public async Task ReadsATextMessage()
    {
        var (seeded, message) = await ReadSeededAsync(mailbox => mailbox.PlainText);

        Assert.Equal(Id(seeded.PlainText), message.Id);
        Assert.Equal(MailboxSeeder.Inbox, message.Folder);
        Assert.Equal(MailboxSeeder.Alice, message.From?.Address);
        Assert.Equal(MailboxSeeder.Bob, Assert.Single(message.To).Address);
        Assert.Equal(MailboxSeeder.PlainTextSubject, message.Subject);
        Assert.Equal(new DateTimeOffset(2024, 1, 10, 12, 0, 0, TimeSpan.Zero), message.Date);
        Assert.Equal(MailboxSeeder.PlainTextBody, message.TextBody?.TrimEnd());
        Assert.Null(message.HtmlBody);
        Assert.True(message.IsRead);
        Assert.False(message.Truncated);
        Assert.Empty(message.Attachments);
    }

    [Fact]
    public async Task ReadsAnHtmlMessage()
    {
        var (_, message) = await ReadSeededAsync(mailbox => mailbox.HtmlOnly);

        Assert.Null(message.TextBody);
        Assert.Equal(MailboxSeeder.HtmlOnlyBody, message.HtmlBody?.TrimEnd());
        Assert.False(message.IsRead);
    }

    [Fact]
    public async Task ReadsBothBodiesOfAMultipartMessage()
    {
        var (_, message) = await ReadSeededAsync(mailbox => mailbox.Alternative);

        Assert.Equal(MailboxSeeder.AlternativeTextBody, message.TextBody?.TrimEnd());
        Assert.Equal(MailboxSeeder.AlternativeHtmlBody, message.HtmlBody?.TrimEnd());
    }

    [Fact]
    public async Task ReadsNonAsciiText()
    {
        var (_, message) = await ReadSeededAsync(mailbox => mailbox.NonAscii);

        Assert.Equal(MailboxSeeder.NonAsciiSubject, message.Subject);
        Assert.Equal(MailboxSeeder.NonAsciiBody, message.TextBody?.TrimEnd());
    }

    [Fact]
    public async Task ReadsAMessageWithoutSenderSubjectAndDate()
    {
        var (_, message) = await ReadSeededAsync(mailbox => mailbox.HeaderLess);

        Assert.Null(message.From);
        Assert.Equal(string.Empty, message.Subject);
        Assert.Null(message.Date);
        Assert.Equal(MailboxSeeder.HeaderLessBody, message.TextBody?.TrimEnd());
    }

    [Fact]
    public async Task MissingMessageIsReported()
    {
        await dovecot.SeedAsync(UserName);
        await using var services = dovecot.BuildServices(UserName);

        var exception = await Assert.ThrowsAsync<MailAccessException>(
            () => Messages(services).ReadAsync(MailboxSeeder.Inbox, "9999", CancellationToken.None));

        Assert.Equal(MailAccessErrorKind.MessageNotFound, exception.Kind);
    }

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("abc")]
    public async Task InvalidMessageIdIsRejected(string id)
    {
        await using var services = dovecot.BuildServices(UserName);

        await Assert.ThrowsAsync<MailArgumentException>(
            () => Messages(services).ReadAsync(MailboxSeeder.Inbox, id, CancellationToken.None));
        await Assert.ThrowsAsync<MailArgumentException>(
            () => Attachments(services).GetAsync(MailboxSeeder.Inbox, id, "attachment-2", CancellationToken.None));
    }

    [Theory]
    [InlineData("")]
    [InlineData("2")]
    [InlineData("attachment-x")]
    public async Task InvalidAttachmentIdIsRejected(string attachmentId)
    {
        await using var services = dovecot.BuildServices(UserName);

        await Assert.ThrowsAsync<MailArgumentException>(
            () => Attachments(services).GetAsync(MailboxSeeder.Inbox, "1", attachmentId, CancellationToken.None));
    }

    [Fact]
    public async Task AttachmentWithinTheLimitHasTheSeededBytes()
    {
        var (seeded, message) = await ReadSeededAsync(mailbox => mailbox.WithAttachments);
        await using var services = BuildLimitedServices();
        var info = Assert.Single(message.Attachments, attachment => attachment.FileName == MailboxSeeder.SmallFileName);

        var attachment = await Attachments(services).GetAsync(
            MailboxSeeder.Inbox, Id(seeded.WithAttachments), info.Id, CancellationToken.None);

        Assert.Equal(MailboxSeeder.SmallFileName, attachment.FileName);
        Assert.Equal("application/octet-stream", attachment.ContentType);
        Assert.Equal(MailboxSeeder.SmallAttachment, attachment.Content);
    }

    [Fact]
    public async Task AttachmentOverTheLimitIsRejected()
    {
        var (seeded, message) = await ReadSeededAsync(mailbox => mailbox.WithAttachments);
        await using var services = BuildLimitedServices();
        var info = Assert.Single(message.Attachments, attachment => attachment.FileName == MailboxSeeder.LargeFileName);

        var exception = await Assert.ThrowsAsync<MailAccessException>(
            () => Attachments(services).GetAsync(
                MailboxSeeder.Inbox, Id(seeded.WithAttachments), info.Id, CancellationToken.None));

        Assert.Equal(MailAccessErrorKind.AttachmentTooLarge, exception.Kind);
    }

    [Fact]
    public async Task UnknownAttachmentIsReported()
    {
        var seeded = await dovecot.SeedAsync(UserName);
        await using var services = dovecot.BuildServices(UserName);

        var exception = await Assert.ThrowsAsync<MailAccessException>(
            () => Attachments(services).GetAsync(
                MailboxSeeder.Inbox, Id(seeded.WithAttachments), "attachment-9", CancellationToken.None));

        Assert.Equal(MailAccessErrorKind.AttachmentNotFound, exception.Kind);
    }

    private async Task<(SeededMailbox Seeded, MailMessageContent Message)> ReadSeededAsync(Func<SeededMailbox, uint> select)
    {
        var seeded = await dovecot.SeedAsync(UserName);
        await using var services = dovecot.BuildServices(UserName);

        var message = await Messages(services).ReadAsync(MailboxSeeder.Inbox, Id(select(seeded)), CancellationToken.None);

        return (seeded, message);
    }

    private ServiceProvider BuildLimitedServices() =>
        dovecot.BuildServices(UserName, options: new MailOptions { MaxAttachmentBytes = AttachmentLimit });

    private static IMailMessageService Messages(IServiceProvider services) =>
        services.GetRequiredService<IMailMessageService>();

    private static IMailAttachmentService Attachments(IServiceProvider services) =>
        services.GetRequiredService<IMailAttachmentService>();

    private static string Id(uint uid) => uid.ToString(CultureInfo.InvariantCulture);
}
