using MailKit;
using MailMcp.Email.Imap;
using MimeKit;

namespace MailMcp.Tests.Unit.Imap;

public class MessageHeaderMapperTests
{
    [Fact]
    public void Map_NullEnvelope_ReturnsEmptyValues()
    {
        var headers = MessageHeaderMapper.Map(null);

        Assert.Null(headers.From);
        Assert.Empty(headers.To);
        Assert.Empty(headers.Cc);
        Assert.Equal(string.Empty, headers.Subject);
        Assert.Null(headers.Date);
    }

    [Fact]
    public void Map_MissingFromSubjectAndDate_ReturnsNullOrEmpty()
    {
        var headers = MessageHeaderMapper.Map(new Envelope());

        Assert.Null(headers.From);
        Assert.Empty(headers.To);
        Assert.Empty(headers.Cc);
        Assert.Equal(string.Empty, headers.Subject);
        Assert.Null(headers.Date);
    }

    [Fact]
    public void Map_FullEnvelope_MapsAllFields()
    {
        var date = new DateTimeOffset(2026, 3, 1, 10, 30, 0, TimeSpan.FromHours(1));
        var envelope = new Envelope { Subject = "Hello", Date = date };
        envelope.From.Add(new MailboxAddress("Alice", "alice@example.com"));
        envelope.To.Add(new MailboxAddress("Bob", "bob@example.com"));
        envelope.Cc.Add(new MailboxAddress("Carol", "carol@example.com"));

        var headers = MessageHeaderMapper.Map(envelope);

        Assert.Equal("Alice", headers.From?.Name);
        Assert.Equal("alice@example.com", headers.From?.Address);
        Assert.Equal("bob@example.com", Assert.Single(headers.To).Address);
        Assert.Equal("Carol", Assert.Single(headers.Cc).Name);
        Assert.Equal("Hello", headers.Subject);
        Assert.Equal(date, headers.Date);
    }

    [Fact]
    public void Map_GroupAddress_FlattensMembers()
    {
        var group = new GroupAddress("team");
        group.Members.Add(new MailboxAddress("Bob", "bob@example.com"));
        group.Members.Add(new MailboxAddress("Dan", "dan@example.com"));
        var envelope = new Envelope();
        envelope.To.Add(group);

        var headers = MessageHeaderMapper.Map(envelope);

        Assert.Equal(["bob@example.com", "dan@example.com"], headers.To.Select(address => address.Address));
    }

    [Fact]
    public void Map_EmptyGroup_YieldsNoRecipients()
    {
        var envelope = new Envelope();
        envelope.To.Add(new GroupAddress("undisclosed-recipients"));

        var headers = MessageHeaderMapper.Map(envelope);

        Assert.Empty(headers.To);
    }

    [Fact]
    public void Map_MailboxWithoutAddress_IsSkipped()
    {
        var envelope = new Envelope();
        envelope.To.Add(new MailboxAddress("Nobody", string.Empty));
        envelope.To.Add(new MailboxAddress("Bob", "bob@example.com"));

        var headers = MessageHeaderMapper.Map(envelope);

        Assert.Equal("bob@example.com", Assert.Single(headers.To).Address);
    }

    [Fact]
    public void Map_EmptyDisplayName_BecomesNull()
    {
        var envelope = new Envelope();
        envelope.From.Add(new MailboxAddress(string.Empty, "alice@example.com"));

        var headers = MessageHeaderMapper.Map(envelope);

        Assert.Null(headers.From?.Name);
        Assert.Equal("alice@example.com", headers.From?.Address);
    }
}
