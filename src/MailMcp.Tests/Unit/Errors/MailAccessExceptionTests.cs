using MailMcp.Email;
using MailMcp.Email.Errors;

namespace MailMcp.Tests.Unit.Errors;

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
    public void Message_ForMailScopeNotGranted_TellsTheUserToSignInAgain()
    {
        var exception = new MailAccessException(MailAccessErrorKind.MailScopeNotGranted);

        Assert.Equal("Mailbox access was not granted. Sign in again and allow access to your mail.", exception.Message);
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
    public void Message_ForMessageNotFound_ContainsFolderAndId()
    {
        var exception = new MailAccessException(MailAccessErrorKind.MessageNotFound, "INBOX", "42");

        Assert.Equal("Message '42' was not found in folder 'INBOX'.", exception.Message);
        Assert.Equal("INBOX", exception.FolderName);
        Assert.Equal("42", exception.MessageId);
        Assert.Null(exception.InnerException);
    }

    [Theory]
    [InlineData(null, "42")]
    [InlineData("INBOX", null)]
    [InlineData(" ", "42")]
    public void Constructor_ForMessageNotFoundWithoutFolderOrId_Throws(string? folder, string? id)
    {
        Assert.ThrowsAny<ArgumentException>(
            () => new MailAccessException(MailAccessErrorKind.MessageNotFound, folder, id));
    }

    [Fact]
    public void Constructor_ForFolderNotFoundWithoutName_Throws()
    {
        Assert.ThrowsAny<ArgumentException>(() => new MailAccessException(MailAccessErrorKind.FolderNotFound));
    }
}
