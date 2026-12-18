using System.Collections.Concurrent;
using MailMcp.Email;
using MailMcp.Email.Abstractions;

namespace MailMcp.Tests;

internal sealed class FakeImapSessionFactory : IImapSessionFactory
{
    private int _inFlightOpens;
    private int _maxInFlightOpens;

    public ConcurrentQueue<FakeImapSession> Sessions { get; } = new();

    public ConcurrentQueue<Exception> ConnectFailures { get; } = new();

    public ConcurrentQueue<Exception> AuthenticateFailures { get; } = new();

    public ConcurrentQueue<Exception> OpenFolderFailures { get; } = new();

    public bool HangOnConnect { get; set; }

    public TimeSpan OpenFolderDelay { get; set; }

    public int MessageCount { get; set; } = 42;

    public uint UidValidity { get; set; } = 7;

    public int MaxInFlightOpens => Volatile.Read(ref _maxInFlightOpens);

    public IImapSession CreateSession()
    {
        var session = new FakeImapSession(this);
        Sessions.Enqueue(session);
        return session;
    }

    internal void RecordOpenStart()
    {
        var current = Interlocked.Increment(ref _inFlightOpens);
        int observed;
        do
        {
            observed = _maxInFlightOpens;
            if (current <= observed)
            {
                break;
            }
        }
        while (Interlocked.CompareExchange(ref _maxInFlightOpens, current, observed) != observed);
    }

    internal void RecordOpenEnd() => Interlocked.Decrement(ref _inFlightOpens);
}

internal sealed class FakeImapSession(FakeImapSessionFactory factory) : IImapSession
{
    private int _connectCalls;
    private int _authenticateCalls;
    private int _disconnectCalls;
    private int _disposeCalls;
    private volatile bool _connected;

    public int ConnectCalls => Volatile.Read(ref _connectCalls);

    public int AuthenticateCalls => Volatile.Read(ref _authenticateCalls);

    public int DisconnectCalls => Volatile.Read(ref _disconnectCalls);

    public int DisposeCalls => Volatile.Read(ref _disposeCalls);

    public ConcurrentQueue<string> OpenedFolders { get; } = new();

    public bool IsConnected => _connected;

    public async Task ConnectAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _connectCalls);
        if (factory.HangOnConnect)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }

        if (factory.ConnectFailures.TryDequeue(out var failure))
        {
            throw failure;
        }

        _connected = true;
    }

    public Task AuthenticateAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _authenticateCalls);
        if (factory.AuthenticateFailures.TryDequeue(out var failure))
        {
            throw failure;
        }

        return Task.CompletedTask;
    }

    public async Task<IImapFolder> OpenFolderReadOnlyAsync(string folderName, CancellationToken cancellationToken)
    {
        factory.RecordOpenStart();
        try
        {
            if (factory.OpenFolderDelay > TimeSpan.Zero)
            {
                await Task.Delay(factory.OpenFolderDelay, cancellationToken);
            }

            if (factory.OpenFolderFailures.TryDequeue(out var failure))
            {
                throw failure;
            }

            OpenedFolders.Enqueue(folderName);
            return new FakeImapFolder(folderName, factory.MessageCount, factory.UidValidity);
        }
        finally
        {
            factory.RecordOpenEnd();
        }
    }

    public Task DisconnectAsync(CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _disconnectCalls);
        _connected = false;
        return Task.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        Interlocked.Increment(ref _disposeCalls);
        _connected = false;
        return ValueTask.CompletedTask;
    }

    public void Drop() => _connected = false;
}

internal sealed record FakeImapFolder(string FullName, int MessageCount, uint UidValidity) : IImapFolder;
