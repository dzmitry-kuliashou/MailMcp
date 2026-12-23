using MailMcp.Email.Messages;

namespace MailMcp.Tests.Unit.Messages;

public class BodyTruncationTests
{
    [Fact]
    public void Truncate_UnderLimit_ReturnsTextUnchanged()
    {
        var (text, truncated) = BodyTruncation.Truncate("hello", 10);

        Assert.Equal("hello", text);
        Assert.False(truncated);
    }

    [Fact]
    public void Truncate_ExactlyAtLimit_IsNotTruncated()
    {
        var (text, truncated) = BodyTruncation.Truncate("hello", 5);

        Assert.Equal("hello", text);
        Assert.False(truncated);
    }

    [Fact]
    public void Truncate_OverLimit_CutsAndFlags()
    {
        var (text, truncated) = BodyTruncation.Truncate("hello world", 5);

        Assert.Equal("hello", text);
        Assert.True(truncated);
    }

    [Fact]
    public void Truncate_EmptyText_IsNotTruncated()
    {
        var (text, truncated) = BodyTruncation.Truncate(string.Empty, 0);

        Assert.Equal(string.Empty, text);
        Assert.False(truncated);
    }

    [Theory]
    [InlineData(4, "aéb", false)]
    [InlineData(3, "aé", true)]
    [InlineData(2, "a", true)]
    [InlineData(1, "a", true)]
    public void Truncate_MultiByteCharacter_IsNeverSplit(int maxBytes, string expected, bool expectedTruncated)
    {
        var (text, truncated) = BodyTruncation.Truncate("aéb", maxBytes);

        Assert.Equal(expected, text);
        Assert.Equal(expectedTruncated, truncated);
    }

    [Theory]
    [InlineData(6, "a😀b", false)]
    [InlineData(5, "a😀", true)]
    [InlineData(4, "a", true)]
    [InlineData(1, "a", true)]
    public void Truncate_SurrogatePair_IsNeverSplit(int maxBytes, string expected, bool expectedTruncated)
    {
        var (text, truncated) = BodyTruncation.Truncate("a😀b", maxBytes);

        Assert.Equal(expected, text);
        Assert.Equal(expectedTruncated, truncated);
    }
}
