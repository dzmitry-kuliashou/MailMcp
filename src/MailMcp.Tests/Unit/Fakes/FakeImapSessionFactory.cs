using System.Collections.Concurrent;
using System.Globalization;
using MailMcp.Email.Abstractions;
using MailMcp.Email.Folders;
using MailMcp.Email.Messages;
using MailMcp.Email.Search;

namespace MailMcp.Tests.Unit.Fakes;

internal sealed class FakeImapSessionFactory : IImapSessionFactory
{
    private int _inFlightOpens;
    private int _maxInFlightOpens;

    public ConcurrentQueue<FakeImapSession> Sessions { get; } = new();

    public ConcurrentQueue<Exception> ConnectFailures { get; } = new();

    public ConcurrentQueue<Exception> AuthenticateFailures { get; } = new();

    public ConcurrentQueue<Exception> OpenFolderFailures { get; } = new();

    public ConcurrentQueue<Exception> ListFoldersFailures { get; } = new();

    public ConcurrentQueue<Exception> SearchFailures { get; } = new();

    public IReadOnlyList<string> FolderFullNames { get; set; } = ["INBOX", "Archive", "Archive/2024"];

    public ConcurrentQueue<Exception> FetchMessageFailures { get; } = new();

    public ConcurrentQueue<Exception> FetchAttachmentFailures { get; } = new();

    public IDictionary<(uint Uid, string PartSpecifier), MailAttachmentContent> Attachments { get; } =
        new Dictionary<(uint Uid, string PartSpecifier), MailAttachmentContent>();

    public IReadOnlyList<MailMessageSummary> SearchMessages { get; set; } = [];

    public IDictionary<uint, MailMessageContent> Messages { get; } = new Dictionary<uint, MailMessageContent>();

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

    public ConcurrentQueue<bool> ListFoldersRequests { get; } = new();

    public ConcurrentQueue<FakeSearchRequest> SearchRequests { get; } = new();

    public ConcurrentQueue<FakeFetchMessageRequest> FetchMessageRequests { get; } = new();

    public ConcurrentQueue<FakeFetchAttachmentRequest> FetchAttachmentRequests { get; } = new();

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

    public Task<IReadOnlyList<MailFolder>> ListFoldersAsync(bool includeSubfolders, CancellationToken cancellationToken)
    {
        ListFoldersRequests.Enqueue(includeSubfolders);
        if (factory.ListFoldersFailures.TryDequeue(out var failure))
        {
            throw failure;
        }

        IReadOnlyList<MailFolder> folders = factory.FolderFullNames
            .Where(fullName => includeSubfolders || !fullName.Contains('/'))
            .Select(fullName => new MailFolder(fullName[(fullName.LastIndexOf('/') + 1)..], fullName))
            .ToList();
        return Task.FromResult(folders);
    }

    public async Task<MailSearchPage> SearchMessagesAsync(string folderName, MailSearchCriteria criteria, int offset, int limit, CancellationToken cancellationToken)
    {
        await OpenFolderReadOnlyAsync(folderName, cancellationToken);
        SearchRequests.Enqueue(new FakeSearchRequest(folderName, criteria, offset, limit));
        if (factory.SearchFailures.TryDequeue(out var failure))
        {
            throw failure;
        }

        var byUid = factory.SearchMessages.ToDictionary(message => uint.Parse(message.Id, CultureInfo.InvariantCulture));
        var (total, pageUids) = SearchPaging.Page(byUid.Keys, offset, limit);
        return new MailSearchPage(total, pageUids.Select(uid => byUid[uid]).ToList());
    }

    public async Task<MailMessageContent?> FetchMessageAsync(string folderName, uint uid, int maxBodyBytes, CancellationToken cancellationToken)
    {
        await OpenFolderReadOnlyAsync(folderName, cancellationToken);
        FetchMessageRequests.Enqueue(new FakeFetchMessageRequest(folderName, uid, maxBodyBytes));
        if (factory.FetchMessageFailures.TryDequeue(out var failure))
        {
            throw failure;
        }

        return factory.Messages.TryGetValue(uid, out var message) ? message : null;
    }

    public async Task<MailAttachmentContent?> FetchAttachmentAsync(string folderName, uint uid, string partSpecifier, int maxBytes, CancellationToken cancellationToken)
    {
        await OpenFolderReadOnlyAsync(folderName, cancellationToken);
        FetchAttachmentRequests.Enqueue(new FakeFetchAttachmentRequest(folderName, uid, partSpecifier, maxBytes));
        if (factory.FetchAttachmentFailures.TryDequeue(out var failure))
        {
            throw failure;
        }

        return factory.Attachments.TryGetValue((uid, partSpecifier), out var attachment) ? attachment : null;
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

internal sealed record FakeSearchRequest(string Folder, MailSearchCriteria Criteria, int Offset, int Limit);

internal sealed record FakeFetchMessageRequest(string Folder, uint Uid, int MaxBodyBytes);

internal sealed record FakeFetchAttachmentRequest(string Folder, uint Uid, string PartSpecifier, int MaxBytes);

internal sealed record FakeImapFolder(string FullName, int MessageCount, uint UidValidity) : IImapFolder;
