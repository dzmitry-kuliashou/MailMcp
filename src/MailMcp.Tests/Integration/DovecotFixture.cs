using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using MailKit.Net.Imap;
using MailKit.Security;
using Microsoft.Extensions.DependencyInjection;
using MailMcp.Email.Configuration;
using MailMcp.Email.DependencyInjection;
using MailMcp.Email.Imap;
using MailMcp.Email.Providers;

namespace MailMcp.Tests.Integration;

/// <summary>A local Dovecot server that accepts any user name with one password. No mail provider is contacted.</summary>
public sealed class DovecotFixture : IAsyncLifetime
{
    public const string Password = "integration-test-password";

    private const string Image = "dovecot/dovecot:2.4.5";
    // The target of /etc/dovecot/ssl/tls.crt. A file copy returns that link itself, not the certificate.
    private const string CertificatePath = "/etc/ssl/certs/ssl-cert-snakeoil.pem";
    private const string Host = "127.0.0.1";
    private const int ImapsPort = 31993;
    private static readonly TimeSpan StartTimeout = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan ReadyTimeout = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan RetryDelay = TimeSpan.FromMilliseconds(500);

    private readonly IContainer _container = new ContainerBuilder(Image)
        .WithEnvironment("USER_PASSWORD", Password)
        .WithPortBinding(ImapsPort, assignRandomHostPort: true)
        .WithCreateParameterModifier(parameters =>
        {
            var portBindings = parameters.HostConfig?.PortBindings
                ?? throw new InvalidOperationException("The container was created without port bindings.");
            foreach (var binding in portBindings.Values.SelectMany(bindings => bindings))
            {
                binding.HostIP = Host;
            }
        })
        .Build();

    private readonly Dictionary<string, Task<SeededMailbox>> _seeded = [];
    private string _certificateHash = string.Empty;

    internal ImapEndpoint Endpoint => new(Host, _container.GetMappedPublicPort(ImapsPort));

    public async Task InitializeAsync()
    {
        using var timeout = new CancellationTokenSource(StartTimeout);
        await _container.StartAsync(timeout.Token);

        // A file copy, because the image has no shell tools to print the file with.
        var certificate = await _container.ReadFileAsync(CertificatePath, timeout.Token);
        using var parsed = X509Certificate2.CreateFromPem(Encoding.ASCII.GetString(certificate));
        _certificateHash = parsed.GetCertHashString(HashAlgorithmName.SHA256);

        await WaitUntilReadyAsync();
    }

    public async Task DisposeAsync() => await _container.DisposeAsync();

    /// <summary>A connected and signed-in client of its own, for preparing a mailbox.</summary>
    internal async Task<ImapClient> ConnectAsync(string userName, CancellationToken cancellationToken)
    {
        var client = new PinnedImapClientFactory(_certificateHash).Create();
        try
        {
            await client.ConnectAsync(Endpoint.Host, Endpoint.Port, SecureSocketOptions.SslOnConnect, cancellationToken);
            await client.AuthenticateAsync(userName, Password, cancellationToken);
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Seeds the mailbox of this user on first use. A test class has a user name of its own, and the tests of one
    /// collection do not run in parallel.
    /// </summary>
    internal Task<SeededMailbox> SeedAsync(string userName)
    {
        if (!_seeded.TryGetValue(userName, out var mailbox))
        {
            mailbox = SeedNewAsync(userName);
            _seeded.Add(userName, mailbox);
        }

        return mailbox;
    }

    /// <summary>The production mail services, pointed at this server. Dispose asynchronously.</summary>
    internal ServiceProvider BuildServices(
        string userName,
        string password = Password,
        MailOptions? options = null,
        bool pinCertificate = true)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(MailOptionsValidator.Resolve(options ?? new MailOptions()));
        services.AddSingleton<IMailProvider>(new LocalMailProvider(Endpoint));
        services.AddMailImap();

        // Registered after AddMailImap so that these win.
        services.AddSingleton<IImapAuthenticator>(new PasswordImapAuthenticator(userName, password));
        if (pinCertificate)
        {
            services.AddSingleton<IImapClientFactory>(new PinnedImapClientFactory(_certificateHash));
        }

        return services.BuildServiceProvider();
    }

    private async Task<SeededMailbox> SeedNewAsync(string userName)
    {
        using var timeout = new CancellationTokenSource(ReadyTimeout);
        using var client = await ConnectAsync(userName, timeout.Token);
        var mailbox = await MailboxSeeder.SeedAsync(client, timeout.Token);
        await client.DisconnectAsync(quit: true, timeout.Token);
        return mailbox;
    }

    private async Task WaitUntilReadyAsync()
    {
        using var timeout = new CancellationTokenSource(ReadyTimeout);
        while (true)
        {
            try
            {
                using var client = await ConnectAsync("readiness", timeout.Token);
                await client.DisconnectAsync(quit: true, timeout.Token);
                return;
            }
            catch (Exception exception) when (!timeout.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(RetryDelay, timeout.Token);
                }
                catch (OperationCanceledException)
                {
                    throw new TimeoutException($"Dovecot was not ready within {ReadyTimeout}.", exception);
                }
            }
        }
    }

    private sealed class PinnedImapClientFactory(string certificateHash) : IImapClientFactory
    {
        public ImapClient Create() => new()
        {
            ServerCertificateValidationCallback = (_, certificate, _, _) =>
                certificate?.GetCertHashString(HashAlgorithmName.SHA256) == certificateHash,
        };
    }

    private sealed class PasswordImapAuthenticator(string userName, string password) : IImapAuthenticator
    {
        public Task AuthenticateAsync(ImapClient client, CancellationToken cancellationToken) =>
            client.AuthenticateAsync(userName, password, cancellationToken);
    }

    private sealed class LocalMailProvider(ImapEndpoint endpoint) : IMailProvider
    {
        private readonly FakeMailProvider _fake = new();

        public string Name => _fake.Name;

        public string DisplayName => _fake.DisplayName;

        public ImapEndpoint ImapEndpoint => endpoint;

        public OAuthDescriptor OAuth => _fake.OAuth;

        public Task<string> GetUsernameAsync(string accessToken, CancellationToken cancellationToken) =>
            _fake.GetUsernameAsync(accessToken, cancellationToken);
    }
}

[CollectionDefinition(Name)]
public sealed class DovecotCollection : ICollectionFixture<DovecotFixture>
{
    public const string Name = "Dovecot";
}
