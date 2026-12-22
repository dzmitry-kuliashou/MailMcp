using System.ComponentModel;
using System.Text.Json.Serialization;
using MailMcp.Email.Abstractions;
using MailMcp.Email.OAuth;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace MailMcp.AuthTools;

[McpServerToolType]
public sealed class LogoutTool(LogoutService logoutService, IImapConnection connection)
{
    [McpServerTool(Name = "logout", ReadOnly = false, Destructive = true)]
    [Description("Signs out of the mailbox: revokes the access of this server and deletes the token stored on this computer. No mail is changed. Use only when the user asks to sign out.")]
    public async Task<LogoutResult> LogoutAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var revoked = await logoutService.LogoutAsync(cancellationToken);
            return new LogoutResult(revoked, revoked
                ? "Signed out."
                : "Signed out on this computer, but the token could not be revoked and may still be valid at the mail provider.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new McpException("Sign-out failed: the stored token could not be deleted.");
        }
        finally
        {
            await connection.ResetAsync();
        }
    }
}

public sealed record LogoutResult(
    [property: JsonPropertyName("revoked")] bool Revoked,
    [property: JsonPropertyName("message")] string Message);
