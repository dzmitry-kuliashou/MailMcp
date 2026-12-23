using MailMcp.Http.SignIn;

namespace MailMcp.Tests.Unit.Http;

public class SingleUseStoreTests
{
    private readonly ManualTimeProvider _time = new();
    private readonly SingleUseStore<string> _store;

    public SingleUseStoreTests() => _store = new SingleUseStore<string>(_time);

    [Fact]
    public void ValueIsHandedOutOnce()
    {
        _store.Add("state", "browser", "value");

        Assert.Equal("value", _store.Take("state", "browser"));
        Assert.Null(_store.Take("state", "browser"));
    }

    [Theory]
    [InlineData("other-state", "browser")]
    [InlineData("state", "other-browser")]
    [InlineData("state", null)]
    public void WrongKeyOrBrowserGetsNothingAndLeavesTheValue(string key, string? browser)
    {
        _store.Add("state", "browser", "value");

        Assert.Null(_store.Take(key, browser));
        Assert.Equal("value", _store.Take("state", "browser"));
    }

    [Fact]
    public void ExpiredValueIsNotHandedOut()
    {
        _store.Add("state", "browser", "value");
        _time.Now += SingleUseStore<string>.Lifetime;

        Assert.Null(_store.Take("state", "browser"));
    }

    [Fact]
    public void OldestValueMakesRoomWhenTheStoreIsFull()
    {
        for (var index = 0; index <= SingleUseStore<string>.Capacity; index++)
        {
            _store.Add($"state-{index}", "browser", "value");
            _time.Now += TimeSpan.FromSeconds(1);
        }

        Assert.Null(_store.Take("state-0", "browser"));
        Assert.Equal("value", _store.Take("state-1", "browser"));
    }

    private sealed class ManualTimeProvider : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
    }
}
