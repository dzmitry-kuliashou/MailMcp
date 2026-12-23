using Microsoft.Extensions.DependencyInjection;
using MailMcp.Email.Abstractions;
using MailMcp.Email.Configuration;
using MailMcp.Email.DependencyInjection;
using MailMcp.Email.Folders;
using MailMcp.Email.Imap;
using MailMcp.Email.Providers;

namespace MailMcp.Tests.Unit.Imap;

public class PerRequestMailAccessTests
{
    [Fact]
    public async Task TwoScopesUseTheirOwnSessionAndToken()
    {
        var sessions = new FakeImapSessionFactory();
        var tokens = new List<string>();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(MailOptionsValidator.Resolve(new MailOptions()));
        services.AddSingleton<IMailProvider>(new FakeMailProvider());
        services.AddScoped<CurrentRequest>();
        services.AddMailImapPerRequest(sp => sp.GetRequiredService<CurrentRequest>().Identity!);
        await using var provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        await using (var scope = provider.CreateAsyncScope())
        {
            Assert.IsType<RequestImapAuthenticator>(scope.ServiceProvider.GetRequiredService<IImapAuthenticator>());
        }

        // The fake session does not authenticate, so the factory records which identity its scope would sign in with.
        services.AddScoped<IImapSessionFactory>(sp =>
        {
            tokens.Add(sp.GetRequiredService<MailRequestIdentity>().AccessToken);
            return sessions;
        });
        await using var faked = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        await using (var first = faked.CreateAsyncScope())
        await using (var second = faked.CreateAsyncScope())
        {
            await ListFoldersAsync(first, "first@example.test", "token-1");
            await ListFoldersAsync(second, "second@example.test", "token-2");

            Assert.Equal(["token-1", "token-2"], tokens);
            Assert.Equal(2, sessions.Sessions.Count);
        }

        Assert.All(sessions.Sessions, session => Assert.Equal(1, session.DisposeCalls));
    }

    private static Task ListFoldersAsync(AsyncServiceScope scope, string username, string accessToken)
    {
        scope.ServiceProvider.GetRequiredService<CurrentRequest>().Identity = new MailRequestIdentity(username, accessToken);
        return scope.ServiceProvider.GetRequiredService<IMailFolderService>().ListFoldersAsync(false, CancellationToken.None);
    }

    private sealed class CurrentRequest
    {
        public MailRequestIdentity? Identity { get; set; }
    }
}
