using Microsoft.Extensions.Logging;
using MailMcp.Email.Abstractions;
using MailMcp.Email.Errors;
using MailMcp.Email.Configuration;
using MailMcp.Email.Providers;

namespace MailMcp.Email.Imap;

internal sealed class ImapConnectionService(
    MailSettings settings,
    IImapSessionFactory sessionFactory,
    IMailProvider mailProvider,
    ILogger<ImapConnectionService> logger) : IImapConnection, IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IImapSession? _session;

    public async Task<T> RunAsync<T>(Func<IImapSession, CancellationToken, Task<T>> operation, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(settings.OperationTimeout));

        try
        {
            await _gate.WaitAsync(deadline.Token);
            try
            {
                return await ExecuteAsync(operation, deadline.Token);
            }
            finally
            {
                _gate.Release();
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new MailAccessException(MailAccessErrorKind.Timeout);
        }
    }

    public async Task ResetAsync()
    {
        await _gate.WaitAsync();
        try
        {
            await ResetSessionAsync();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync();
        try
        {
            await ResetSessionAsync();
        }
        finally
        {
            _gate.Release();
            _gate.Dispose();
        }
    }

    private async Task<T> ExecuteAsync<T>(Func<IImapSession, CancellationToken, Task<T>> operation, CancellationToken token)
    {
        var (session, reused) = await EnsureSessionAsync(token);
        try
        {
            return await operation(session, token);
        }
        catch (MailAccessException exception) when (reused && exception.IsConnectionLevel)
        {
            logger.LogInformation("Retrying IMAP operation on a new session for {Host}:{Port}", mailProvider.ImapEndpoint.Host, mailProvider.ImapEndpoint.Port);
            await ResetSessionAsync();
            var (retrySession, _) = await EnsureSessionAsync(token);
            return await operation(retrySession, token);
        }
    }

    private async Task<(IImapSession Session, bool Reused)> EnsureSessionAsync(CancellationToken token)
    {
        if (_session is { IsConnected: true } current)
        {
            return (current, true);
        }

        await ResetSessionAsync();
        logger.LogDebug("Opening IMAP session to {Host}:{Port}", mailProvider.ImapEndpoint.Host, mailProvider.ImapEndpoint.Port);

        var session = sessionFactory.CreateSession();
        try
        {
            await session.ConnectAsync(token);
            await session.AuthenticateAsync(token);
        }
        catch
        {
            await session.DisposeAsync();
            throw;
        }

        _session = session;
        return (session, false);
    }

    private async Task ResetSessionAsync()
    {
        if (_session is null)
        {
            return;
        }

        var previous = _session;
        _session = null;
        await previous.DisposeAsync();
    }
}
