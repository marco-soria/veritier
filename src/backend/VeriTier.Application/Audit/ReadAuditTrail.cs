using VeriTier.Domain;

namespace VeriTier.Application.Audit;

/// <summary>What happened to a file and to its cases, oldest first.</summary>
public sealed class GetFileTimeline(IAuditQueries queries)
{
    public async Task<Result<AuditEntryPage>> ExecuteAsync(
        Actor actor, Guid customerFileId, long? after, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var entries = await queries.ListOfFileAsync(customerFileId, after ?? 0, AuditEntryPage.Size + 1, cancellationToken);
        return entries is null ? new CustomerFileNotFound() : AuditEntryPage.From(entries, actor, withHash: false);
    }
}

/// <summary>The whole trail, newest first.</summary>
public sealed class ListAuditEntries(IAuditQueries queries)
{
    /// <param name="after">The sequence of the last entry of the page before.</param>
    public async Task<AuditEntryPage> ExecuteAsync(Actor actor, long? after, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return AuditEntryPage.From(await queries.ListAsync(after, AuditEntryPage.Size + 1, cancellationToken), actor, withHash: true);
    }
}
