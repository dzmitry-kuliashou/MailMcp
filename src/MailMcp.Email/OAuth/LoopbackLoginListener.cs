using System.Net;
using System.Net.Sockets;
using System.Text;

namespace MailMcp.Email.OAuth;

public sealed class LoopbackLoginListener(string listenAddress)
{
    public const string FailurePage = "Sign-in failed. You can close this tab.";

    /// <summary>
    /// Waits for the redirect, hands its query to <paramref name="handle"/> and answers the browser with the page
    /// text that it returns. When it throws, the browser gets <see cref="FailurePage"/>.
    /// </summary>
    /// <param name="timeout">Limits waiting for and reading the redirect, not <paramref name="handle"/>.</param>
    public async Task<TResult> WaitForRedirectAsync<TResult>(
        Uri redirectUri,
        TimeSpan timeout,
        Func<string, Task<(TResult Result, string Page)>> handle,
        CancellationToken cancellationToken)
    {
        var listener = new TcpListener(IPAddress.Parse(listenAddress), redirectUri.Port);
        listener.Start();
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(timeout);

            TcpClient? accepted = null;
            string requestLine;
            try
            {
                accepted = await listener.AcceptTcpClientAsync(deadline.Token);
                requestLine = await ReadRequestLineAsync(accepted.GetStream(), deadline.Token);
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                accepted?.Dispose();
                throw new TimeoutException("Sign-in timed out.");
            }
            catch
            {
                accepted?.Dispose();
                throw;
            }

            using var client = accepted;
            var stream = client.GetStream();

            // Only a safety net: it is replaced unless the handler throws.
            var page = FailurePage;
            try
            {
                var (result, answer) = await handle(QueryOf(requestLine));
                page = answer;
                return result;
            }
            finally
            {
                await WriteResponseAsync(stream, page, cancellationToken);
            }
        }
        finally
        {
            listener.Stop();
        }
    }

    private static async Task<string> ReadRequestLineAsync(Stream stream, CancellationToken cancellationToken)
    {
        using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);

        var requestLine = await reader.ReadLineAsync(cancellationToken) ?? string.Empty;
        while (await reader.ReadLineAsync(cancellationToken) is { Length: > 0 })
        {
        }

        return requestLine;
    }

    private static async Task WriteResponseAsync(Stream stream, string page, CancellationToken cancellationToken)
    {
        var body = $"<!doctype html><html><body><p>{WebUtility.HtmlEncode(page)}</p></body></html>";
        var response = "HTTP/1.1 200 OK\r\n"
            + "Content-Type: text/html; charset=utf-8\r\n"
            + $"Content-Length: {Encoding.UTF8.GetByteCount(body)}\r\n"
            + "Connection: close\r\n\r\n"
            + body;
        try
        {
            await stream.WriteAsync(Encoding.UTF8.GetBytes(response), cancellationToken);
        }
        catch (Exception exception) when (exception is IOException or OperationCanceledException)
        {
            // The tab was closed or the host is stopping; the outcome of the sign-in stands.
        }
    }

    private static string QueryOf(string requestLine)
    {
        var target = requestLine.Split(' ', StringSplitOptions.RemoveEmptyEntries).ElementAtOrDefault(1) ?? string.Empty;
        var separator = target.IndexOf('?');
        return separator < 0 ? string.Empty : target[(separator + 1)..];
    }
}
