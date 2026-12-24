using VeriTier.Application.Retention;
using VeriTier.Domain.Retention;

namespace VeriTier.Adapters.Persistence;

internal sealed class ClosureRepository(VeriTierDbContext database) : IClosureRepository
{
    public void Add(FileClosure closure) => database.FileClosures.Add(closure);
}
