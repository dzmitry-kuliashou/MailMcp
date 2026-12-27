using System.Net;
using System.Net.Sockets;
using MailMcp.Email.OAuth;

namespace MailMcp.Tests.Unit.OAuth;

public class LoopbackLoginListenerTests
{
    [Fact]
    public async Task WaitForRedirect_WhenTheRequestIsNeverSent_ThrowsTimeout()
    {
        var port = FreePort();
        var waiting = new LoopbackLoginListener("127.0.0.1").WaitForRedirectAsync<bool>(
            new Uri($"http://127.0.0.1:{port}/callback/"),
            TimeSpan.FromMilliseconds(500),
            _ => Task.FromResult((true, "done")),
            CancellationToken.None);

        using var silent = new TcpClient();
        await silent.ConnectAsync(IPAddress.Loopback, port);

        await Assert.ThrowsAsync<TimeoutException>(() => waiting.WaitAsync(TimeSpan.FromSeconds(30)));
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
