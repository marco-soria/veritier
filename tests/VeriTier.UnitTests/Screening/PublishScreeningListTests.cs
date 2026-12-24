using System.Diagnostics;
using System.Security.Cryptography;
using VeriTier.Adapters.ScreeningLists;
using VeriTier.Application;
using VeriTier.Application.Screening;
using VeriTier.Domain;
using VeriTier.Domain.Audit;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Screening;

namespace VeriTier.UnitTests.Screening;

public sealed class PublishScreeningListTests(ITestOutputHelper output)
{
    // The released file. It never changes: a correction is a new edition with a hash of its own.
    private const string EditionHash = "c308cd7bc14a23fb7e4b253e00b8dab622d78236ca540a7e89bedc9d5ba17008";

    private static readonly DateTimeOffset _now = new DateTimeOffset(2026, 12, 23, 10, 0, 0, TimeSpan.Zero).AddTicks(1_234_567);
    private static readonly Actor _admin = new(new Guid("00000000-0000-4000-8000-0000000000a3"), [Role.Admin]);

    private readonly CancellationToken _cancellationToken = TestContext.Current.CancellationToken;
    private readonly Store _store = new();

    [Fact]
    public async Task Edition_Released_NeverChanges()
    {
        await using var file = EmbeddedScreeningListSource.Open();

        Assert.Equal(EditionHash, Convert.ToHexStringLower(await SHA256.HashDataAsync(file, _cancellationToken)));
    }

    [Fact]
    public async Task Publish_TheEmbeddedEdition_SavesEveryEntryAndOneFact()
    {
        var summary = (await PublishAsync(new EmbeddedScreeningListSource(), "2026-12")).Value;

        var list = Assert.Single(_store.Lists);
        Assert.Equal((list.Id, 1, "2026-12", 240, 0.88m), (summary.Id, summary.Number, summary.Edition, summary.EntryCount, summary.Threshold));
        // Cut to microseconds, as PostgreSQL returns it.
        Assert.Equal(_now.AddTicks(-7), summary.PublishedAt);
        Assert.Equal(160, list.Entries.Count(entry => entry.Kind == ScreeningEntryKind.Sanctions));
        Assert.Equal(80, list.Entries.Count(entry => entry.Kind == ScreeningEntryKind.Pep));
        Assert.Contains(list.Entries, entry => entry.OtherNames.Count > 0);
        Assert.Contains(list.Entries, entry => entry.DateOfBirth is null);
        Assert.Contains(list.Entries, entry => entry.Nationalities.Count == 0);
        Assert.Contains(list.Entries, entry => entry.Name.Value.Any(letter => letter > 127));
        Assert.Equal(
            new AuditFact(_now, _admin, AuditAction.ScreeningListPublished, "ScreeningListVersion", list.Id, null, "Published"),
            Assert.Single(_store.Facts));
    }

