namespace MailMcp.Http.SignIn;

/// <summary>
/// Short-lived values of a sign-in in progress, kept in memory only. A value is handed out once, and only to the
/// browser it was added for.
/// </summary>
public sealed class SingleUseStore<T>(TimeProvider timeProvider)
    where T : class
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);

    // Anyone who can reach the server can start a sign-in, so memory use has to be bounded.
    public const int Capacity = 100;

    private readonly Lock _gate = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public void Add(string key, string browser, T value)
    {
        lock (_gate)
        {
            var now = timeProvider.GetUtcNow();
            foreach (var expired in _entries.Where(entry => entry.Value.Expires <= now).Select(entry => entry.Key).ToList())
            {
                _entries.Remove(expired);
            }

            if (_entries.Count >= Capacity)
            {
                _entries.Remove(_entries.MinBy(entry => entry.Value.Expires).Key);
            }

            _entries[key] = new Entry(browser, value, now + Lifetime);
        }
    }

    /// <summary>Returns null for an unknown or expired key and for another browser, whose attempt changes nothing.</summary>
    public T? Take(string key, string? browser)
    {
        lock (_gate)
        {
            if (!_entries.TryGetValue(key, out var entry) || entry.Browser != browser)
            {
                return null;
            }

            _entries.Remove(key);
            return entry.Expires > timeProvider.GetUtcNow() ? entry.Value : null;
        }
    }

    // A class, so that no generated ToString can print the value.
    private sealed class Entry(string browser, T value, DateTimeOffset expires)
    {
        public string Browser { get; } = browser;

        public T Value { get; } = value;

        public DateTimeOffset Expires { get; } = expires;
    }
}
