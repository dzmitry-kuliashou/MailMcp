using System.Text;
using MailMcp.Email.Imap;
using MimeKit;

namespace MailMcp.Tests.Unit.Imap;

public class AttachmentDecoderTests
{
    private static MemoryStream Utf8(string text) => new(Encoding.ASCII.GetBytes(text));

    [Fact]
    public async Task DecodeAsync_Base64_ReturnsDecodedBytes()
    {
        var bytes = await AttachmentDecoder.DecodeAsync(
            Utf8("SGVsbG8s\r\nIHdvcmxkIQ==\r\n"), ContentEncoding.Base64, 1000, CancellationToken.None);

        Assert.Equal("Hello, world!", Encoding.ASCII.GetString(bytes!));
    }

    [Fact]
    public async Task DecodeAsync_QuotedPrintable_ReturnsDecodedBytes()
    {
        var bytes = await AttachmentDecoder.DecodeAsync(
            Utf8("caf=C3=A9 =\r\nau lait"), ContentEncoding.QuotedPrintable, 1000, CancellationToken.None);

        Assert.Equal("café au lait", Encoding.UTF8.GetString(bytes!));
    }

    [Fact]
    public async Task DecodeAsync_SevenBit_ReturnsBytesUnchanged()
    {
        var bytes = await AttachmentDecoder.DecodeAsync(
            Utf8("plain text"), ContentEncoding.SevenBit, 1000, CancellationToken.None);

        Assert.Equal("plain text", Encoding.ASCII.GetString(bytes!));
    }

    [Fact]
    public async Task DecodeAsync_ContentExactlyAtLimit_Succeeds()
    {
        var bytes = await AttachmentDecoder.DecodeAsync(
            Utf8("SGVsbG8="), ContentEncoding.Base64, 5, CancellationToken.None);

        Assert.Equal(5, bytes!.Length);
    }

    [Fact]
    public async Task DecodeAsync_ContentOneByteOverLimit_ReturnsNull()
    {
        var bytes = await AttachmentDecoder.DecodeAsync(
            Utf8("SGVsbG8="), ContentEncoding.Base64, 4, CancellationToken.None);

        Assert.Null(bytes);
    }

    [Fact]
    public async Task DecodeAsync_IdentityOneByteOverLimit_ReturnsNull()
    {
        var bytes = await AttachmentDecoder.DecodeAsync(
            Utf8("abcdef"), ContentEncoding.Binary, 5, CancellationToken.None);

        Assert.Null(bytes);
    }

    [Fact]
    public async Task DecodeAsync_LargeBase64SpanningChunks_RoundTrips()
    {
        var original = new byte[300_000];
        new Random(42).NextBytes(original);
        var encoded = Convert.ToBase64String(original, Base64FormattingOptions.InsertLineBreaks);

        var bytes = await AttachmentDecoder.DecodeAsync(
            Utf8(encoded), ContentEncoding.Base64, original.Length, CancellationToken.None);

        Assert.Equal(original, bytes);
    }
}
