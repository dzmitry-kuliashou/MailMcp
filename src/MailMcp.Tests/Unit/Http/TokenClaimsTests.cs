using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using MailMcp.Email.Errors;
using MailMcp.Email.Providers;
using MailMcp.Http;
using MailMcp.Http.Tokens;

namespace MailMcp.Tests.Unit.Http;

public class TokenClaimsTests
{
    [Fact]
    public void ATokenOfThisProviderGivesTheMailboxIdentity()
    {
        using var services = Services("fake");

        var identity = TokenClaims.ReadIdentity(services);

        Assert.Equal("user@example.test", identity.Username);
        Assert.Equal("access-token", identity.AccessToken);
    }

    [Theory]
    [InlineData("seznam")]
    [InlineData(null)]
    public void ATokenWithoutThisProviderIsRejected(string? provider)
    {
        using var services = Services(provider);

        var exception = Assert.Throws<MailAccessException>(() => TokenClaims.ReadIdentity(services));

        Assert.Equal(MailAccessErrorKind.AuthenticationFailed, exception.Kind);
    }

    private static ServiceProvider Services(string? provider)
    {
        List<Claim> claims =
        [
            new(TokenClaims.Username, "user@example.test"),
            new(TokenClaims.AccessToken, "access-token"),
        ];
        if (provider is not null)
        {
            claims.Add(new(TokenClaims.Provider, provider));
        }

        var context = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(claims, "test")) };
        return new ServiceCollection()
            .AddSingleton<IHttpContextAccessor>(new HttpContextAccessor { HttpContext = context })
            .AddSingleton<IMailProvider, FakeMailProvider>()
            .BuildServiceProvider();
    }
}
