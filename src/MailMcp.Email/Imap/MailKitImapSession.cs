using MailKit;
using MailKit.Net.Imap;
using MailKit.Security;
using Microsoft.Extensions.Logging;
using MailMcp.Email.Abstractions;
using MailMcp.Email.Errors;
using MailMcp.Email.Configuration;
using MailMcp.Email.Providers;
using IImapFolder = MailMcp.Email.Abstractions.IImapFolder;
using MailFolder = MailMcp.Email.Folders.MailFolder;

namespace MailMcp.Email.Imap;

internal sealed class MailKitImapSession(MailSettings settings, IMailProvider mailProvider, IImapAuthenticator authenticator, ILogger<MailKitImapSession> logger) : IImapSession
{
    private const int DisconnectTimeoutSeconds = 5;

    private readonly ImapClient _client = new() { Timeout = settings.OperationTimeout * 1000 };

    public bool IsConnected => _client.IsConnected;

    public Task ConnectAsync(CancellationToken cancellationToken) =>
        RunAsync(
            token => _client.ConnectAsync(mailProvider.ImapEndpoint.Host, mailProvider.ImapEndpoint.Port, SecureSocketOptions.SslOnConnect, token),
            settings.ConnectTimeout,
            cancellationToken);

    public Task AuthenticateAsync(CancellationToken cancellationToken) =>
        RunAsync(
            token => authenticator.AuthenticateAsync(_client, token),
            settings.ConnectTimeout,
            cancellationToken);

    public Task<IImapFolder> OpenFolderReadOnlyAsync(string folderName, CancellationToken cancellationToken) =>
        RunValueAsync(
            async token =>
            {
                var folder = await _client.GetFolderAsync(folderName, token);
                await folder.OpenAsync(FolderAccess.ReadOnly, token);
                return (IImapFolder)new MailKitFolder(folder.FullName, folder.Count, folder.UidValidity);
            },
            settings.OperationTimeout,
            cancellationToken,
            folderName);

    public Task<IReadOnlyList<MailFolder>> ListFoldersAsync(bool includeSubfolders, CancellationToken cancellationToken) =>
        RunValueAsync(
            async token =>
            {
                var personalNamespace = _client.PersonalNamespaces.FirstOrDefault()
                    ?? throw new InvalidOperationException("The IMAP server reported no personal namespace.");

                var result = new List<MailFolder>();
                await CollectFoldersAsync(_client.GetFolder(personalNamespace), includeSubfolders, result, token);
                return (IReadOnlyList<MailFolder>)result;
            },
            settings.OperationTimeout,
            cancellationToken);

    private static async Task CollectFoldersAsync(
        MailKit.IMailFolder parent,
        bool recurse,
        List<MailFolder> result,
        CancellationToken cancellationToken)
    {
        var children = await parent.GetSubfoldersAsync(StatusItems.None, subscribedOnly: false, cancellationToken);

        foreach (var child in children)
        {
            if (child.Attributes.HasFlag(FolderAttributes.NonExistent))
            {
                continue;
            }

            result.Add(new MailFolder(child.Name, child.FullName));

            if (recurse && !child.Attributes.HasFlag(FolderAttributes.NoInferiors))
            {
                await CollectFoldersAsync(child, recurse, result, cancellationToken);
            }
        }
    }

    public Task DisconnectAsync(CancellationToken cancellationToken) =>
        RunAsync(
            token => _client.DisconnectAsync(quit: true, token),
            DisconnectTimeoutSeconds,
            cancellationToken);

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_client.IsConnected)
            {
                await DisconnectAsync(CancellationToken.None);
            }
        }
        catch (MailAccessException exception)
        {
            logger.LogDebug("IMAP disconnect during disposal failed: {Kind}", exception.Kind);
        }
        finally
        {
            _client.Dispose();
        }
    }

    private Task RunAsync(Func<CancellationToken, Task> operation, int timeoutSeconds, CancellationToken callerToken) =>
        RunValueAsync(
            async token =>
            {
                await operation(token);
                return true;
            },
            timeoutSeconds,
            callerToken);

    private async Task<T> RunValueAsync<T>(
        Func<CancellationToken, Task<T>> operation,
        int timeoutSeconds,
        CancellationToken callerToken,
        string? folderName = null)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(callerToken);
        linked.CancelAfter(TimeSpan.FromSeconds(timeoutSeconds));

        try
        {
            return await operation(linked.Token);
        }
        catch (OperationCanceledException) when (!callerToken.IsCancellationRequested)
        {
            logger.LogDebug("IMAP operation timed out: {Kind}", MailAccessErrorKind.Timeout);
            throw new MailAccessException(MailAccessErrorKind.Timeout);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            var mapped = ImapExceptionMapper.Map(exception, folderName);
            logger.LogDebug("IMAP operation failed: {Kind}, {ExceptionType}", mapped.Kind, exception.GetType().Name);
            throw mapped;
        }
    }

    private sealed record MailKitFolder(string FullName, int MessageCount, uint UidValidity) : IImapFolder;
}
