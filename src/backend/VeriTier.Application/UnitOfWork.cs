using VeriTier.Domain.Audit;

namespace VeriTier.Application;

public enum CommitOutcome
{
    Saved,
    StaleVersion,
    DuplicateDocument,
    DuplicateScreeningList,
}

public interface IUnitOfWork
{
    /// <summary>
    /// Saves every change together with its audit entry, or neither. The fact is a parameter so that no change can be
    /// saved without one (ADR-0010).
    /// </summary>
    Task<CommitOutcome> CommitAsync(AuditFact fact, CancellationToken cancellationToken);
}
