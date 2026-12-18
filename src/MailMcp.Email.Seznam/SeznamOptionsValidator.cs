using Microsoft.Extensions.Options;

namespace MailMcp.Email.Seznam;

public sealed class SeznamOptionsValidator : IValidateOptions<SeznamOptions>
{
    public ValidateOptionsResult Validate(string? name, SeznamOptions options)
    {
        var failures = new List<string>();

        if (string.IsNullOrWhiteSpace(options.ClientId))
        {
            failures.Add("SEZNAM_OAUTH_CLIENT_ID is required and must not be empty.");
        }

        if (string.IsNullOrWhiteSpace(options.ClientSecret))
        {
            failures.Add("SEZNAM_OAUTH_CLIENT_SECRET is required and must not be empty.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}
