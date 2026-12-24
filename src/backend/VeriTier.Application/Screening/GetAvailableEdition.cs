namespace VeriTier.Application.Screening;

/// <summary>
/// The oldest edition that is not published, so that every installation publishes them in the same order. The newest one when all
/// of them are.
/// </summary>
public sealed class GetAvailableEdition(IScreeningListSource source, IScreeningListRepository lists)
{
    public async Task<AvailableEdition> ExecuteAsync(CancellationToken cancellationToken)
    {
        var (edition, isPublished) = await FindAsync(source, lists, cancellationToken);
        return new AvailableEdition
        {
            Edition = edition.Edition,
            Date = edition.Date,
            EntryCount = edition.Entries.Count,
            IsPublished = isPublished,
        };
    }

    internal static async Task<(SourceEdition Edition, bool IsPublished)> FindAsync(
        IScreeningListSource source, IScreeningListRepository lists, CancellationToken cancellationToken)
    {
        var editions = await source.GetEditionsAsync(cancellationToken);
        foreach (var edition in editions)
        {
            if (await lists.FindIdByEditionAsync(edition.Edition, cancellationToken) is null)
            {
                return (edition, false);
            }
        }

        return (editions[^1], true);
    }
}
