using VeriTier.Domain;

namespace VeriTier.Application.CustomerFiles;

public sealed class GetCustomerFile(ICustomerFileQueries queries)
{
    public async Task<Result<CustomerFileDetails>> ExecuteAsync(Guid id, CancellationToken cancellationToken)
    {
        var file = await queries.GetAsync(id, cancellationToken);
        return file is null ? new CustomerFileNotFound() : file;
    }
}
