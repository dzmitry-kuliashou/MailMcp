using System.Net;
using System.Net.Sockets;
using System.Text;

namespace MailMcp.Email.OAuth;

public sealed class LoopbackLoginListener(string listenAddress)
{
    public async Task<string> WaitForRedirectAsync(Uri redirectUri, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var listener = new TcpListener(IPAddress.Parse(listenAddress), redirectUri.Port);
        listener.Start();
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(timeout);

            using var client = await AcceptAsync(listener, deadline.Token, cancellationToken);
            using var stream = client.GetStream();
            using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);

            var requestLine = await reader.ReadLineAsync(deadline.Token) ?? string.Empty;
            while (await reader.ReadLineAsync(deadline.Token) is { Length: > 0 })
            {
            }

            await WriteResponseAsync(stream, deadline.Token);

            return QueryOf(requestLine);
        }
        finally
        {
            listener.Stop();
        }
    }

    private static async Task<TcpClient> AcceptAsync(TcpListener listener, CancellationToken deadlineToken, CancellationToken callerToken)
    {
        try
        {
            return await listener.AcceptTcpClientAsync(deadlineToken);
        }
        catch (OperationCanceledException) when (!callerToken.IsCancellationRequested)
        {
            throw new TimeoutException("Sign-in timed out.");
        }
    }

    private static async Task WriteResponseAsync(Stream stream, CancellationToken cancellationToken)
    {
        const string body = "<!doctype html><html><body><p>Sign-in finished. You can close this tab.</p></body></html>";
        var response = "HTTP/1.1 200 OK\r\n"
            + "Content-Type: text/html; charset=utf-8\r\n"
            + $"Content-Length: {Encoding.UTF8.GetByteCount(body)}\r\n"
            + "Connection: close\r\n\r\n"
            + body;
        await stream.WriteAsync(Encoding.UTF8.GetBytes(response), cancellationToken);
    }

    private static string QueryOf(string requestLine)
    {
        var target = requestLine.Split(' ', StringSplitOptions.RemoveEmptyEntries).ElementAtOrDefault(1) ?? string.Empty;
        var separator = target.IndexOf('?');
        return separator < 0 ? string.Empty : target[(separator + 1)..];
    }
}
