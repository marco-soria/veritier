using System.Globalization;
using VeriTier.Adapters.DemoData;
using VeriTier.Adapters.ScreeningLists;
using VeriTier.Application;
using VeriTier.Application.CustomerFiles;
using VeriTier.Application.Screening;
using VeriTier.Domain;
using VeriTier.Domain.Audit;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.RiskScoring;
using VeriTier.Domain.Screening;

namespace VeriTier.UnitTests.DemoData;

/// <summary>The first embedded edition as the use cases return it, and as Domain screens against it.</summary>
internal static class DemoList
{
    public static readonly DateTimeOffset Now = new(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);

    public static async Task<IReadOnlyList<ScreeningEntryItem>> EntriesAsync() =>
    [
        .. (await new EmbeddedScreeningListSource().GetEditionsAsync(TestContext.Current.CancellationToken))[0].Entries.Select(entry =>
            new ScreeningEntryItem
            {
                Reference = entry.Reference,
                Kind = entry.Kind,
                Name = entry.Name,
                OtherNames = entry.OtherNames,
                DateOfBirth = entry.DateOfBirth is null
                    ? null
                    : DateOnly.ParseExact(entry.DateOfBirth, "yyyy-MM-dd", CultureInfo.InvariantCulture),
                Nationalities = entry.Nationalities,
            }),
    ];

    /// <summary>Every edition in its order.</summary>
    public static async Task<IReadOnlyList<ScreeningListVersion>> AllPublishedAsync()
    {
        var store = new Store();
        var admin = new Actor(new Guid("00000000-0000-4000-8000-0000000000a3"), [Role.Admin]);
        foreach (var edition in EmbeddedScreeningListSource.Names)
        {
            var result = await new PublishScreeningList(new EmbeddedScreeningListSource(), store, store, new FixedClock())
                .ExecuteAsync(admin, edition, TestContext.Current.CancellationToken);
            Assert.Null(result.Failure);
        }

        return store.Lists;
    }

    public static async Task<ScreeningListVersion> PublishedAsync() => (await AllPublishedAsync())[0];

    /// <summary>The file that the use case would save.</summary>
    public static CustomerFile FileOf(DemoCustomer customer)
    {
        var validated = ValidatedInput.From(customer.Input, Now);
        Assert.Null(validated.Failure);
        var valid = validated.Value;
        var document = new DocumentHasher(new byte[32]).Identify(valid.DocumentType, valid.IssuingCountry, valid.DocumentNumber!);
        return CustomerFile.Create(Guid.CreateVersion7(Now), valid.Person, document, valid.Risk, DemoUsers.Creator, Now);
    }

    public static (ScreeningRun Run, RiskAssessment Assessment) Assess(CustomerFile file, ScreeningListVersion list)
    {
        var run = ScreeningRun.Screen(Guid.CreateVersion7(Now), file, list, Now);
        return (run, RiskAssessment.Assess(Guid.CreateVersion7(Now), file, run, Now));
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Store : IScreeningListRepository, IUnitOfWork
    {
        public List<ScreeningListVersion> Lists { get; } = [];

        public Task<Guid?> FindIdByEditionAsync(string edition, CancellationToken cancellationToken) =>
            Task.FromResult(Lists.Find(list => list.Edition == edition)?.Id);

        public Task<int> GetLastNumberAsync(CancellationToken cancellationToken) => Task.FromResult(Lists.Count);

        public Task<ScreeningListVersion?> FindActiveAsync(CancellationToken cancellationToken) => Task.FromResult(Lists.LastOrDefault());

        public Task<ScreeningListVersion?> FindAsync(Guid id, CancellationToken cancellationToken) =>
            Task.FromResult(Lists.Find(list => list.Id == id));

        public void Add(ScreeningListVersion list) => Lists.Add(list);

        public Task<CommitOutcome> CommitIfAsync(
            Func<CancellationToken, Task<bool>> condition, AuditFact fact, CancellationToken cancellationToken) =>
            throw new NotSupportedException();

        public Task<CommitOutcome> CommitAsync(AuditFact fact, CancellationToken cancellationToken, params AuditFact[] more) =>
            Task.FromResult(CommitOutcome.Saved);
    }
}
