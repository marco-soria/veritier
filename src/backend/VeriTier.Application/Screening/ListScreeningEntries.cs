using VeriTier.Domain;
using VeriTier.Domain.Screening;

namespace VeriTier.Application.Screening;

public sealed class ListScreeningEntries(IScreeningListQueries queries)
{
    public const int PageSize = 50;

    public async Task<Result<ScreeningEntryPage>> ExecuteAsync(Guid id, string? after, CancellationToken cancellationToken)
    {
        if (after is not null && !ScreeningEntry.IsReference(after))
        {
            return new InvalidFields("after", FieldCodes.Invalid);
        }

        if (await queries.GetAsync(id, cancellationToken) is not { } list)
        {
            return new ScreeningListNotFound();
        }

        // One more than a page tells whether there is another.
        var entries = await queries.ListEntriesAsync(id, after, PageSize + 1, cancellationToken);
        return entries.Count > PageSize
            ? new ScreeningEntryPage(list, [.. entries.Take(PageSize)], entries[PageSize - 1].Reference)
            : new ScreeningEntryPage(list, entries, null);
    }
}
