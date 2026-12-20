using MailKit;
using MailKit.Net.Imap;
using MailKit.Security;
using MailMcp.Email.Errors;

namespace MailMcp.Email.Imap;

internal static class ImapExceptionMapper
{
    public static MailAccessException Map(Exception exception, string? folderName = null) => exception switch
    {
        MailAccessException mailAccess => mailAccess,
        AuthenticationException or SaslException => new(MailAccessErrorKind.AuthenticationFailed),
        ServiceNotAuthenticatedException => new(MailAccessErrorKind.AuthenticationFailed),
        FolderNotFoundException or ImapCommandException { Response: ImapCommandResponse.No } when folderName is not null
            => new(MailAccessErrorKind.FolderNotFound, folderName),
        ImapCommandException => new(MailAccessErrorKind.ImapError),
        ServiceNotConnectedException or ProtocolException or SslHandshakeException
            or IOException or System.Net.Sockets.SocketException
            => new(MailAccessErrorKind.ConnectionFailed),
        TimeoutException => new(MailAccessErrorKind.Timeout),
        _ => new(MailAccessErrorKind.ImapError),
    };
}
