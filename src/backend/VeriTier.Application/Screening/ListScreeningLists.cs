namespace VeriTier.Application.Screening;

public sealed class ListScreeningLists(IScreeningListQueries queries)
{
    public Task<IReadOnlyList<ScreeningListSummary>> ExecuteAsync(CancellationToken cancellationToken) =>
        queries.ListAsync(cancellationToken);
}
