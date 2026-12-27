using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using ModelContextProtocol.Server;
using MailMcp.Email.Providers;
using MailMcp.Tools;

namespace MailMcp.Tests.Unit.Tools;

public class MailServerInstructionsTests
{
    [Fact]
    public void AddMailServerInstructions_NamesTheRegisteredProvider()
    {
        using var services = new ServiceCollection()
            .AddSingleton<IMailProvider>(new FakeMailProvider())
            .AddMailServerInstructions()
            .BuildServiceProvider();

        var options = services.GetRequiredService<IOptions<McpServerOptions>>().Value;

        Assert.Equal("Read-only access to the user's Fake mailbox.", options.ServerInstructions);
    }
}
