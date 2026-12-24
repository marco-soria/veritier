using VeriTier.Domain;
using VeriTier.Domain.Audit;
using VeriTier.Domain.Screening;

namespace VeriTier.Application.Screening;

/// <summary>Copies the available edition into a new version. The caller names the edition they saw.</summary>
public sealed class PublishScreeningList(
    IScreeningListSource source, IScreeningListRepository lists, IUnitOfWork unitOfWork, TimeProvider clock)
{
    public const string EditionField = "edition";

    /// <exception cref="InvalidOperationException">The edition breaks a rule: a fault of the source.</exception>
    public async Task<Result<ScreeningListSummary>> ExecuteAsync(
        Actor actor, string? edition, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (string.IsNullOrWhiteSpace(edition))
        {
            return new InvalidFields(EditionField, FieldCodes.Required);
        }

        if (await lists.FindIdByEditionAsync(edition, cancellationToken) is { } existing)
        {
            return new EditionAlreadyPublished(existing);
        }

        var (available, _) = await GetAvailableEdition.FindAsync(source, lists, cancellationToken);
        if (available.Edition != edition)
        {
            return new EditionChanged();
        }

        var now = clock.GetUtcNow();
        var list = ScreeningListVersion.Publish(
            Guid.CreateVersion7(now),
            await lists.GetLastNumberAsync(cancellationToken) + 1,
            available.Edition,
            available.Date,
            available.Entries.Select(entry => ScreeningEntry.Create(
                entry.Reference, entry.Kind, entry.Name, entry.OtherNames, entry.DateOfBirth, entry.Nationalities)),
            now);
        lists.Add(list);
        var fact = new AuditFact(
            now, actor, AuditAction.ScreeningListPublished, nameof(ScreeningListVersion), list.Id, null, "Published");
        return await unitOfWork.CommitAsync(fact, cancellationToken) switch
        {
            CommitOutcome.Saved => ScreeningListSummary.From(list),
            // The transaction is over by now, so this reads what the other request committed.
            CommitOutcome.DuplicateScreeningList => new EditionAlreadyPublished(
                await lists.FindIdByEditionAsync(edition, cancellationToken)
                ?? throw new InvalidOperationException("The version with the same edition was not found.")),
            var outcome => throw new InvalidOperationException($"Unknown commit outcome {outcome}."),
        };
    }
}
