using MailMcp.Email.Providers;

namespace MailMcp.Tests.Unit.Providers;

public class ProviderSelectorTests
{
    [Fact]
    public void Argument_OverridesEnvironmentAndAutoDetection()
    {
        var result = ProviderSelector.Select("seznam", "other", Configured(seznam: true, other: true));

        Assert.Equal("seznam", result.Name);
        Assert.Null(result.Error);
    }

    [Fact]
    public void Environment_OverridesAutoDetection()
    {
        var result = ProviderSelector.Select(null, "other", Configured(seznam: true, other: true));

        Assert.Equal("other", result.Name);
        Assert.Null(result.Error);
    }

    [Fact]
    public void SingleConfiguredProvider_IsAutoDetected()
    {
        var result = ProviderSelector.Select(null, null, Configured(seznam: true, other: false));

        Assert.Equal("seznam", result.Name);
        Assert.Null(result.Error);
    }

    [Fact]
    public void ArgumentIsCaseInsensitive()
    {
        var result = ProviderSelector.Select("SEZNAM", null, Configured(seznam: false, other: false));

        Assert.Equal("seznam", result.Name);
        Assert.Null(result.Error);
    }

    [Fact]
    public void SeveralConfiguredProviders_Fail()
    {
        var result = ProviderSelector.Select(null, null, Configured(seznam: true, other: true));

        Assert.Null(result.Name);
        Assert.Contains("several providers configured, pass `--provider`", result.Error);
    }

    [Fact]
    public void NoConfiguredProvider_Fails()
    {
        var result = ProviderSelector.Select(null, null, Configured(seznam: false, other: false));

        Assert.Null(result.Name);
        Assert.NotNull(result.Error);
    }

    [Fact]
    public void UnknownProviderName_Fails()
    {
        var result = ProviderSelector.Select("bogus", null, Configured(seznam: true, other: false));

        Assert.Null(result.Name);
        Assert.Contains("Unknown provider 'bogus'", result.Error);
    }

    private static IReadOnlyDictionary<string, bool> Configured(bool seznam, bool other) =>
        new Dictionary<string, bool>
        {
            ["seznam"] = seznam,
            ["other"] = other,
        };
}