    /// <summary>The limit is far above what was measured (ADR-0012), for slow machines.</summary>
    [Fact]
    public async Task Screen_OneCustomerAgainstTheEmbeddedEdition_FindsThemQuickly()
    {
        await PublishAsync(new EmbeddedScreeningListSource(), "2026-12");
        var list = _store.Lists[0];
        var entry = list.Entries.First(item => item.DateOfBirth is not null);
        var customer = new PersonalDetails(
            entry.Name, PersonName.FromStored("Zorvan"), entry.DateOfBirth!.Value, Country.FromStored("PE"), Country.FromStored("PE"));

        Assert.Equal(entry.Reference, CustomerScreening.Screen(customer, list)[0].Reference);

        // The longest customer name there is: 100 one-letter tokens.
        var letters = PersonName.FromStored(string.Join(' ', Enumerable.Range(0, 50).Select(index => (char)('a' + (index % 26)))));
        var longest = new PersonalDetails(letters, letters, customer.DateOfBirth, customer.Nationality, customer.Nationality);
        foreach (var (label, person) in new[] { ("typical customer", customer), ("longest customer", longest) })
        {
            const int rounds = 20;
            CustomerScreening.Screen(person, list);
            var watch = Stopwatch.StartNew();
            for (var round = 0; round < rounds; round++)
            {
                CustomerScreening.Screen(person, list);
            }

            output.WriteLine($"TIME {label}: {watch.Elapsed.TotalMilliseconds / rounds:F2} ms");
            Assert.True(watch.Elapsed < TimeSpan.FromSeconds(rounds), $"Took {watch.Elapsed}.");
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public async Task Publish_NoEdition_IsRequired(string? edition)
    {
        var failure = Assert.IsType<InvalidFields>((await PublishAsync(Source(), edition)).Failure);

        Assert.Equal(new FieldError("edition", FieldCodes.Required), Assert.Single(failure.Errors));
    }

    [Fact]
    public async Task Publish_AnotherOrTheSameEdition_IsRefusedWithoutAFact()
    {
        var first = (await PublishAsync(Source(), "2030-01")).Value;

        Assert.IsType<EditionChanged>((await PublishAsync(Source(), "2029-12")).Failure);
        Assert.Equal(new EditionAlreadyPublished(first.Id), (await PublishAsync(Source(), "2030-01")).Failure);
        Assert.Equal(2, (await PublishAsync(Source("2030-02"), "2030-02")).Value.Number);
        Assert.Equal(2, _store.Facts.Count);
    }

    [Theory]
    [InlineData("A-1", "Belmira Tostrevo", "PE")]
    [InlineData("A-2", "Belmira Tostrevo", "QQ")]
    [InlineData("A-2", "", "PE")]
    public async Task Publish_SourceBreaksARule_ThrowsWithoutANameAndSavesNothing(string reference, string name, string nationality)
    {
        var source = Source(more: Entry(reference, name, nationality));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => PublishAsync(source, "2030-01"));

        Assert.DoesNotContain("Zorvan", exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("Belmira", exception.ToString(), StringComparison.Ordinal);
        Assert.Empty(_store.Lists);
        Assert.Empty(_store.Facts);
    }

    [Fact]
    public async Task GetAvailable_BeforeAndAfterPublishing_SaysWhetherItIsPublished()
    {
        var get = new GetAvailableEdition(Source(), _store);
        Assert.False((await get.ExecuteAsync(_cancellationToken)).IsPublished);

        await PublishAsync(Source(), "2030-01");

        var available = await get.ExecuteAsync(_cancellationToken);
        Assert.Equal(("2030-01", 1, true), (available.Edition, available.EntryCount, available.IsPublished));
    }

    [Fact]
    public void ToString_TypesWithNames_ShowNone()
    {
        var entry = Entry("A-1", "Zorvan Quillmar", "PE");
        var item = new ScreeningEntryItem
        {
            Reference = "A-1",
            Kind = "Pep",
            Name = "Zorvan Quillmar",
            OtherNames = [],
            DateOfBirth = null,
            Nationalities = [],
        };

        Assert.All(new object[] { entry, item, new ScreeningEntryPage(null!, [item], null) }, carrier =>
            Assert.DoesNotContain("Zorvan", carrier.ToString()!, StringComparison.Ordinal));
    }

    private static FixedSource Source(string edition = "2030-01", SourceEntry? more = null) => new(new SourceEdition
    {
        Edition = edition,
        Date = new DateOnly(2030, 1, 1),
        Entries = more is null ? [Entry("A-1", "Zorvan Quillmar", "PE")] : [Entry("A-1", "Zorvan Quillmar", "PE"), more],
    });

    private static SourceEntry Entry(string reference, string name, string nationality) => new()
    {
        Reference = reference,
        Kind = "Pep",
        Name = name,
        OtherNames = [],
        DateOfBirth = null,
        Nationalities = [nationality],
    };

    private Task<Result<ScreeningListSummary>> PublishAsync(IScreeningListSource source, string? edition) =>
        new PublishScreeningList(source, _store, _store, new FixedClock()).ExecuteAsync(_admin, edition, _cancellationToken);

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => _now;
    }

    private sealed class FixedSource(SourceEdition edition) : IScreeningListSource
    {
        public Task<SourceEdition> GetEditionAsync(CancellationToken cancellationToken) => Task.FromResult(edition);
    }

    /// <summary>Both command ports in memory. What the database adds is tested on PostgreSQL.</summary>
    private sealed class Store : IScreeningListRepository, IUnitOfWork
    {
        public List<ScreeningListVersion> Lists { get; } = [];

        public List<AuditFact> Facts { get; } = [];

        public Task<Guid?> FindIdByEditionAsync(string edition, CancellationToken cancellationToken) =>
            Task.FromResult(Lists.Find(list => list.Edition == edition)?.Id);

        public Task<int> GetLastNumberAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Lists.Select(list => list.Number).DefaultIfEmpty().Max());

        public Task<ScreeningListVersion?> FindActiveAsync(CancellationToken cancellationToken) =>
            Task.FromResult(Lists.MaxBy(list => list.Number));

        public Task<ScreeningListVersion?> FindAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Lists.Find(list => list.Id == id));

        public void Add(ScreeningListVersion list) => Lists.Add(list);

        public Task<CommitOutcome> CommitIfAsync(
            Func<CancellationToken, Task<bool>> condition, AuditFact fact, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CommitOutcome> CommitAsync(AuditFact fact, CancellationToken cancellationToken, params AuditFact[] more)
        {
            Facts.AddRange([fact, .. more]);
            return Task.FromResult(CommitOutcome.Saved);
        }
    }
}
