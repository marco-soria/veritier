namespace VeriTier.Application.Screening;

/// <summary>What the source offers now, and whether it is published already.</summary>
public sealed class GetAvailableEdition(IScreeningListSource source, IScreeningListRepository lists)
{
    public async Task<AvailableEdition> ExecuteAsync(CancellationToken cancellationToken)
    {
        var edition = await source.GetEditionAsync(cancellationToken);
        return new AvailableEdition
        {
            Edition = edition.Edition,
            Date = edition.Date,
            EntryCount = edition.Entries.Count,
            IsPublished = await lists.FindIdByEditionAsync(edition.Edition, cancellationToken) is not null,
        };
    }
}
