namespace MailMcp.Email.OAuth;

public sealed record AuthorizationCallback(string? Code, string? Error)
{
    public static AuthorizationCallback Parse(string query, string expectedState)
    {
        var values = ParseQuery(query);

        if (!values.TryGetValue("state", out var state) || state != expectedState)
        {
            return Failed("The login response did not match this login attempt.");
        }

        if (values.ContainsKey("error"))
        {
            return Failed("Sign-in was refused or cancelled.");
        }

        if (!values.TryGetValue("code", out var code) || string.IsNullOrEmpty(code))
        {
            return Failed("The login response did not contain an authorization code.");
        }

        return new AuthorizationCallback(code, null);
    }

    private static AuthorizationCallback Failed(string error) => new(null, error);

    private static Dictionary<string, string> ParseQuery(string query)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var part in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = part.IndexOf('=');
            var key = Uri.UnescapeDataString(separator < 0 ? part : part[..separator]);
            var value = separator < 0 ? string.Empty : Uri.UnescapeDataString(part[(separator + 1)..]);
            values.TryAdd(key, value);
        }

        return values;
    }
}
