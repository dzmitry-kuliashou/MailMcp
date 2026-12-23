using MailMcp.Email.OAuth;

namespace MailMcp.Tests.Unit.OAuth;

public class AuthorizationCallbackTests
{
    [Fact]
    public void Parse_WithMatchingState_ReturnsCode()
    {
        var callback = AuthorizationCallback.Parse("?code=abc123&state=expected", "expected");

        Assert.Equal("abc123", callback.Code);
        Assert.Null(callback.Error);
    }

    [Fact]
    public void Parse_WithWrongState_Fails()
    {
        var callback = AuthorizationCallback.Parse("code=abc123&state=other", "expected");

        Assert.Null(callback.Code);
        Assert.NotNull(callback.Error);
    }

    [Fact]
    public void Parse_WithoutState_Fails()
    {
        var callback = AuthorizationCallback.Parse("code=abc123", "expected");

        Assert.Null(callback.Code);
        Assert.NotNull(callback.Error);
    }

    [Fact]
    public void Parse_WhenProviderReportsError_Fails()
    {
        var callback = AuthorizationCallback.Parse("error=access_denied&state=expected", "expected");

        Assert.Null(callback.Code);
        Assert.Contains("refused", callback.Error);
    }

    [Fact]
    public void Parse_WithoutCode_Fails()
    {
        var callback = AuthorizationCallback.Parse("state=expected", "expected");

        Assert.Null(callback.Code);
        Assert.NotNull(callback.Error);
    }

    [Fact]
    public void Parse_DecodesPercentEncodedCode()
    {
        var callback = AuthorizationCallback.Parse("code=a%2Bb%3Dc&state=expected", "expected");

        Assert.Equal("a+b=c", callback.Code);
    }
}
