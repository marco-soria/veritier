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
}

public interface IUnitOfWork
{
    /// <summary>
    /// Saves every change together with its audit entries, or nothing. The first fact is a parameter of its own so that no
    /// change can be saved without one (ADR-0010).
    /// </summary>
    /// <param name="more">Appended after <paramref name="fact"/>, in this order.</param>
    Task<CommitOutcome> CommitAsync(AuditFact fact, CancellationToken cancellationToken, params AuditFact[] more);
}
