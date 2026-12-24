using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using VeriTier.Application.Audit;
using VeriTier.Domain.Audit;

namespace VeriTier.Adapters.Persistence;

internal sealed class AuditQueries(VeriTierDbContext database) : IAuditQueries
{
    /// <summary>With the action as the text that is stored: the entity could not hold one that this release does not know.</summary>
    public static readonly Expression<Func<AuditEntry, StoredAuditEntry>> Stored = entry => new StoredAuditEntry
    {
        Sequence = entry.Sequence,
        Format = entry.Format,
        Time = entry.Time,
        ActorId = entry.ActorId,
        ActorRoles = entry.ActorRoles,
        Action = entry.Action.ToString(),
        EntityType = entry.EntityType,
        EntityId = entry.EntityId,
        StateBefore = entry.StateBefore,
        StateAfter = entry.StateAfter,
        ListVersion = entry.ListVersion,
        PolicyVersion = entry.PolicyVersion,
        EvidenceHash = entry.EvidenceHash,
        PreviousHash = entry.PreviousHash,
        Hash = entry.Hash,
    };

    public async Task<IReadOnlyList<StoredAuditEntry>?> ListOfFileAsync(
        Guid customerFileId, long after, int count, CancellationToken cancellationToken)
    {
        if (!await database.CustomerFiles.AnyAsync(file => file.Id == customerFileId, cancellationToken))
        {
            return null;
        }

        // First the ids: joined in one statement, PostgreSQL reads the whole trail instead of its index.
        var ids = await database.ReviewCases.AsNoTracking()
            .Where(item => item.CustomerFileId == customerFileId)
            .Select(item => item.Id)
            .ToListAsync(cancellationToken);
        // Of an erased file they are only in its record.
        ids.AddRange((await database.FileErasures.AsNoTracking().SingleOrDefaultAsync(item => item.CustomerFileId == customerFileId, cancellationToken))?.CaseIds ?? []);
        ids.Add(customerFileId);
        return await database.AuditEntries.AsNoTracking()
            .Where(entry => ids.Contains(entry.EntityId) && entry.Sequence > after)
            .OrderBy(entry => entry.Sequence)
            .Take(count)
            .Select(Stored)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<StoredAuditEntry>> ListAsync(long? before, int count, CancellationToken cancellationToken)
    {
        var entries = database.AuditEntries.AsNoTracking();
        if (before is { } cursor)
        {
            entries = entries.Where(entry => entry.Sequence < cursor);
        }

        return await entries.OrderByDescending(entry => entry.Sequence).Take(count).Select(Stored).ToListAsync(cancellationToken);
    }
}
