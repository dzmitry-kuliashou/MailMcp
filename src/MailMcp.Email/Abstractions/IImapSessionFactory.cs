namespace MailMcp.Email.Abstractions;

public interface IImapSessionFactory
{
    IImapSession CreateSession();
}
