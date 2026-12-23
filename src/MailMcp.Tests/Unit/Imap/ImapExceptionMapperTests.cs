using MailKit;
using MailKit.Net.Imap;
using MailKit.Security;
using MailMcp.Email;
using MailMcp.Email.Errors;
using MailMcp.Email.Imap;

namespace MailMcp.Tests.Unit.Imap;

public class ImapExceptionMapperTests
{
    private const string Username = "user@seznam.cz";
    private const string Password = "app-password-7731";

    [Fact]
    public void Map_AuthenticationException_IsAuthenticationFailedWithoutServerText()
    {
        var mapped = ImapExceptionMapper.Map(new AuthenticationException($"Invalid login {Username} {Password}"));

        AssertSafe(mapped, MailAccessErrorKind.AuthenticationFailed);
    }

    [Fact]
    public void Map_SaslException_IsAuthenticationFailedWithoutServerText()
    {
        var mapped = ImapExceptionMapper.Map(new SaslException("PLAIN", SaslErrorCode.InvalidChallenge, $"bad {Password}"));

        AssertSafe(mapped, MailAccessErrorKind.AuthenticationFailed);
    }

    [Fact]
    public void Map_ServiceNotAuthenticatedException_IsAuthenticationFailed()
    {
        var mapped = ImapExceptionMapper.Map(new ServiceNotAuthenticatedException());

        AssertSafe(mapped, MailAccessErrorKind.AuthenticationFailed);
    }

    [Fact]
    public void Map_ImapCommandExceptionOnOpen_IsFolderNotFoundWithFolderName()
    {
        var mapped = ImapExceptionMapper.Map(
            new ImapCommandException(ImapCommandResponse.No, $"Mailbox does not exist for {Username}"),
            "Archiv/2024");

        AssertSafe(mapped, MailAccessErrorKind.FolderNotFound);
        Assert.Contains("Archiv/2024", mapped.Message);
    }

    [Fact]
    public void Map_FolderNotFoundException_IsFolderNotFoundWithFolderName()
    {
        var mapped = ImapExceptionMapper.Map(new FolderNotFoundException("Archiv/2024"), "Archiv/2024");

        AssertSafe(mapped, MailAccessErrorKind.FolderNotFound);
        Assert.Contains("Archiv/2024", mapped.Message);
    }

    [Fact]
    public void Map_FolderNotFoundExceptionWithoutFolderName_IsImapError()
    {
        var mapped = ImapExceptionMapper.Map(new FolderNotFoundException("Archiv/2024"));

        AssertSafe(mapped, MailAccessErrorKind.ImapError);
    }

    [Fact]
    public void Map_BadImapCommandExceptionOnOpen_IsImapErrorNotFolderNotFound()
    {
        var mapped = ImapExceptionMapper.Map(
            new ImapCommandException(ImapCommandResponse.Bad, $"EXAMINE {Password}"),
            "Archiv/2024");

        AssertSafe(mapped, MailAccessErrorKind.ImapError);
    }

    [Fact]
    public void Map_ImapCommandExceptionOutsideOpen_IsImapErrorWithoutServerText()
    {
        var mapped = ImapExceptionMapper.Map(new ImapCommandException(ImapCommandResponse.Bad, $"SEARCH {Password}"));

        AssertSafe(mapped, MailAccessErrorKind.ImapError);
    }

    [Fact]
    public void Map_ProtocolException_IsConnectionFailedWithoutServerText()
    {
        var mapped = ImapExceptionMapper.Map(new ImapProtocolException($"Unexpected {Username}"));

        AssertSafe(mapped, MailAccessErrorKind.ConnectionFailed);
    }

    [Fact]
    public void Map_ServiceNotConnectedException_IsConnectionFailed()
    {
        var mapped = ImapExceptionMapper.Map(new ServiceNotConnectedException());

        AssertSafe(mapped, MailAccessErrorKind.ConnectionFailed);
    }

    [Fact]
    public void Map_IOException_IsConnectionFailedWithoutServerText()
    {
        var mapped = ImapExceptionMapper.Map(new IOException($"reset for {Password}"));

        AssertSafe(mapped, MailAccessErrorKind.ConnectionFailed);
    }

    [Fact]
    public void Map_SocketException_IsConnectionFailed()
    {
        var mapped = ImapExceptionMapper.Map(new System.Net.Sockets.SocketException());

        AssertSafe(mapped, MailAccessErrorKind.ConnectionFailed);
    }

    [Fact]
    public void Map_SslHandshakeException_IsConnectionFailed()
    {
        var mapped = ImapExceptionMapper.Map(new SslHandshakeException("certificate rejected"));

        AssertSafe(mapped, MailAccessErrorKind.ConnectionFailed);
    }

    [Fact]
    public void Map_TimeoutException_IsTimeout()
    {
        var mapped = ImapExceptionMapper.Map(new TimeoutException("deadline"));

        AssertSafe(mapped, MailAccessErrorKind.Timeout);
    }

    [Fact]
    public void Map_UnknownException_IsImapErrorWithoutServerText()
    {
        var mapped = ImapExceptionMapper.Map(new InvalidOperationException($"secret {Password}"));

        AssertSafe(mapped, MailAccessErrorKind.ImapError);
    }

    private static void AssertSafe(MailAccessException mapped, MailAccessErrorKind kind)
    {
        Assert.Equal(kind, mapped.Kind);
        Assert.Null(mapped.InnerException);
        Assert.DoesNotContain(Username, mapped.Message);
        Assert.DoesNotContain(Password, mapped.Message);
    }
}
