using System.Net;

namespace MailMcp.Tests.Unit.Http;

public class ProviderSignInTests
{
    [Fact]
    public async Task ACallbackWithoutTheMatchingCookieOrStateIssuesNothing()
    {
        await using var server = await SignInServer.StartAsync();
        var (state, cookie) = await server.StartSignInAsync();
        const string Callback = "/oauth/fake/callback/?code=provider-code&state=";

        await AssertRejectedAsync(server, Callback + state, cookie: null);
        await AssertRejectedAsync(server, Callback + state, $"{SignInServer.Cookie}=another-browser");
        await AssertRejectedAsync(server, Callback + "another-state", cookie);
        Assert.Empty(server.Provider.Calls);

        // The same sign-in still completes, so the rejections above were due to what each request lacked.
        var accepted = await server.SendAsync(HttpMethod.Get, Callback + state, cookie);
        Assert.Equal(HttpStatusCode.Redirect, accepted.StatusCode);
        Assert.StartsWith("/authorize?", accepted.Headers.Location!.OriginalString);
        Assert.Single(server.Provider.Calls);

        // And only the browser that signed in gets the code.
        var other = await server.SendAsync(HttpMethod.Get, accepted.Headers.Location.OriginalString, cookie: null);
        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
        Assert.Null(other.Headers.Location);

        var own = await server.SendAsync(HttpMethod.Get, accepted.Headers.Location.OriginalString, cookie);
        Assert.Equal(HttpStatusCode.Redirect, own.StatusCode);
        Assert.StartsWith("http://localhost:8765/callback?code=", own.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task AProviderThatTimesOutDuringSignInIsReportedAsAFailedSignIn()
    {
        await using var server = await SignInServer.StartAsync();
        var (state, cookie) = await server.StartSignInAsync();
        server.Provider.Respond = _ => throw new TaskCanceledException();

        var response = await server.SendAsync(
            HttpMethod.Get, "/oauth/fake/callback/?code=provider-code&state=" + state, cookie);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.StartsWith("Sign-in with Fake failed.", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("seznam")]
    [InlineData("gmail")]
    public async Task BothCookiesAreNamedAfterTheProvider(string providerName)
    {
        await using var server = await SignInServer.StartAsync(providerName);

        var consent = await server.SendAsync(HttpMethod.Get, SignInServer.AuthorizePath(), cookie: null);
        var (_, signInCookie) = await server.StartSignInAsync();

        var antiforgeryCookie = Assert.Single(consent.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith($"mailmcp-antiforgery-{providerName}=", antiforgeryCookie);
        Assert.StartsWith($"mailmcp-signin-{providerName}=", signInCookie);
    }

    private static async Task AssertRejectedAsync(SignInServer server, string path, string? cookie)
    {
        var response = await server.SendAsync(HttpMethod.Get, path, cookie);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(response.Headers.Location);
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }
}
