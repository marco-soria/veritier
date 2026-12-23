using Microsoft.EntityFrameworkCore;
using VeriTier.Application.Screening;
using VeriTier.Domain.Screening;

namespace VeriTier.Adapters.Persistence;

internal sealed class ScreeningListRepository(VeriTierDbContext database) : IScreeningListRepository
{
    public Task<Guid?> FindIdByEditionAsync(string edition, CancellationToken cancellationToken) =>
        database.ScreeningLists.AsNoTracking()
            .Where(list => list.Edition == edition)
            .Select(list => (Guid?)list.Id)
            .SingleOrDefaultAsync(cancellationToken);

    public async Task<int> GetLastNumberAsync(CancellationToken cancellationToken) =>
        await database.ScreeningLists.AsNoTracking().MaxAsync(list => (int?)list.Number, cancellationToken) ?? 0;

    public Task<ScreeningListVersion?> FindActiveAsync(CancellationToken cancellationToken) =>
        database.ScreeningLists.AsNoTracking().OrderByDescending(list => list.Number).FirstOrDefaultAsync(cancellationToken);

    public Task<ScreeningListVersion?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        database.ScreeningLists.AsNoTracking().SingleOrDefaultAsync(list => list.Id == id, cancellationToken);

    public void Add(ScreeningListVersion list) => database.ScreeningLists.Add(list);
}
