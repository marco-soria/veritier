using VeriTier.Domain.Audit;

namespace VeriTier.Application;

public enum CommitOutcome
{
    Saved,
    StaleVersion,
    DuplicateDocument,
    DuplicateScreeningList,

    /// <summary>The assessment already has a case.</summary>
    DuplicateCase,

    /// <summary>What <see cref="IUnitOfWork.CommitIfAsync"/> asked for was not true any more.</summary>
    ConditionNotMet,
}

public interface IUnitOfWork
{
    /// <summary>
    /// Saves every change together with its audit entries, or nothing. The first fact is a parameter of its own so that no
    /// change can be saved without one (ADR-0010).
    /// </summary>
    /// <param name="more">Appended after <paramref name="fact"/>, in this order.</param>
    Task<CommitOutcome> CommitAsync(AuditFact fact, CancellationToken cancellationToken, params AuditFact[] more);

    /// <summary>
    /// The same, when what was computed also depends on something that the versions of the aggregates do not cover. The condition is
    /// asked after the lock is taken, when no other commit can run, so it must read the database and not what is loaded already.
    /// Whatever the outcome, nothing of this unit stays pending: the next one can begin.
    /// </summary>
    Task<CommitOutcome> CommitIfAsync(
        Func<CancellationToken, Task<bool>> condition, AuditFact fact, CancellationToken cancellationToken);
}
