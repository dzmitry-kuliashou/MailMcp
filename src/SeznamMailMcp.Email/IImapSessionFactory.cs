namespace SeznamMailMcp.Email;

public interface IImapSessionFactory
{
    IImapSession CreateSession();
}
