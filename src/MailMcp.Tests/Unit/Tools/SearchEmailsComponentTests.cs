using System.IO.Pipelines;
using MailMcp.Email.Abstractions;
using MailMcp.Email.Configuration;
using MailMcp.Email.Errors;
using MailMcp.Email.Search;
using MailMcp.Tools;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

namespace MailMcp.Tests.Unit.Tools;

public class SearchEmailsComponentTests
{
    [Fact]
    public async Task SearchEmails_OverMcp_ReturnsToolEntryJsonAndErrorResults()
    {
        var factory = new FakeImapSessionFactory
        {
            SearchMessages =
            [
                new MailMessageSummary("1", "INBOX", "old@x.cz", ["me@x.cz"], "Old", new DateTimeOffset(2024, 5, 1, 8, 0, 0, TimeSpan.Zero), true, false),
                new MailMessageSummary("2", "INBOX", "new@x.cz", ["me@x.cz", "you@x.cz"], "Nové", new DateTimeOffset(2024, 5, 2, 12, 30, 0, TimeSpan.FromHours(2)), false, true),
                new MailMessageSummary("3", "INBOX", "", [], "", null, false, false),
            ],
        };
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
        services.AddSingleton<IMailSearchService, MailSearchService>();
        services
            .AddMcpServer()
            .WithStreamServerTransport(clientToServer.Reader.AsStream(), serverToClient.Writer.AsStream())
            .WithTools<SearchEmailsTool>();
        await using var provider = services.BuildServiceProvider();
        var server = provider.GetRequiredService<ModelContextProtocol.Server.McpServer>();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var serverRun = server.RunAsync(cts.Token);

        await using var client = await McpClient.CreateAsync(
            new StreamClientTransport(clientToServer.Writer.AsStream(), serverToClient.Reader.AsStream()),
            cancellationToken: cts.Token);

        var tools = await client.ListToolsAsync(cancellationToken: cts.Token);
        var tool = Assert.Single(tools);
        Assert.Equal("search_emails", tool.Name);
        Assert.Contains("newest first", tool.Description);
        Assert.Contains("exclusive", tool.JsonSchema.GetProperty("properties").GetProperty("before").GetProperty("description").GetString());
        var properties = tool.JsonSchema.GetProperty("properties").EnumerateObject().Select(property => property.Name).ToArray();
        Assert.Equal(
            ["folder", "from", "to", "subject", "text", "after", "before", "unread_only", "limit", "offset"],
            properties);

        var ok = await client.CallToolAsync(
            "search_emails",
            new Dictionary<string, object?> { ["subject"] = "Nové", ["after"] = "2024-05-01", ["limit"] = 2 },
            cancellationToken: cts.Token);
        Assert.NotEqual(true, ok.IsError);
        var text = Assert.IsType<TextContentBlock>(Assert.Single(ok.Content)).Text;
        Assert.Equal(
            """{"total":3,"messages":[{"id":"3","folder":"INBOX","from":"","to":[],"subject":"","date":null,"is_read":false,"has_attachments":false},{"id":"2","folder":"INBOX","from":"new@x.cz","to":["me@x.cz","you@x.cz"],"subject":"Nov\u00E9","date":"2024-05-02T10:30:00Z","is_read":false,"has_attachments":true}]}""",
            text);

        var request = factory.Sessions.Last().SearchRequests.Single();
        Assert.Equal("INBOX", request.Folder);
        Assert.Equal(new MailSearchCriteria(Subject: "Nové", After: new DateOnly(2024, 5, 1)), request.Criteria);
        Assert.Equal(2, request.Limit);

        factory.SearchFailures.Enqueue(new MailAccessException(MailAccessErrorKind.Timeout));
        var failed = await client.CallToolAsync("search_emails", cancellationToken: cts.Token);
        Assert.True(failed.IsError);
        Assert.Contains("The IMAP operation timed out.", Assert.IsType<TextContentBlock>(Assert.Single(failed.Content)).Text);

        var invalid = await client.CallToolAsync(
            "search_emails",
            new Dictionary<string, object?> { ["limit"] = 0 },
            cancellationToken: cts.Token);
        Assert.True(invalid.IsError);
        Assert.Contains("limit must be greater than 0.", Assert.IsType<TextContentBlock>(Assert.Single(invalid.Content)).Text);

        var badDate = await client.CallToolAsync(
            "search_emails",
            new Dictionary<string, object?> { ["before"] = "01.05.2024" },
            cancellationToken: cts.Token);
        Assert.True(badDate.IsError);
        Assert.Contains("before must be a date in the format yyyy-MM-dd.", Assert.IsType<TextContentBlock>(Assert.Single(badDate.Content)).Text);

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
