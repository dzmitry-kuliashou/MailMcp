using System.Diagnostics;
using System.Text.Json.Nodes;

namespace MailMcp.Tests.Unit.Host;

public class HostProcessTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(30);

    [Fact]
    public async Task Host_WritesOnlyProtocolToStdout_AndExitsWithZeroWhenStdinCloses()
    {
        // The host's own build output: the copy next to the tests lacks libraries that the web project's framework provides.
        var testOutput = new DirectoryInfo(AppContext.BaseDirectory);
        var configuration = testOutput.Parent!;
        var sources = configuration.Parent!.Parent!.Parent!;
        var hostDll = Path.Combine(sources.FullName, "MailMcp", "bin", configuration.Name, testOutput.Name, "MailMcp.dll");
        Assert.True(File.Exists(hostDll), $"Host assembly not found at '{hostDll}'.");

        using var process = Process.Start(new ProcessStartInfo("dotnet")
        {
            ArgumentList = { hostDll, "--provider", "seznam" },
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            Environment =
            {
                ["SEZNAM_OAUTH_CLIENT_ID"] = "dummy-client-id",
                ["SEZNAM_OAUTH_CLIENT_SECRET"] = "dummy-client-secret",
            },
        })!;

        try
        {
            var stderrTask = process.StandardError.ReadToEndAsync();

            await process.StandardInput.WriteLineAsync("""{"jsonrpc":"2.0","id":1,"method":"initialize","params":{"protocolVersion":"2025-06-18","capabilities":{},"clientInfo":{"name":"test","version":"1"}}}""");
            await process.StandardInput.WriteLineAsync("""{"jsonrpc":"2.0","method":"notifications/initialized"}""");
            await process.StandardInput.WriteLineAsync("""{"jsonrpc":"2.0","id":2,"method":"tools/list"}""");
            await process.StandardInput.FlushAsync();

            var stdoutLines = new List<string>
            {
                await ReadLineAsync(process.StandardOutput),
                await ReadLineAsync(process.StandardOutput),
            };

            process.StandardInput.Close();
            var remaining = await process.StandardOutput.ReadToEndAsync().WaitAsync(Timeout);
            stdoutLines.AddRange(remaining.Split('\n', StringSplitOptions.RemoveEmptyEntries));

            using var cts = new CancellationTokenSource(Timeout);
            await process.WaitForExitAsync(cts.Token);
            var stderr = await stderrTask.WaitAsync(Timeout);

            var messages = stdoutLines.Select(line => JsonNode.Parse(line)!.AsObject()).ToList();
            Assert.Equal(2, messages.Count);
            Assert.All(messages, message => Assert.Equal("2.0", (string?)message["jsonrpc"]));

            var initialize = messages.Single(message => (int?)message["id"] == 1);
            Assert.Equal(
                "Read-only access to the user's Seznam mailbox.",
                (string?)initialize["result"]!["instructions"]);

            var toolsList = messages.Single(message => (int?)message["id"] == 2);
            var tools = toolsList["result"]!["tools"]!.AsArray();
            string[] mailTools = ["list_folders", "search_emails", "read_email", "get_attachment"];
            Assert.Equal(
                mailTools.Append("login").Append("logout").Order(),
                tools.Select(tool => (string?)tool!["name"]).Order());
            Assert.All(mailTools, name => Assert.True(
                (bool?)tools.Single(tool => (string?)tool!["name"] == name)!["annotations"]!["readOnlyHint"]));
            var listFolders = Assert.Single(tools, tool => (string?)tool!["name"] == "list_folders")!;
            Assert.NotNull(listFolders["inputSchema"]!["properties"]!["include_subfolders"]);
            var logout = Assert.Single(tools, tool => (string?)tool!["name"] == "logout")!;
            Assert.False((bool?)logout["annotations"]!["readOnlyHint"]);
            Assert.True((bool?)logout["annotations"]!["destructiveHint"]);
            var login = Assert.Single(tools, tool => (string?)tool!["name"] == "login")!;
            Assert.False((bool?)login["annotations"]!["readOnlyHint"]);
            Assert.False((bool?)login["annotations"]!["destructiveHint"]);

            Assert.False(string.IsNullOrWhiteSpace(stderr), "Host wrote no logs to stderr.");
            Assert.Equal(0, process.ExitCode);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
    }

    private static async Task<string> ReadLineAsync(StreamReader reader)
    {
        var line = await reader.ReadLineAsync().WaitAsync(Timeout);
        return line ?? throw new InvalidOperationException("Host closed stdout before sending the expected response.");
    }
}
