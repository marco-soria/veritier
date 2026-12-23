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
