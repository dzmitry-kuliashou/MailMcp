using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using MailMcp.Email.Configuration;
using MailMcp.Email.Errors;
using MailMcp.Email.Folders;
using MailMcp.Email.Search;

namespace MailMcp.Tests.Integration;

[Collection(DovecotCollection.Name)]
[Trait("Category", "Integration")]
public sealed class FolderAndSearchIntegrationTests(DovecotFixture dovecot)
{
    private const string UserName = "search@example.test";

    [Fact]
    public async Task FlatListingHasTheTopLevelFoldersOnly()
    {
        var names = await ListFolderNamesAsync(includeSubfolders: false);

        Assert.Contains(MailboxSeeder.Inbox, names);
        Assert.Contains(MailboxSeeder.Archive, names);
        Assert.DoesNotContain(MailboxSeeder.NestedFolder, names);
    }

    [Fact]
    public async Task NestedListingHasTheSubfolders()
    {
        var names = await ListFolderNamesAsync(includeSubfolders: true);

        Assert.Contains(MailboxSeeder.Archive, names);
        Assert.Contains(MailboxSeeder.NestedFolder, names);
    }

    [Fact]
    public Task NoFilterReturnsTheInboxNewestFirst() =>
        AssertFindsAsync(
            new MailSearchCriteria(),
            seeded => [seeded.HeaderLess, seeded.WithAttachments, seeded.NonAscii, seeded.Alternative, seeded.HtmlOnly, seeded.PlainText]);

    [Fact]
    public Task FromFilterMatchesTheSender() =>
        AssertFindsAsync(new MailSearchCriteria(From: MailboxSeeder.Carol), seeded => [seeded.NonAscii, seeded.HtmlOnly]);

    [Fact]
    public Task ToFilterMatchesTheRecipient() =>
        AssertFindsAsync(new MailSearchCriteria(To: MailboxSeeder.Dave), seeded => [seeded.Alternative, seeded.HtmlOnly]);

    [Fact]
    public Task SubjectFilterMatchesPartOfTheSubject() =>
        AssertFindsAsync(new MailSearchCriteria(Subject: "Quarterly"), seeded => [seeded.PlainText]);

    [Fact]
    public Task SubjectFilterMatchesNonAsciiText() =>
        AssertFindsAsync(new MailSearchCriteria(Subject: "žluťoučký"), seeded => [seeded.NonAscii]);

    [Fact]
    public Task TextFilterMatchesTheBody() =>
        AssertFindsAsync(new MailSearchCriteria(Text: "marmalade"), seeded => [seeded.PlainText]);

    [Fact]
    public Task AfterFilterIncludesTheGivenDay() =>
        AssertFindsAsync(
            new MailSearchCriteria(After: new DateOnly(2024, 4, 5)),
            seeded => [seeded.HeaderLess, seeded.WithAttachments, seeded.NonAscii]);

    [Fact]
    public Task BeforeFilterExcludesTheGivenDay() =>
        AssertFindsAsync(new MailSearchCriteria(Before: new DateOnly(2024, 2, 15)), seeded => [seeded.PlainText]);

    [Fact]
    public Task UnreadOnlyFilterSkipsReadMessages() =>
        AssertFindsAsync(
            new MailSearchCriteria(UnreadOnly: true),
            seeded => [seeded.WithAttachments, seeded.Alternative, seeded.HtmlOnly]);

    [Fact]
    public Task CombinedFiltersMustAllMatch() =>
        AssertFindsAsync(
            new MailSearchCriteria(From: MailboxSeeder.Alice, UnreadOnly: true),
            seeded => [seeded.WithAttachments, seeded.Alternative]);

    [Fact]
    public async Task SummariesDescribeTheMessage()
    {
        var seeded = await dovecot.SeedAsync(UserName);
        await using var services = dovecot.BuildServices(UserName);

        var page = await SearchAsync(services, MailboxSeeder.Inbox, new MailSearchCriteria(Subject: MailboxSeeder.AttachmentsSubject));

        var summary = Assert.Single(page.Messages);
        Assert.Equal(Id(seeded.WithAttachments), summary.Id);
        Assert.Equal(MailboxSeeder.Inbox, summary.Folder);
        Assert.Equal(MailboxSeeder.Alice, summary.From);
        Assert.Equal([MailboxSeeder.Bob], summary.To);
        Assert.Equal(MailboxSeeder.AttachmentsSubject, summary.Subject);
        Assert.False(summary.IsRead);
        Assert.True(summary.HasAttachments);
    }

    [Theory]
    [InlineData(0, 3)]
    [InlineData(3, 3)]
    [InlineData(6, 1)]
    [InlineData(7, 0)]
    public async Task OffsetAndLimitSelectAPage(int offset, int expectedCount)
    {
        var seeded = await dovecot.SeedAsync(UserName);
        await using var services = dovecot.BuildServices(UserName);

        var page = await SearchAsync(services, MailboxSeeder.Archive, new MailSearchCriteria(), limit: 3, offset: offset);

        Assert.Equal(MailboxSeeder.ArchivedCount, page.Total);
        Assert.Equal(expectedCount, page.Messages.Count);
        Assert.Equal(
            seeded.Archived.Reverse().Skip(offset).Take(3).Select(Id),
            page.Messages.Select(message => message.Id));
    }

    [Fact]
    public async Task LimitAboveTheMaximumPageSizeIsCapped()
    {
        await dovecot.SeedAsync(UserName);
        await using var services = dovecot.BuildServices(UserName, options: new MailOptions { MaxPageSize = "3" });

        var page = await SearchAsync(services, MailboxSeeder.Archive, new MailSearchCriteria(), limit: 100);

        Assert.Equal(MailboxSeeder.ArchivedCount, page.Total);
        Assert.Equal(3, page.Messages.Count);
    }

    [Fact]
    public async Task MissingFolderIsReported()
    {
        await using var services = dovecot.BuildServices(UserName);

        var exception = await Assert.ThrowsAsync<MailAccessException>(
            () => SearchAsync(services, "NoSuchFolder", new MailSearchCriteria()));

        Assert.Equal(MailAccessErrorKind.FolderNotFound, exception.Kind);
    }

    private async Task<List<string>> ListFolderNamesAsync(bool includeSubfolders)
    {
        await dovecot.SeedAsync(UserName);
        await using var services = dovecot.BuildServices(UserName);

        var folders = await services.GetRequiredService<IMailFolderService>()
            .ListFoldersAsync(includeSubfolders, CancellationToken.None);

        return folders.Select(folder => folder.FullName).ToList();
    }

    private async Task AssertFindsAsync(MailSearchCriteria criteria, Func<SeededMailbox, uint[]> expected)
    {
        var seeded = await dovecot.SeedAsync(UserName);
        await using var services = dovecot.BuildServices(UserName);

        var page = await SearchAsync(services, MailboxSeeder.Inbox, criteria);

        var ids = expected(seeded).Select(Id).ToList();
        Assert.Equal(ids.Count, page.Total);
        Assert.Equal(ids, page.Messages.Select(message => message.Id));
    }

    private static Task<MailSearchPage> SearchAsync(
        IServiceProvider services,
        string folder,
        MailSearchCriteria criteria,
        int? limit = null,
        int offset = 0) =>
        services.GetRequiredService<IMailSearchService>()
            .SearchAsync(folder, criteria, limit, offset, CancellationToken.None);

    private static string Id(uint uid) => uid.ToString(CultureInfo.InvariantCulture);
}
