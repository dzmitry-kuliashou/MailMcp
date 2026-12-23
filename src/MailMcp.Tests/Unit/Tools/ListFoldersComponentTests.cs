using System.IO.Pipelines;
using MailMcp.Email.Abstractions;
using MailMcp.Email.Errors;
using MailMcp.Email.Folders;
using MailMcp.Tools;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace MailMcp.Tests.Unit.Tools;

public class ListFoldersComponentTests
{
    [Fact]
    public async Task ListFolders_OverMcp_ReturnsToolEntryJsonAndErrorResult()
    {
        var factory = new FakeImapSessionFactory { FolderFullNames = ["INBOX", "Archive", "Archive/2024"] };
        var clientToServer = new Pipe();
        var serverToClient = new Pipe();

        var services = new ServiceCollection();
        services.AddSingleton<IImapConnection>(sp => new FakeConnection(factory));
        services.AddSingleton<IMailFolderService, MailFolderService>();
        services
            .AddMcpServer()
            .WithStreamServerTransport(clientToServer.Reader.AsStream(), serverToClient.Writer.AsStream())
            .WithTools<ListFoldersTool>();
        await using var provider = services.BuildServiceProvider();
        var server = provider.GetRequiredService<ModelContextProtocol.Server.McpServer>();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var serverRun = server.RunAsync(cts.Token);

        await using var client = await McpClient.CreateAsync(
            new StreamClientTransport(clientToServer.Writer.AsStream(), serverToClient.Reader.AsStream()),
            cancellationToken: cts.Token);

        var tools = await client.ListToolsAsync(cancellationToken: cts.Token);
        Assert.Equal("list_folders", Assert.Single(tools).Name);

        var ok = await client.CallToolAsync(
            "list_folders",
            new Dictionary<string, object?> { ["include_subfolders"] = false },
            cancellationToken: cts.Token);
        Assert.NotEqual(true, ok.IsError);
        var text = Assert.IsType<TextContentBlock>(Assert.Single(ok.Content)).Text;
        Assert.Equal(
            """{"folders":[{"name":"INBOX","full_name":"INBOX"},{"name":"Archive","full_name":"Archive"}]}""",
            text);

        factory.ListFoldersFailures.Enqueue(new MailAccessException(MailAccessErrorKind.Timeout));
        var failed = await client.CallToolAsync("list_folders", cancellationToken: cts.Token);
        Assert.True(failed.IsError);
        Assert.Contains("The IMAP operation timed out.", Assert.IsType<TextContentBlock>(Assert.Single(failed.Content)).Text);

        await cts.CancelAsync();
        await Task.WhenAny(serverRun, Task.Delay(TimeSpan.FromSeconds(5)));
    }

    private sealed class FakeConnection(FakeImapSessionFactory factory) : IImapConnection
    {
        public Task ResetAsync() => Task.CompletedTask;

        public async Task<T> RunAsync<T>(Func<IImapSession, CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
        {
            await using var session = factory.CreateSession();
            return await operation(session, cancellationToken);
        }
    }
}
