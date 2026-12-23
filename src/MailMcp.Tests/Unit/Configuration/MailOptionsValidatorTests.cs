using Microsoft.Extensions.Options;
using MailMcp.Email;
using MailMcp.Email.Configuration;

namespace MailMcp.Tests.Unit.Configuration;

public class MailOptionsValidatorTests
{
    [Fact]
    public void Resolve_WithOnlyRequiredValues_AppliesDefaults()
    {
        var settings = MailOptionsValidator.Resolve(ValidOptions());

        Assert.Equal(262144, settings.MaxBodyBytes);
        Assert.Equal(10485760, settings.MaxAttachmentBytes);
        Assert.Equal(100, settings.MaxPageSize);
    }

    [Fact]
    public void Validate_WithOnlyRequiredValues_Succeeds()
    {
        var result = Validate(ValidOptions());

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("4194305")]
    public void Validate_InvalidMaxBodyBytes_Fails(string value)
    {
        var result = Validate(o => o.MaxBodyBytes = value);

        Assert.True(result.Failed);
        Assert.Contains(Failures(result), f => f.Contains("MAILMCP_MAX_BODY_BYTES"));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("4194304")]
    public void Validate_BoundaryMaxBodyBytes_Succeeds(string value)
    {
        var result = Validate(o => o.MaxBodyBytes = value);

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("52428801")]
    public void Validate_InvalidMaxAttachmentBytes_Fails(string value)
    {
        var result = Validate(o => o.MaxAttachmentBytes = value);

        Assert.True(result.Failed);
        Assert.Contains(Failures(result), f => f.Contains("MAILMCP_MAX_ATTACHMENT_BYTES"));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("52428800")]
    public void Validate_BoundaryMaxAttachmentBytes_Succeeds(string value)
    {
        var result = Validate(o => o.MaxAttachmentBytes = value);

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("501")]
    public void Validate_InvalidMaxPageSize_Fails(string value)
    {
        var result = Validate(o => o.MaxPageSize = value);

        Assert.True(result.Failed);
        Assert.Contains(Failures(result), f => f.Contains("MAILMCP_MAX_PAGE_SIZE"));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("500")]
    public void Validate_BoundaryMaxPageSize_Succeeds(string value)
    {
        var result = Validate(o => o.MaxPageSize = value);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Resolve_WithOnlyRequiredValues_AppliesTimeoutDefaults()
    {
        var settings = MailOptionsValidator.Resolve(ValidOptions());

        Assert.Equal(15, settings.ConnectTimeout);
        Assert.Equal(60, settings.OperationTimeout);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("121")]
    public void Validate_InvalidConnectTimeout_Fails(string value)
    {
        var result = Validate(o => o.ImapConnectTimeoutSeconds = value);

        Assert.True(result.Failed);
        Assert.Contains(Failures(result), f => f.Contains("MAILMCP_IMAP_CONNECT_TIMEOUT_SECONDS"));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("120")]
    public void Validate_BoundaryConnectTimeout_Succeeds(string value)
    {
        var result = Validate(o => o.ImapConnectTimeoutSeconds = value);

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("601")]
    public void Validate_InvalidOperationTimeout_Fails(string value)
    {
        var result = Validate(o => o.ImapOperationTimeoutSeconds = value);

        Assert.True(result.Failed);
        Assert.Contains(Failures(result), f => f.Contains("MAILMCP_IMAP_OPERATION_TIMEOUT_SECONDS"));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("600")]
    public void Validate_BoundaryOperationTimeout_Succeeds(string value)
    {
        var result = Validate(o => o.ImapOperationTimeoutSeconds = value);

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void Validate_SeveralInvalidVariables_ReportsOneFailurePerVariable()
    {
        var result = Validate(o =>
        {
            o.MaxBodyBytes = "0";
            o.MaxPageSize = "0";
        });

        var failures = Failures(result);
        Assert.Equal(2, failures.Count);
        Assert.Contains(failures, f => f.Contains("MAILMCP_MAX_BODY_BYTES"));
        Assert.Contains(failures, f => f.Contains("MAILMCP_MAX_PAGE_SIZE"));
    }

    [Theory]
    [InlineData("not an address")]
    [InlineData("999.1.1.1")]
    public void Validate_InvalidOAuthListenAddress_Fails(string address)
    {
        var result = Validate(o => o.OAuthListenAddress = address);

        Assert.True(result.Failed);
        Assert.Contains(Failures(result), f => f.Contains("MAILMCP_OAUTH_LISTEN_ADDRESS"));
    }

    [Fact]
    public void Resolve_DefaultsOAuthListenAddressToLoopback()
    {
        Assert.Equal("127.0.0.1", MailOptionsValidator.Resolve(ValidOptions()).OAuthListenAddress);
    }

    private static ValidateOptionsResult Validate(Action<MailOptions> configure)
    {
        var options = ValidOptions();
        configure(options);
        return new MailOptionsValidator().Validate(null, options);
    }

    private static ValidateOptionsResult Validate(MailOptions options) =>
        new MailOptionsValidator().Validate(null, options);

    private static MailOptions ValidOptions() => new();

    private static IReadOnlyList<string> Failures(ValidateOptionsResult result) =>
        result.Failures?.ToList() ?? [];
}
