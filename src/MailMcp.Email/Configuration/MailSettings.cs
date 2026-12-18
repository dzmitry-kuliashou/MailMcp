namespace MailMcp.Email.Configuration;

public sealed class MailSettings
{
    public required string Host { get; init; }

    public required int Port { get; init; }

    public required string Username { get; init; }

    public required string Password { get; init; }

    public required int MaxBodyBytes { get; init; }

    public required int MaxAttachmentBytes { get; init; }

    public required int MaxPageSize { get; init; }

    public required int ConnectTimeout { get; init; }

    public required int OperationTimeout { get; init; }
}
