using Microsoft.EntityFrameworkCore;
using VeriTier.Application.Comparisons;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Screening;

namespace VeriTier.Adapters.Persistence;

internal sealed class ComparisonRepository(VeriTierDbContext database) : IComparisonRepository
{
    public async Task<IReadOnlyList<Guid>> ListWaitingAsync(int listNumber, int count, CancellationToken cancellationToken) =>
        await database.WaitingFor(listNumber).Select(item => item.File.Id).OrderBy(id => id).Take(count).ToListAsync(cancellationToken);

    public Task<int> CountWaitingAsync(int listNumber, CancellationToken cancellationToken) =>
        database.WaitingFor(listNumber).CountAsync(cancellationToken);

    public Task<CustomerFile?> FindApprovedAsync(Guid customerFileId, CancellationToken cancellationToken) =>
        database.CustomerFiles.AsNoTracking()
            .SingleOrDefaultAsync(file => file.Id == customerFileId && file.Status == CustomerFileStatus.Approved, cancellationToken);

    public Task<bool> IsWaitingAsync(Guid customerFileId, Guid assessmentId, int listNumber, CancellationToken cancellationToken) =>
        database.WaitingFor(listNumber)
            .AnyAsync(item => item.File.Id == customerFileId && item.Assessment.Id == assessmentId, cancellationToken);

    public Task<NewestComparison?> FindNewestAsync(Guid assessmentId, CancellationToken cancellationToken) =>
        database.FileComparisons.AsNoTracking()
            .Where(comparison => comparison.RiskAssessmentId == assessmentId)
            .OrderByDescending(comparison => comparison.ListNumber)
            .Select(comparison => new NewestComparison(comparison.Id, comparison.NewHits))
            .FirstOrDefaultAsync(cancellationToken);

    public void Add(FileComparison comparison) => database.FileComparisons.Add(comparison);
}

internal sealed class ComparisonQueries(VeriTierDbContext database) : IComparisonQueries
{
    public async Task<ComparisonStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        var active = await database.ScreeningLists.MaxAsync(list => (int?)list.Number, cancellationToken);
        return active is not { } number
            ? new ComparisonStatus(null, 0, 0)
            : new ComparisonStatus(
                number,
                await database.WaitingFor(number).CountAsync(cancellationToken),
                await database.WithNewHits().CountAsync(cancellationToken));
    }
}
