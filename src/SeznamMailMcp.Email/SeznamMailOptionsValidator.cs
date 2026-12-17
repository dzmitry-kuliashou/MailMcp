using System.Globalization;
using Microsoft.Extensions.Options;

namespace SeznamMailMcp.Email;

public sealed class SeznamMailOptionsValidator : IValidateOptions<SeznamMailOptions>
{
    private const string DefaultHost = "imap.seznam.cz";
    private const int DefaultPort = 993;
    private const int DefaultMaxBodyBytes = 262144;
    private const int DefaultMaxAttachmentBytes = 10485760;
    private const int DefaultMaxPageSize = 100;
    private const int DefaultConnectTimeoutSeconds = 15;
    private const int DefaultOperationTimeoutSeconds = 60;

    private const int PortLimit = 65535;
    private const int MaxBodyBytesLimit = 4194304;
    private const int MaxAttachmentBytesLimit = 52428800;
    private const int MaxPageSizeLimit = 500;
    private const int ConnectTimeoutLimit = 120;
    private const int OperationTimeoutLimit = 600;

    public ValidateOptionsResult Validate(string? name, SeznamMailOptions options)
    {
        var failures = new List<string>();

        if (options.ImapHost is not null && !IsValidHost(options.ImapHost.Trim()))
        {
            failures.Add("SEZNAM_IMAP_HOST must be a valid host name.");
        }

        ValidateInteger("SEZNAM_IMAP_PORT", options.ImapPort, 1, PortLimit, failures);
        ValidateRequired("SEZNAM_IMAP_USERNAME", options.ImapUsername, failures);
        ValidateRequired("SEZNAM_IMAP_PASSWORD", options.ImapPassword, failures);
        ValidateInteger("SEZNAM_MAX_BODY_BYTES", options.MaxBodyBytes, 1, MaxBodyBytesLimit, failures);
        ValidateInteger("SEZNAM_MAX_ATTACHMENT_BYTES", options.MaxAttachmentBytes, 1, MaxAttachmentBytesLimit, failures);
        ValidateInteger("SEZNAM_MAX_PAGE_SIZE", options.MaxPageSize, 1, MaxPageSizeLimit, failures);
        ValidateInteger("SEZNAM_IMAP_CONNECT_TIMEOUT_SECONDS", options.ImapConnectTimeoutSeconds, 1, ConnectTimeoutLimit, failures);
        ValidateInteger("SEZNAM_IMAP_OPERATION_TIMEOUT_SECONDS", options.ImapOperationTimeoutSeconds, 1, OperationTimeoutLimit, failures);

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    public static SeznamMailSettings Resolve(SeznamMailOptions options) => new()
    {
        Host = options.ImapHost?.Trim() ?? DefaultHost,
        Port = ParseInteger(options.ImapPort, 1, PortLimit) ?? DefaultPort,
        Username = options.ImapUsername?.Trim() ?? string.Empty,
        Password = options.ImapPassword ?? string.Empty,
        MaxBodyBytes = ParseInteger(options.MaxBodyBytes, 1, MaxBodyBytesLimit) ?? DefaultMaxBodyBytes,
        MaxAttachmentBytes = ParseInteger(options.MaxAttachmentBytes, 1, MaxAttachmentBytesLimit) ?? DefaultMaxAttachmentBytes,
        MaxPageSize = ParseInteger(options.MaxPageSize, 1, MaxPageSizeLimit) ?? DefaultMaxPageSize,
        ConnectTimeout = ParseInteger(options.ImapConnectTimeoutSeconds, 1, ConnectTimeoutLimit) ?? DefaultConnectTimeoutSeconds,
        OperationTimeout = ParseInteger(options.ImapOperationTimeoutSeconds, 1, OperationTimeoutLimit) ?? DefaultOperationTimeoutSeconds,
    };

    private static bool IsValidHost(string host) =>
        host.Length > 0 && Uri.CheckHostName(host) != UriHostNameType.Unknown;

    private static void ValidateRequired(string variable, string? value, List<string> failures)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            failures.Add($"{variable} is required and must not be empty.");
        }
    }

    private static void ValidateInteger(string variable, string? value, int min, int max, List<string> failures)
    {
        if (value is not null && ParseInteger(value, min, max) is null)
        {
            failures.Add($"{variable} must be an integer from {min} to {max}.");
        }
    }

    private static int? ParseInteger(string? raw, int min, int max) =>
        int.TryParse(raw?.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
        && value >= min && value <= max
            ? value
            : null;
}
