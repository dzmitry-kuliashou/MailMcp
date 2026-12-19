namespace MailMcp.Email.Errors;

public sealed class MailArgumentException(string message) : Exception(message);
