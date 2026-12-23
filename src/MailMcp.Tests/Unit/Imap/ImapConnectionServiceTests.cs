using MailMcp.Email;
using MailMcp.Email.Abstractions;
using MailMcp.Email.Errors;
using MailMcp.Email.Configuration;
using MailMcp.Email.Imap;

namespace MailMcp.Tests.Unit.Imap;

public class ImapConnectionServiceTests
{
    private const string Username = "user@seznam.cz";
    private const string Password = "app-password-7731";

    private static readonly Func<IImapSession, CancellationToken, Task<IImapFolder>> OpenInbox =
        (session, ct) => session.OpenFolderReadOnlyAsync("INBOX", ct);

    [Fact]
    public async Task RunAsync_OpenFolder_ReturnsFolderHandleWithNameCountAndUidValidity()
    {
        var factory = new FakeImapSessionFactory();
        await using var service = CreateService(factory);

        var folder = await service.RunAsync(OpenInbox, CancellationToken.None);

        Assert.Equal("INBOX", folder.FullName);
        Assert.Equal(42, folder.MessageCount);
        Assert.Equal(7u, folder.UidValidity);
        Assert.Equal("INBOX", factory.Sessions.Single().OpenedFolders.Single());
    }

    [Fact]
    public async Task RunAsync_CalledTwice_ReusesOneSession()
    {
        var factory = new FakeImapSessionFactory();
        await using var service = CreateService(factory);

        await service.RunAsync(OpenInbox, CancellationToken.None);
        await service.RunAsync(OpenInbox, CancellationToken.None);

        var session = Assert.Single(factory.Sessions);
        Assert.Equal(1, session.ConnectCalls);
        Assert.Equal(2, session.OpenedFolders.Count);
    }

    [Fact]
    public async Task RunAsync_WhenSessionReportsDisconnected_OpensNewSession()
    {
        var factory = new FakeImapSessionFactory();
        await using var service = CreateService(factory);
        await service.RunAsync(OpenInbox, CancellationToken.None);
        var stale = factory.Sessions.Single();
        stale.Drop();

        await service.RunAsync(OpenInbox, CancellationToken.None);

        Assert.Equal(2, factory.Sessions.Count);
        Assert.Equal(1, stale.DisposeCalls);
        Assert.Equal(1, factory.Sessions.Last().ConnectCalls);
    }

    [Fact]
    public async Task ResetAsync_MakesTheNextOperationOpenANewSession()
    {
        var factory = new FakeImapSessionFactory();
        await using var service = CreateService(factory);
        await service.RunAsync(OpenInbox, CancellationToken.None);
        var previous = factory.Sessions.Single();

        await service.ResetAsync();
        await service.RunAsync(OpenInbox, CancellationToken.None);

        Assert.Equal(2, factory.Sessions.Count);
        Assert.Equal(1, previous.DisposeCalls);
        Assert.Equal(1, factory.Sessions.Last().AuthenticateCalls);
    }

    [Fact]
    public async Task RunAsync_WithInvalidCredentials_ReturnsAuthenticationFailedWithoutSecrets()
    {
        var factory = new FakeImapSessionFactory();
        factory.AuthenticateFailures.Enqueue(new MailAccessException(MailAccessErrorKind.AuthenticationFailed));
        var logger = new CapturingLogger<ImapConnectionService>();
        await using var service = CreateService(factory, logger);

        var exception = await Assert.ThrowsAsync<MailAccessException>(() => service.RunAsync(OpenInbox, CancellationToken.None));

        Assert.Equal(MailAccessErrorKind.AuthenticationFailed, exception.Kind);
        Assert.Null(exception.InnerException);
        Assert.DoesNotContain(Password, exception.Message);
        Assert.DoesNotContain(Username, exception.Message);
        Assert.Equal(1, factory.Sessions.Single().DisposeCalls);
        Assert.All(logger.Messages, message =>
        {
            Assert.DoesNotContain(Password, message);
            Assert.DoesNotContain(Username, message);
        });
    }

    [Fact]
    public async Task RunAsync_WhenConnectionFails_ReturnsConnectionFailed()
    {
        var factory = new FakeImapSessionFactory();
        factory.ConnectFailures.Enqueue(new MailAccessException(MailAccessErrorKind.ConnectionFailed));
        await using var service = CreateService(factory);

        var exception = await Assert.ThrowsAsync<MailAccessException>(() => service.RunAsync(OpenInbox, CancellationToken.None));

        Assert.Equal(MailAccessErrorKind.ConnectionFailed, exception.Kind);
        Assert.Equal(1, factory.Sessions.Single().DisposeCalls);
    }

    [Fact]
    public async Task RunAsync_WhenConnectHangsPastDeadline_ReturnsTimeout()
    {
        var factory = new FakeImapSessionFactory { HangOnConnect = true };
        await using var service = CreateService(factory, operationTimeout: 1);

        var exception = await Assert.ThrowsAsync<MailAccessException>(() => service.RunAsync(OpenInbox, CancellationToken.None));

        Assert.Equal(MailAccessErrorKind.Timeout, exception.Kind);
        Assert.Equal(1, factory.Sessions.Single().DisposeCalls);
    }

