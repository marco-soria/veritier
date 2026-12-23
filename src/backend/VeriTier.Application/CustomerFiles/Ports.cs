using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.RiskScoring;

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

    /// <summary>Newest first, starting after <paramref name="after"/> or at the newest file. A null filter lets all pass.</summary>
    Task<IReadOnlyList<CustomerFileListItem>> ListAsync(
        CustomerFileStatus? status, DueDiligenceTier? tier, Guid? after, int count, CancellationToken cancellationToken);
}
