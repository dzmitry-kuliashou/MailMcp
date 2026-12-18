namespace MailMcp.Email;

public interface IImapSessionFactory
{
    IImapSession CreateSession();
}