    [Fact]
    public async Task RunAsync_WhenCallerCancels_PropagatesCancellation()
    {
        var factory = new FakeImapSessionFactory { HangOnConnect = true };
        await using var service = CreateService(factory);
        using var cancellation = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.RunAsync(OpenInbox, cancellation.Token));
    }

    [Fact]
    public async Task RunAsync_WhenReusedSessionFailsWithConnectionError_RetriesOnceOnNewSession()
    {
        var factory = new FakeImapSessionFactory();
        var logger = new CapturingLogger<ImapConnectionService>();
        await using var service = CreateService(factory, logger);
        await service.RunAsync(OpenInbox, CancellationToken.None);
        var stale = factory.Sessions.Single();
        var attempts = 0;
        Func<IImapSession, CancellationToken, Task<IImapFolder>> flaky = (session, ct) =>
        {
            if (Interlocked.Increment(ref attempts) == 1)
            {
                throw new MailAccessException(MailAccessErrorKind.ConnectionFailed);
            }

            return session.OpenFolderReadOnlyAsync("INBOX", ct);
        };

        var folder = await service.RunAsync(flaky, CancellationToken.None);

        Assert.Equal("INBOX", folder.FullName);
        Assert.Equal(2, attempts);
        Assert.Equal(2, factory.Sessions.Count);
        Assert.Equal(1, stale.DisposeCalls);
        Assert.Equal(1, factory.Sessions.Last().ConnectCalls);
        Assert.NotEmpty(logger.Messages);
        Assert.All(logger.Messages, message =>
        {
            Assert.DoesNotContain(Password, message);
            Assert.DoesNotContain(Username, message);
        });
    }

    [Fact]
    public async Task RunAsync_WhenFreshSessionFailsWithConnectionError_DoesNotRetry()
    {
        var factory = new FakeImapSessionFactory();
        await using var service = CreateService(factory);
        var attempts = 0;
        Func<IImapSession, CancellationToken, Task<IImapFolder>> failing = (_, _) =>
        {
            Interlocked.Increment(ref attempts);
            throw new MailAccessException(MailAccessErrorKind.ConnectionFailed);
        };

        var exception = await Assert.ThrowsAsync<MailAccessException>(() => service.RunAsync(failing, CancellationToken.None));

        Assert.Equal(MailAccessErrorKind.ConnectionFailed, exception.Kind);
        Assert.DoesNotContain(Password, exception.Message);
        Assert.DoesNotContain(Username, exception.Message);
        Assert.Equal(1, attempts);
        Assert.Single(factory.Sessions);
    }

    [Theory]
    [InlineData(MailAccessErrorKind.AuthenticationFailed)]
    [InlineData(MailAccessErrorKind.Timeout)]
    public async Task RunAsync_WhenReusedSessionFailsWithNonConnectionError_DoesNotRetry(MailAccessErrorKind kind)
    {
        var factory = new FakeImapSessionFactory();
        await using var service = CreateService(factory);
        await service.RunAsync(OpenInbox, CancellationToken.None);
        var attempts = 0;
        Func<IImapSession, CancellationToken, Task<IImapFolder>> failing = (_, _) =>
        {
            Interlocked.Increment(ref attempts);
            throw new MailAccessException(kind);
        };

        var exception = await Assert.ThrowsAsync<MailAccessException>(() => service.RunAsync(failing, CancellationToken.None));

        Assert.Equal(kind, exception.Kind);
        Assert.DoesNotContain(Password, exception.Message);
        Assert.DoesNotContain(Username, exception.Message);
        Assert.Equal(1, attempts);
        Assert.Single(factory.Sessions);
    }

    [Fact]
    public async Task RunAsync_ConcurrentCalls_AreSerialized()
    {
        var factory = new FakeImapSessionFactory { OpenFolderDelay = TimeSpan.FromMilliseconds(50) };
        await using var service = CreateService(factory);

        var folders = await Task.WhenAll(
            Enumerable.Range(0, 5).Select(_ => service.RunAsync(OpenInbox, CancellationToken.None)).ToArray());

        Assert.All(folders, folder => Assert.Equal("INBOX", folder.FullName));
        Assert.Equal(1, factory.MaxInFlightOpens);
        Assert.Single(factory.Sessions);
    }

    [Fact]
    public async Task DisposeAsync_ClosesSessionAndLaterCallsFail()
    {
        var factory = new FakeImapSessionFactory();
        var service = CreateService(factory);
        await service.RunAsync(OpenInbox, CancellationToken.None);
        var session = factory.Sessions.Single();

        await service.DisposeAsync();

        Assert.Equal(1, session.DisposeCalls);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => service.RunAsync(OpenInbox, CancellationToken.None));
    }

    [Fact]
    public async Task DisposeAsync_DuringInFlightCall_LetsCallFinishThenCloses()
    {
        var factory = new FakeImapSessionFactory { OpenFolderDelay = TimeSpan.FromMilliseconds(200) };
        var service = CreateService(factory);
        var running = service.RunAsync(OpenInbox, CancellationToken.None);
        while (factory.MaxInFlightOpens == 0 && !running.IsCompleted)
        {
            await Task.Delay(5);
        }

        var disposing = service.DisposeAsync().AsTask();

        Assert.False(disposing.IsCompleted);
        Assert.Equal(0, factory.Sessions.Single().DisposeCalls);

        var folder = await running;
        await disposing;

        Assert.Equal("INBOX", folder.FullName);
        Assert.Equal(1, factory.Sessions.Single().DisposeCalls);
    }

    private static ImapConnectionService CreateService(
        FakeImapSessionFactory factory,
        CapturingLogger<ImapConnectionService>? logger = null,
        int operationTimeout = 60) =>
        new(
            new MailSettings
            {
                OAuthListenAddress = "127.0.0.1",
                MaxBodyBytes = 262144,
                MaxAttachmentBytes = 10485760,
                MaxPageSize = 100,
                ConnectTimeout = 15,
                OperationTimeout = operationTimeout,
            },
            factory,
            new FakeMailProvider(),
            logger ?? new CapturingLogger<ImapConnectionService>());
}
