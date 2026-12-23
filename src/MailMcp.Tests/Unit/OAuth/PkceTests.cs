using MailMcp.Email.OAuth;

namespace MailMcp.Tests.Unit.OAuth;

public class PkceTests
{
    [Fact]
    public void FromVerifier_MatchesRfc7636TestVector()
    {
        var pkce = Pkce.FromVerifier("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk");

        Assert.Equal("E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM", pkce.Challenge);
    }

    [Fact]
    public void Create_ProducesUrlSafeVerifierOfExpectedLength()
    {
        var pkce = Pkce.Create();

        Assert.Equal(43, pkce.Verifier.Length);
        Assert.Matches("^[A-Za-z0-9_-]+$", pkce.Verifier);
        Assert.Equal(Pkce.FromVerifier(pkce.Verifier).Challenge, pkce.Challenge);
    }

    [Fact]
    public void Create_ProducesDifferentVerifiers()
    {
        Assert.NotEqual(Pkce.Create().Verifier, Pkce.Create().Verifier);
    }
}
