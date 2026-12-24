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

    Task<IReadOnlyList<CustomerFileListItem>> ListAsync(
        CustomerFileCriteria criteria, int count, CancellationToken cancellationToken);

    /// <summary>All that match, wherever the page starts.</summary>
    Task<int> CountAsync(CustomerFileCriteria criteria, CancellationToken cancellationToken);
}
