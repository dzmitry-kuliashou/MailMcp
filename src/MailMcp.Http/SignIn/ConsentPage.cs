using System.Net;
using System.Text;

namespace MailMcp.Http.SignIn;

public static class ConsentPage
{
    /// <summary>
    /// The page a user has to confirm before being sent to the mail provider. Submitting it repeats the
    /// authorization request as a POST to the same endpoint, so the server checks that request again.
    /// </summary>
    public static string Render(
        string providerName,
        string clientId,
        string redirectUri,
        IEnumerable<KeyValuePair<string, string>> requestParameters,
        string antiforgeryFieldName,
        string antiforgeryToken)
    {
        var fields = new StringBuilder();
        foreach (var (name, value) in requestParameters.Append(new(antiforgeryFieldName, antiforgeryToken)))
        {
            fields.Append($"""<input type="hidden" name="{Encode(name)}" value="{Encode(value)}">""").Append('\n');
        }

        return $$"""
            <!DOCTYPE html>
            <html lang="en">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width, initial-scale=1">
            <title>Allow mailbox access</title>
            <style>body { font-family: sans-serif; max-width: 32rem; margin: 3rem auto; padding: 0 1rem; line-height: 1.5 }</style>
            </head>
            <body>
            <h1>Allow access to your mailbox?</h1>
            <p>The application <strong>{{Encode(clientId)}}</strong> asks to <strong>read</strong> your {{Encode(providerName)}} mailbox:
            list folders, search and read messages, and download attachments. It cannot change or send mail.</p>
            <p>After sign-in you are sent back to <strong>{{Encode(redirectUri)}}</strong>.</p>
            <p>Continue only if you started this sign-in yourself.</p>
            <form method="post" action="/authorize">
            {{fields}}<button type="submit">Allow and sign in with {{Encode(providerName)}}</button>
            </form>
            </body>
            </html>
            """;
    }

    private static string Encode(string value) => WebUtility.HtmlEncode(value);
}
