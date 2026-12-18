namespace MailMcp.Email;

public interface IImapFolder
{
    string FullName { get; }

    int MessageCount { get; }

    uint UidValidity { get; }
}
