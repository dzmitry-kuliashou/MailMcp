using System.IO.Pipelines;
using MailMcp.Email.Abstractions;
using MailMcp.Email.Configuration;
using MailMcp.Email.Errors;
using MailMcp.Email.Messages;
using MailMcp.Tools;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace MailMcp.Tests.Unit.Tools;

public class ReadEmailComponentTests
{
    [Fact]
    public async Task ReadEmail_OverMcp_ReturnsToolEntryJsonAndErrorResults()
    {
        var factory = new FakeImapSessionFactory();
        factory.Messages[7] = new MailMessageContent(
            "7",
            "INBOX",
            new MailAddressInfo("Alice", "alice@x.cz"),
            [new MailAddressInfo(null, "me@x.cz")],
            [new MailAddressInfo("Bob", "bob@x.cz")],
            "Novy",
            new DateTimeOffset(2024, 5, 2, 12, 30, 0, TimeSpan.FromHours(2)),
            "plain",
            "html",
            false,
            true,
            [
                new MailAttachmentInfo("attachment-2", "report.pdf", "application/pdf", 12345),
                new MailAttachmentInfo("attachment-3", null, "image/png", 10),
            ]);
        var clientToServer = new Pipe();
        var serverToClient = new Pipe();

        var settings = new MailSettings
        {
            OAuthListenAddress = "127.0.0.1",
            MaxBodyBytes = 262144,
            MaxAttachmentBytes = 10485760,
            MaxPageSize = 100,
            ConnectTimeout = 15,
            OperationTimeout = 60,
        };
        var services = new ServiceCollection();
        services.AddSingleton(settings);
        services.AddSingleton<IImapConnection>(sp => new FakeConnection(factory));
        services.AddSingleton<IMailMessageService, MailMessageService>();
        services
            .AddMcpServer()
            .WithStreamServerTransport(clientToServer.Reader.AsStream(), serverToClient.Writer.AsStream())
            .WithTools<ReadEmailTool>();
        await using var provider = services.BuildServiceProvider();
        var server = provider.GetRequiredService<ModelContextProtocol.Server.McpServer>();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var serverRun = server.RunAsync(cts.Token);

        await using var client = await McpClient.CreateAsync(
            new StreamClientTransport(clientToServer.Writer.AsStream(), serverToClient.Reader.AsStream()),
            cancellationToken: cts.Token);

        var tools = await client.ListToolsAsync(cancellationToken: cts.Token);
        var tool = Assert.Single(tools);
        Assert.Equal("read_email", tool.Name);
        Assert.Contains("never marked as read", tool.Description);
        var properties = tool.JsonSchema.GetProperty("properties").EnumerateObject().Select(property => property.Name).ToArray();
        Assert.Equal(["folder", "id"], properties);

        var ok = await client.CallToolAsync(
            "read_email",
            new Dictionary<string, object?> { ["folder"] = "INBOX", ["id"] = "7" },
            cancellationToken: cts.Token);
        Assert.NotEqual(true, ok.IsError);
        var text = Assert.IsType<TextContentBlock>(Assert.Single(ok.Content)).Text;
        Assert.Equal(
            """{"id":"7","folder":"INBOX","from":{"name":"Alice","address":"alice@x.cz"},"to":[{"name":null,"address":"me@x.cz"}],"cc":[{"name":"Bob","address":"bob@x.cz"}],"subject":"Novy","date":"2024-05-02T10:30:00Z","text_body":"plain","html_body":"html","is_read":false,"truncated":true,"attachments":[{"id":"attachment-2","filename":"report.pdf","content_type":"application/pdf","size":12345},{"id":"attachment-3","filename":null,"content_type":"image/png","size":10}]}""",
            text);

        var request = factory.Sessions.Last().FetchMessageRequests.Single();
        Assert.Equal("INBOX", request.Folder);
        Assert.Equal(7u, request.Uid);
        Assert.Equal(262144, request.MaxBodyBytes);

        var missing = await client.CallToolAsync(
            "read_email",
            new Dictionary<string, object?> { ["folder"] = "INBOX", ["id"] = "99" },
            cancellationToken: cts.Token);
        Assert.True(missing.IsError);
        Assert.Contains("Message '99' was not found in folder 'INBOX'.", Assert.IsType<TextContentBlock>(Assert.Single(missing.Content)).Text);

        var invalid = await client.CallToolAsync(
            "read_email",
            new Dictionary<string, object?> { ["folder"] = "INBOX", ["id"] = "abc" },
            cancellationToken: cts.Token);
        Assert.True(invalid.IsError);
        Assert.Contains("id must be a message id returned by search_emails.", Assert.IsType<TextContentBlock>(Assert.Single(invalid.Content)).Text);

        factory.OpenFolderFailures.Enqueue(new MailAccessException(MailAccessErrorKind.FolderNotFound, "Nope"));
        var noFolder = await client.CallToolAsync(
            "read_email",
            new Dictionary<string, object?> { ["folder"] = "Nope", ["id"] = "7" },
            cancellationToken: cts.Token);
        Assert.True(noFolder.IsError);
        Assert.Contains("Folder 'Nope' was not found.", Assert.IsType<TextContentBlock>(Assert.Single(noFolder.Content)).Text);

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
