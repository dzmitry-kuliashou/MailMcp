using System.ComponentModel;
using System.Text.Json.Serialization;
using MailMcp.Email.OAuth;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol;
using ModelContextProtocol.Server;

namespace MailMcp.AuthTools;

[McpServerToolType]
public sealed class LoginTool(
    LoginFlow flow,
    IBrowserLauncher browser,
    IHostApplicationLifetime lifetime,
    ILogger<LoginTool> logger)
{
    [McpServerTool(Name = "login", ReadOnly = false, Destructive = false)]
    [Description("Signs in to the mailbox: opens the provider's sign-in page in the browser and returns its URL at once. The user has 5 minutes to finish signing in; show them the URL, then wait for them to confirm before using the mail tools.")]
    public async Task<LoginToolResult> LoginAsync()
    {
        // The attempt outlives this call, so only the server shutting down may cancel it.
        var attempt = flow.Start(lifetime.ApplicationStopping);
        if (attempt.Completion.IsCompleted)
        {
            var result = await attempt.Completion;
            throw new McpException(result.Error ?? "Sign-in could not be started.");
        }

        _ = LogOutcomeAsync(attempt.Completion);
        browser.TryOpen(attempt.AuthorizeUrl);

        // A launcher can report failure although the page opened, so the URL is always offered.
        return new LoginToolResult(
            attempt.AuthorizeUrl.AbsoluteUri,
            "Finish signing in in the browser. If no page opened, open the URL manually.");
    }

    private async Task LogOutcomeAsync(Task<LoginResult> completion)
    {
        try
        {
            var result = await completion;
            if (result.Error is not null)
            {
                logger.LogWarning("Sign-in failed: {Error}", result.Error);
            }
        }
        catch (Exception exception)
        {
            // Nothing else observes the attempt. Only the type is logged, so no token can leak.
            logger.LogWarning("Sign-in failed: {ExceptionType}", exception.GetType().Name);
        }
    }
}

public sealed record LoginToolResult(
    [property: JsonPropertyName("authorize_url")] string AuthorizeUrl,
    [property: JsonPropertyName("message")] string Message);
