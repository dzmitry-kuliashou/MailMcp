using MailMcp.Email.Messages;

namespace MailMcp.Tests;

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
    [InlineData("")]
    [InlineData(" ")]
    public void Format_BlankPartSpecifier_Throws(string partSpecifier)
    {
        Assert.ThrowsAny<ArgumentException>(() => AttachmentIds.Format(partSpecifier));
    }
}
