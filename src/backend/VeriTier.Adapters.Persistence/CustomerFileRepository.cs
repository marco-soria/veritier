using Microsoft.EntityFrameworkCore;
using VeriTier.Application.CustomerFiles;
using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Adapters.Persistence;

internal sealed class CustomerFileRepository(VeriTierDbContext database) : ICustomerFileRepository
{
    // The parts of the aggregate are owned, so they load with it.
    public Task<CustomerFile?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        database.CustomerFiles.SingleOrDefaultAsync(file => file.Id == id, cancellationToken);

    public Task<Guid?> FindIdByFingerprintAsync(byte[] fingerprint, CancellationToken cancellationToken) =>
        database.CustomerFiles.AsNoTracking()
            .Where(file => file.Document.Fingerprint == fingerprint)
            .Select(file => (Guid?)file.Id)
            .SingleOrDefaultAsync(cancellationToken);

    public void Add(CustomerFile file) => database.CustomerFiles.Add(file);
}
