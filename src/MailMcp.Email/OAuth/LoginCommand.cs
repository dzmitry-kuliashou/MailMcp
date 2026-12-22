using MailMcp.Email.Providers;

namespace MailMcp.Email.OAuth;

public sealed class LoginCommand(IMailProvider provider, LoginFlow flow, IBrowserLauncher browser)
{
    public async Task<int> RunAsync(CancellationToken cancellationToken)
    {
        var attempt = flow.Start(cancellationToken);

        // Completed already means the attempt never started, so there is nothing to sign in to.
        if (!attempt.Completion.IsCompleted)
        {
            Console.Error.WriteLine("Open this URL to sign in:");
            Console.Error.WriteLine(attempt.AuthorizeUrl);
            if (!browser.TryOpen(attempt.AuthorizeUrl))
            {
                Console.Error.WriteLine("Could not open a browser. Open the URL above manually.");
            }
        }

        var result = await attempt.Completion;
        if (result.Error is not null)
        {
            Console.Error.WriteLine(result.Error);
            return 1;
        }

        Console.Error.WriteLine($"Signed in to {provider.Name}. The refresh token is saved.");
        return 0;
    }
}
