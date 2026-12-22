namespace MailMcp.Email.Providers;

public static class ProviderSelector
{
    public static ProviderSelection Select(
        string? argument,
        string? environment,
        IReadOnlyDictionary<string, bool> configured)
    {
        var requested = Normalize(argument) ?? Normalize(environment);
        if (requested is not null)
        {
            return configured.ContainsKey(requested)
                ? ProviderSelection.Found(requested)
                : ProviderSelection.Failed($"Unknown provider '{requested}'. Known providers: {string.Join(", ", configured.Keys)}.");
        }

        var candidates = configured.Where(pair => pair.Value).Select(pair => pair.Key).ToList();
        return candidates.Count switch
        {
            1 => ProviderSelection.Found(candidates[0]),
            0 => ProviderSelection.Failed("No mail provider is configured. Pass --provider or set the provider's variables."),
            _ => ProviderSelection.Failed("several providers configured, pass `--provider`."),
        };
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();
}

public sealed record ProviderSelection(string? Name, string? Error)
{
    public static ProviderSelection Found(string name) => new(name, null);

    public static ProviderSelection Failed(string error) => new(null, error);
}
