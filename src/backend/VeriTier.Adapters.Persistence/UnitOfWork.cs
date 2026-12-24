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

    public Task<CommitOutcome> CommitAsync(AuditFact fact, CancellationToken cancellationToken, params AuditFact[] more) =>
        CommitAsync(null, [fact, .. more], cancellationToken);

    public async Task<CommitOutcome> CommitIfAsync(
        Func<CancellationToken, Task<bool>> condition, AuditFact fact, CancellationToken cancellationToken)
    {
        try
        {
            return await CommitAsync(condition, [fact], cancellationToken);
        }
        finally
        {
            database.ChangeTracker.Clear();
        }
    }

    private async Task<CommitOutcome> CommitAsync(
        Func<CancellationToken, Task<bool>>? condition, AuditFact[] facts, CancellationToken cancellationToken)
    {
        // Leaving without a commit rolls back.
        await using var transaction = await database.Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted, cancellationToken);
        // Before any row lock, so two commits cannot deadlock. PostgreSQL frees it when the transaction ends.
        await database.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock({AdvisoryLockKey})", cancellationToken);
        if (condition is not null && !await condition(cancellationToken))
        {
            return CommitOutcome.ConditionNotMet;
        }

        // A statement of its own: its snapshot is taken after the wait, so it sees the entry that was waited for.
        // Only the link: the entry can have an action that this release does not know.
        var last = await database.AuditEntries.AsNoTracking()
            .OrderByDescending(entry => entry.Sequence)
            .Select(entry => new AuditLink(entry.Sequence, entry.Hash))
            .FirstOrDefaultAsync(cancellationToken);
        foreach (var next in facts)
        {
            var entry = AuditEntry.Append(last, next);
            database.AuditEntries.Add(entry);
            last = new AuditLink(entry.Sequence, entry.Hash);
        }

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
        catch (DbUpdateException exception) when (ViolatedUnique(exception) == VeriTierDbContext.CaseAssessmentIndex)
        {
            return CommitOutcome.DuplicateCase;
        }
        // EF Core inserts a new preparer, a decision, a review or a closing before it updates the file, and the findings before the case. When two
        // requests with one version add the same row, the second fails here, before its old version is noticed.
        catch (DbUpdateException exception) when (ViolatedUnique(exception)
            is VeriTierDbContext.PreparersKey or VeriTierDbContext.FindingsKey or VeriTierDbContext.DecisionAssessmentIndex
                or VeriTierDbContext.ReviewAssessmentIndex or VeriTierDbContext.ClosureFileIndex)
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
