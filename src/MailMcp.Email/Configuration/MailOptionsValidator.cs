using System.Globalization;
using System.Net;
using Microsoft.Extensions.Options;

namespace MailMcp.Email.Configuration;

public sealed class MailOptionsValidator : IValidateOptions<MailOptions>
{
    private const int DefaultMaxBodyBytes = 262144;
    private const int DefaultMaxAttachmentBytes = 10485760;
    private const int DefaultMaxPageSize = 100;
    private const int DefaultConnectTimeoutSeconds = 15;
    private const int DefaultOperationTimeoutSeconds = 60;
    private const string DefaultOAuthListenAddress = "127.0.0.1";

    private const int MaxBodyBytesLimit = 4194304;
    private const int MaxAttachmentBytesLimit = 52428800;
    private const int MaxPageSizeLimit = 500;
    private const int ConnectTimeoutLimit = 120;
    private const int OperationTimeoutLimit = 600;

    public ValidateOptionsResult Validate(string? name, MailOptions options)
    {
        var failures = new List<string>();

        ValidateInteger("MAILMCP_MAX_BODY_BYTES", options.MaxBodyBytes, 1, MaxBodyBytesLimit, failures);
        ValidateInteger("MAILMCP_MAX_ATTACHMENT_BYTES", options.MaxAttachmentBytes, 1, MaxAttachmentBytesLimit, failures);
        ValidateInteger("MAILMCP_MAX_PAGE_SIZE", options.MaxPageSize, 1, MaxPageSizeLimit, failures);
        ValidateInteger("MAILMCP_IMAP_CONNECT_TIMEOUT_SECONDS", options.ImapConnectTimeoutSeconds, 1, ConnectTimeoutLimit, failures);
        ValidateInteger("MAILMCP_IMAP_OPERATION_TIMEOUT_SECONDS", options.ImapOperationTimeoutSeconds, 1, OperationTimeoutLimit, failures);
        ValidateIpAddress("MAILMCP_OAUTH_LISTEN_ADDRESS", options.OAuthListenAddress, failures);

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }

    public static MailSettings Resolve(MailOptions options) => new()
    {
        OAuthListenAddress = options.OAuthListenAddress?.Trim() ?? DefaultOAuthListenAddress,
        MaxBodyBytes = ParseInteger(options.MaxBodyBytes, 1, MaxBodyBytesLimit) ?? DefaultMaxBodyBytes,
        MaxAttachmentBytes = ParseInteger(options.MaxAttachmentBytes, 1, MaxAttachmentBytesLimit) ?? DefaultMaxAttachmentBytes,
        MaxPageSize = ParseInteger(options.MaxPageSize, 1, MaxPageSizeLimit) ?? DefaultMaxPageSize,
        ConnectTimeout = ParseInteger(options.ImapConnectTimeoutSeconds, 1, ConnectTimeoutLimit) ?? DefaultConnectTimeoutSeconds,
        OperationTimeout = ParseInteger(options.ImapOperationTimeoutSeconds, 1, OperationTimeoutLimit) ?? DefaultOperationTimeoutSeconds,
    };

    private static void ValidateIpAddress(string variable, string? value, List<string> failures)
    {
        if (value is not null && !IPAddress.TryParse(value.Trim(), out _))
        {
            failures.Add($"{variable} must be an IP address.");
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
