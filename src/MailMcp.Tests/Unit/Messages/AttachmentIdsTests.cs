using MailMcp.Email.Messages;

namespace MailMcp.Tests.Unit.Messages;

public class AttachmentIdsTests
{
    [Theory]
    [InlineData("2", "attachment-2")]
    [InlineData("1.2", "attachment-1.2")]
    [InlineData("1.2.3", "attachment-1.2.3")]
    public void Format_PrefixesPartSpecifier_AndMatchesPattern(string partSpecifier, string expected)
    {
        var id = AttachmentIds.Format(partSpecifier);

        Assert.Equal(expected, id);
        Assert.Matches(AttachmentIds.Pattern, id);
    }

    [Theory]
    [InlineData("attachment-")]
    [InlineData("attachment-1.")]
    [InlineData("attachment-a")]
    [InlineData("2")]
    public void Pattern_RejectsMalformedIds(string id)
    {
        Assert.DoesNotMatch(AttachmentIds.Pattern, id);
    }

    [Theory]
    [InlineData("attachment-1", "1")]
    [InlineData("attachment-2.1", "2.1")]
    [InlineData("attachment-1.2.3", "1.2.3")]
    public void TryParse_ValidId_ReturnsPartSpecifier(string id, string expected)
    {
        Assert.True(AttachmentIds.TryParse(id, out var partSpecifier));
        Assert.Equal(expected, partSpecifier);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    [InlineData("attachment-")]
    [InlineData("attachment-1.")]
    [InlineData("attachment-.1")]
    [InlineData("attachment-1..2")]
    [InlineData("attachment-a")]
    [InlineData("attachment-1\n")]
    [InlineData(" attachment-1")]
    [InlineData("Attachment-1")]
    [InlineData("1")]
    public void TryParse_InvalidId_ReturnsFalse(string? id)
    {
        Assert.False(AttachmentIds.TryParse(id, out var partSpecifier));
        Assert.Equal(string.Empty, partSpecifier);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void Format_BlankPartSpecifier_Throws(string partSpecifier)
    {
        Assert.ThrowsAny<ArgumentException>(() => AttachmentIds.Format(partSpecifier));
    }
}
