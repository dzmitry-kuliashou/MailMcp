using MailMcp.Email;
using MailMcp.Email.Errors;

namespace MailMcp.Tests;

public class MailAccessExceptionTests
{
    [Theory]
    [InlineData(MailAccessErrorKind.AuthenticationFailed)]
    [InlineData(MailAccessErrorKind.ConnectionFailed)]
    [InlineData(MailAccessErrorKind.Timeout)]
    [InlineData(MailAccessErrorKind.ImapError)]
    public void Message_ForEachKind_IsFixedAndHasNoInnerException(MailAccessErrorKind kind)
    {
        var exception = new MailAccessException(kind);

        Assert.False(string.IsNullOrWhiteSpace(exception.Message));
        Assert.Equal(kind, exception.Kind);
        Assert.Null(exception.InnerException);
    }

    [Fact]
    public void Message_ForFolderNotFound_ContainsFolderName()
    {
        var exception = new MailAccessException(MailAccessErrorKind.FolderNotFound, "Archiv/2024");

        Assert.Contains("Archiv/2024", exception.Message);
        Assert.Equal("Archiv/2024", exception.FolderName);
        Assert.Null(exception.InnerException);
    }

    [Fact]
    public void Constructor_ForFolderNotFoundWithoutName_Throws()
    {
        Assert.ThrowsAny<ArgumentException>(() => new MailAccessException(MailAccessErrorKind.FolderNotFound));
    }
}
