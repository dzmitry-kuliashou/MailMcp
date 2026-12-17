using Microsoft.Extensions.Options;
using SeznamMailMcp.Email;

namespace SeznamMailMcp.Tests;

public class SeznamMailOptionsValidatorTests
{
    private const string Username = "user@seznam.cz";
    private const string Password = "app-password-7731";

    [Fact]
    public void Resolve_WithOnlyRequiredValues_AppliesDefaults()
    {
        var settings = SeznamMailOptionsValidator.Resolve(ValidOptions());

        Assert.Equal("imap.seznam.cz", settings.Host);
        Assert.Equal(993, settings.Port);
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

    [Fact]
    public void Validate_WhenUsernameAndPasswordMissing_ReportsBothInOneResult()
    {
        var result = Validate(o =>
        {
            o.ImapUsername = null;
            o.ImapPassword = null;
        });

        var failures = Failures(result);
        Assert.Equal(2, failures.Count);
        Assert.Contains(failures, f => f.Contains("SEZNAM_IMAP_USERNAME"));
        Assert.Contains(failures, f => f.Contains("SEZNAM_IMAP_PASSWORD"));
    }

    [Fact]
    public void Validate_WhenUsernameIsWhitespace_Fails()
    {
        var result = Validate(o => o.ImapUsername = "   ");

        Assert.True(result.Failed);
        Assert.Contains(Failures(result), f => f.Contains("SEZNAM_IMAP_USERNAME"));
    }

    [Fact]
    public void Validate_PasswordWithSurroundingSpaces_IsAcceptedAndKeptAsIs()
    {
        var options = ValidOptions();
        options.ImapPassword = "  spaced  ";

        var result = new SeznamMailOptionsValidator().Validate(null, options);

        Assert.True(result.Succeeded);
        Assert.Equal("  spaced  ", SeznamMailOptionsValidator.Resolve(options).Password);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("bad host!")]
    public void Validate_InvalidHost_Fails(string host)
    {
        var result = Validate(o => o.ImapHost = host);

        Assert.True(result.Failed);
        Assert.Contains(Failures(result), f => f.Contains("SEZNAM_IMAP_HOST"));
    }

    [Theory]
    [InlineData("localhost")]
    [InlineData("127.0.0.1")]
    [InlineData("imap.seznam.cz")]
    public void Validate_ValidHost_Succeeds(string host)
    {
        var result = Validate(o => o.ImapHost = host);

        Assert.True(result.Succeeded);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("0")]
    [InlineData("65536")]
    public void Validate_InvalidPort_Fails(string port)
    {
        var result = Validate(o => o.ImapPort = port);

        Assert.True(result.Failed);
        Assert.Contains(Failures(result), f => f.Contains("SEZNAM_IMAP_PORT"));
    }

    [Theory]
    [InlineData("1")]
    [InlineData("65535")]
    public void Validate_BoundaryPort_Succeeds(string port)
    {
        var result = Validate(o => o.ImapPort = port);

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
        Assert.Contains(Failures(result), f => f.Contains("SEZNAM_MAX_BODY_BYTES"));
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
        Assert.Contains(Failures(result), f => f.Contains("SEZNAM_MAX_ATTACHMENT_BYTES"));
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
        Assert.Contains(Failures(result), f => f.Contains("SEZNAM_MAX_PAGE_SIZE"));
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
        var settings = SeznamMailOptionsValidator.Resolve(ValidOptions());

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
        Assert.Contains(Failures(result), f => f.Contains("SEZNAM_IMAP_CONNECT_TIMEOUT_SECONDS"));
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
        Assert.Contains(Failures(result), f => f.Contains("SEZNAM_IMAP_OPERATION_TIMEOUT_SECONDS"));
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
            o.ImapHost = "bad host!";
            o.ImapPort = "abc";
            o.MaxPageSize = "0";
        });

        var failures = Failures(result);
        Assert.Equal(3, failures.Count);
        Assert.Contains(failures, f => f.Contains("SEZNAM_IMAP_HOST"));
        Assert.Contains(failures, f => f.Contains("SEZNAM_IMAP_PORT"));
        Assert.Contains(failures, f => f.Contains("SEZNAM_MAX_PAGE_SIZE"));
    }

    [Fact]
    public void Validate_WhenAnotherVariableIsInvalid_NoFailureContainsPasswordOrUsername()
    {
        var result = Validate(o => o.ImapPort = "abc");

        var failures = Failures(result);
        Assert.NotEmpty(failures);
        Assert.All(failures, f =>
        {
            Assert.DoesNotContain(Password, f);
            Assert.DoesNotContain(Username, f);
        });
    }

    private static ValidateOptionsResult Validate(Action<SeznamMailOptions> configure)
    {
        var options = ValidOptions();
        configure(options);
        return new SeznamMailOptionsValidator().Validate(null, options);
    }

    private static ValidateOptionsResult Validate(SeznamMailOptions options) =>
        new SeznamMailOptionsValidator().Validate(null, options);

    private static SeznamMailOptions ValidOptions() => new()
    {
        ImapUsername = Username,
        ImapPassword = Password,
    };

    private static IReadOnlyList<string> Failures(ValidateOptionsResult result) =>
        result.Failures?.ToList() ?? [];
}
