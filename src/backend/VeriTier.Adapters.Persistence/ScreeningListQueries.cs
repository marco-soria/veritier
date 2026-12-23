using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using VeriTier.Application.Screening;
using VeriTier.Domain.Screening;

namespace VeriTier.Adapters.Persistence;

internal sealed class ScreeningListQueries(VeriTierDbContext database) : IScreeningListQueries
{
    private static readonly Expression<Func<ScreeningListVersion, ScreeningListSummary>> _summary = list => new ScreeningListSummary
    {
        Id = list.Id,
        Number = list.Number,
        Edition = list.Edition,
        EditionDate = list.EditionDate,
        EntryCount = list.Entries.Count,
        Threshold = list.Threshold,
        PublishedAt = list.PublishedAt,
    };

    public async Task<IReadOnlyList<ScreeningListSummary>> ListAsync(CancellationToken cancellationToken) =>
        await database.ScreeningLists.AsNoTracking()
            .OrderByDescending(list => list.Number).Select(_summary).ToListAsync(cancellationToken);

    public Task<ScreeningListSummary?> GetAsync(Guid id, CancellationToken cancellationToken) =>
        database.ScreeningLists.AsNoTracking().Where(list => list.Id == id).Select(_summary)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<ScreeningEntryItem>> ListEntriesAsync(
        Guid id, string? after, int count, CancellationToken cancellationToken)
    {
        var entries = database.ScreeningLists.AsNoTracking().Where(list => list.Id == id).SelectMany(list => list.Entries);
        if (after is not null)
        {
#pragma warning disable CA1309 // Runs in PostgreSQL, where the column's collation is bytewise.
            entries = entries.Where(entry => string.Compare(entry.Reference, after) > 0);
#pragma warning restore CA1309
        }

        return await entries.OrderBy(entry => entry.Reference).Take(count).Select(entry => new ScreeningEntryItem
        {
            Reference = entry.Reference,
            Kind = entry.Kind.ToString(),
            Name = entry.Name.Value,
            OtherNames = entry.OtherNames.Select(name => name.Value).ToList(),
            DateOfBirth = entry.DateOfBirth,
            Nationalities = entry.Nationalities.Select(country => country.Code).ToList(),
        })
            // Other names times nationalities is one or two rows per entry, for one page.
            .AsSingleQuery().ToListAsync(cancellationToken);
    }
}
