using VeriTier.Domain.Audit;
using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Application.CustomerFiles;

/// <summary>Loads and adds whole files. Changes are saved by <see cref="IUnitOfWork"/>.</summary>
public interface ICustomerFileRepository
{
    Task<CustomerFile?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<Guid?> FindIdByFingerprintAsync(byte[] fingerprint, CancellationToken cancellationToken);

    void Add(CustomerFile file);
}

public interface ICustomerFileQueries
{
    Task<CustomerFileDetails?> GetAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Newest first, starting after <paramref name="after"/> or at the newest file.</summary>
    Task<IReadOnlyList<CustomerFileListItem>> ListAsync(Guid? after, int count, CancellationToken cancellationToken);
}

public enum CommitOutcome
{
    Saved,
    StaleVersion,
    DuplicateDocument,
}

public interface IUnitOfWork
{
    /// <summary>
    /// Saves every change together with its audit entry, or neither. The fact is a parameter so that no change can be
    /// saved without one (ADR-0010).
    /// </summary>
    Task<CommitOutcome> CommitAsync(AuditFact fact, CancellationToken cancellationToken);
}
