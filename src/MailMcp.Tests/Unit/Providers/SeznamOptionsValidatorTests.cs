using MailMcp.Email.Seznam;

namespace MailMcp.Tests.Unit.Providers;

public class SeznamOptionsValidatorTests
{
    [Fact]
    public void Validate_WithClientIdAndSecret_Succeeds()
    {
        var result = new SeznamOptionsValidator().Validate(null, new SeznamOptions
        {
            ClientId = "client-id",
            ClientSecret = "client-secret",
        });

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_WhenClientIdMissing_FailsWithVariableName()
    {
        var result = new SeznamOptionsValidator().Validate(null, new SeznamOptions
        {
            ClientId = "  ",
            ClientSecret = "client-secret",
        });

        Assert.True(result.Failed);
        Assert.Contains(result.Failures, failure => failure.Contains("SEZNAM_OAUTH_CLIENT_ID"));
    }

    [Fact]
    public void Validate_WhenClientSecretMissing_FailsWithVariableName()
    {
        var result = new SeznamOptionsValidator().Validate(null, new SeznamOptions
        {
            ClientId = "client-id",
            ClientSecret = null,
        });

        Assert.True(result.Failed);
        Assert.Contains(result.Failures, failure => failure.Contains("SEZNAM_OAUTH_CLIENT_SECRET"));
    }

    [Fact]
    public void Validate_WhenIdIsMissing_DoesNotEchoTheSecret()
    {
        var result = new SeznamOptionsValidator().Validate(null, new SeznamOptions
        {
            ClientId = null,
            ClientSecret = "super-secret-value",
        });

        var failures = result.Failures?.ToList() ?? [];
        Assert.NotEmpty(failures);
        Assert.All(failures, failure => Assert.DoesNotContain("super-secret-value", failure));
    }
}
