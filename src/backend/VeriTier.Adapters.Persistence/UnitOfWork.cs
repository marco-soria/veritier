using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using VeriTier.Application;
using VeriTier.Domain.Audit;

namespace VeriTier.Adapters.Persistence;

/// <summary>Appends to the audit chain and saves the changes in one transaction (ADR-0010).</summary>
internal sealed class UnitOfWork(VeriTierDbContext database) : IUnitOfWork
{
    /// <summary>Serializes appends to the chain ("VTAUDITC" as bytes). Not the migration lock.</summary>
    public const long AdvisoryLockKey = 0x5654415544495443;

    public async Task<CommitOutcome> CommitAsync(AuditFact fact, CancellationToken cancellationToken)
    {
        // Leaving without a commit rolls back.
        await using var transaction = await database.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted, cancellationToken);
        // Before any row lock, so two commits cannot deadlock. PostgreSQL frees it when the transaction ends.
        await database.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({AdvisoryLockKey})", cancellationToken);
        // A statement of its own: its snapshot is taken after the wait, so it sees the entry that was waited for.
        // Only the link: the entry can have an action that this release does not know.
        var last = await database.AuditEntries.AsNoTracking()
            .OrderByDescending(entry => entry.Sequence)
            .Select(entry => new AuditLink(entry.Sequence, entry.Hash))
            .FirstOrDefaultAsync(cancellationToken);
        database.AuditEntries.Add(AuditEntry.Append(last, fact));
        try
        {
            await database.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return CommitOutcome.StaleVersion;
        }
        catch (DbUpdateException exception) when (ViolatedUnique(exception) == VeriTierDbContext.FingerprintIndex)
        {
            return CommitOutcome.DuplicateDocument;
        }
        // A version is new in its number and in its edition. PostgreSQL reports the index that it checks first.
        catch (DbUpdateException exception) when (ViolatedUnique(exception)
            is VeriTierDbContext.ListNumberIndex or VeriTierDbContext.ListEditionIndex)
        {
            return CommitOutcome.DuplicateScreeningList;
        }
        // EF Core inserts a new preparer before it updates the file. When two edits of one version add the same preparer,
        // the second fails here, before its old version is noticed.
        catch (DbUpdateException exception) when (ViolatedUnique(exception) == VeriTierDbContext.PreparersKey)
        {
            return CommitOutcome.StaleVersion;
        }

        await transaction.CommitAsync(cancellationToken);
        return CommitOutcome.Saved;
    }

    private static string? ViolatedUnique(DbUpdateException exception) =>
        exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } violation
            ? violation.ConstraintName
            : null;
}
