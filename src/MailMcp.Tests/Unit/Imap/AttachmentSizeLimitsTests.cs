using MailMcp.Email.Imap;
using MimeKit;

namespace MailMcp.Tests.Unit.Imap;

public class AttachmentSizeLimitsTests
{
    [Fact]
    public void MinimumDecodedSize_Base64_IsBelowThreeQuartersOfOctets()
    {
        Assert.Equal(694, AttachmentSizeLimits.MinimumDecodedSize(ContentEncoding.Base64, 1000));
    }

    [Fact]
    public void MinimumDecodedSize_Base64_TinyInput_IsZero()
    {
        Assert.Equal(0, AttachmentSizeLimits.MinimumDecodedSize(ContentEncoding.Base64, 3));
    }

    [Theory]
    [InlineData(ContentEncoding.SevenBit)]
    [InlineData(ContentEncoding.EightBit)]
    [InlineData(ContentEncoding.Binary)]
    public void MinimumDecodedSize_IdentityEncodings_ReturnOctets(ContentEncoding encoding)
    {
        Assert.Equal(1234, AttachmentSizeLimits.MinimumDecodedSize(encoding, 1234));
    }

    [Theory]
    [InlineData(ContentEncoding.QuotedPrintable)]
    [InlineData(ContentEncoding.UUEncode)]
    public void MinimumDecodedSize_NoSafeBound_ReturnsZero(ContentEncoding encoding)
    {
        Assert.Equal(0, AttachmentSizeLimits.MinimumDecodedSize(encoding, 1234));
    }

    [Theory]
    [InlineData(10_485_760)]
    [InlineData(1000)]
    [InlineData(1)]
    public void MinimumDecodedSize_Base64WithLineBreaks_DoesNotRejectContentAtLimit(int limit)
    {
        // 76-character lines separated by CRLF, as produced by standard MIME encoders.
        var encodedLength = (long)Math.Ceiling(limit / 3.0) * 4;
        var octets = encodedLength + (encodedLength / 76 + 1) * 2;

        Assert.True(AttachmentSizeLimits.MinimumDecodedSize(ContentEncoding.Base64, octets) <= limit);
    }

    [Theory]
    [InlineData(ContentEncoding.Base64)]
    [InlineData(ContentEncoding.QuotedPrintable)]
    [InlineData(ContentEncoding.UUEncode)]
    [InlineData(ContentEncoding.SevenBit)]
    [InlineData(ContentEncoding.EightBit)]
    [InlineData(ContentEncoding.Binary)]
    public void MaxEncodedBytes_ExceedsWorstCaseEncodedSizeOfContentAtLimit(ContentEncoding encoding)
    {
        const int limit = 10_485_760;

        // Worst-case encoded length of `limit` bytes, with line breaks and escapes.
        long worstCase = encoding switch
        {
            ContentEncoding.Base64 => (long)Math.Ceiling(limit / 3.0) * 4 + (limit / 57 + 1) * 2,
            ContentEncoding.QuotedPrintable => (long)limit * 3 + (limit / 25 + 1) * 3,
            ContentEncoding.UUEncode => (long)Math.Ceiling(limit / 45.0) * 62,
            _ => limit,
        };

        Assert.True(AttachmentSizeLimits.MaxEncodedBytes(encoding, limit) > worstCase);
    }

    [Fact]
    public void MaxEncodedBytes_IdentityEncodings_AllowsExactlyOneByteOverLimit()
    {
        Assert.Equal(101, AttachmentSizeLimits.MaxEncodedBytes(ContentEncoding.Binary, 100));
    }

    [Fact]
    public void MaxEncodedBytes_LargeLimit_DoesNotOverflow()
    {
        Assert.True(AttachmentSizeLimits.MaxEncodedBytes(ContentEncoding.QuotedPrintable, int.MaxValue) > 0);
    }
}
