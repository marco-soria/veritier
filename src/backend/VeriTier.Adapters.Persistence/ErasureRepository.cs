using Microsoft.EntityFrameworkCore;
using VeriTier.Application;
using VeriTier.Application.Retention;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Retention;

namespace VeriTier.Adapters.Persistence;

internal sealed class ErasureRepository(VeriTierDbContext database) : IErasureRepository
{
    public Task<CustomerFile?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        database.CustomerFiles.SingleOrDefaultAsync(file => file.Id == id, cancellationToken);

    // Loaded with the rows that they own, so that one commit removes all of them. EF Core orders it by the foreign keys.
    public async Task RemoveRowsAsync(Guid customerFileId, CancellationToken cancellationToken)
    {
        database.RemoveRange(await database.FileClosures.Where(item => item.CustomerFileId == customerFileId).ToListAsync(cancellationToken));
        database.RemoveRange(await database.FileComparisons.Where(item => item.CustomerFileId == customerFileId).ToListAsync(cancellationToken));
        database.RemoveRange(await database.FileReviews.Where(item => item.CustomerFileId == customerFileId).ToListAsync(cancellationToken));
        database.RemoveRange(await database.CustomerFileDecisions.Where(item => item.CustomerFileId == customerFileId).ToListAsync(cancellationToken));
        database.RemoveRange(await database.ReviewCases.Where(item => item.CustomerFileId == customerFileId).ToListAsync(cancellationToken));
        database.RemoveRange(await database.RiskAssessments.Where(item => item.CustomerFileId == customerFileId).ToListAsync(cancellationToken));
        database.RemoveRange(await database.ScreeningRuns.Where(item => item.CustomerFileId == customerFileId).ToListAsync(cancellationToken));
    }

    public void Add(FileErasure erasure) => database.FileErasures.Add(erasure);

    public async Task<bool> IsLastEntryAsync(IReadOnlyCollection<Guid> subjects, long sequence, CancellationToken cancellationToken) =>
        !await database.AuditEntries.AnyAsync(entry => subjects.Contains(entry.EntityId) && entry.Sequence > sequence, cancellationToken);
}

internal sealed class RetentionQueries(VeriTierDbContext database) : IRetentionQueries
{
    public async Task<IReadOnlyList<DueFile>> ListDueAsync(
        DateTimeOffset now, TimeCursor? after, int count, CancellationToken cancellationToken)
    {
        var files = Due(now);
        if (after is var (time, id))
        {
            files = files.Where(file => file.UpdatedAt > time || (file.UpdatedAt == time && file.Id > id));
        }

        return await files.OrderBy(file => file.UpdatedAt).ThenBy(file => file.Id).Take(count)
            .Select(file => new DueFile(file.Id, file.Status, file.UpdatedAt)).ToListAsync(cancellationToken);
    }

    public Task<int> CountDueAsync(DateTimeOffset now, CancellationToken cancellationToken) => Due(now).CountAsync(cancellationToken);

    public async Task<IReadOnlyList<int>> CountDueByPeriodAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var counts = await Due(now).GroupBy(file => file.Status).Select(group => new { group.Key, Count = group.Count() })
            .ToDictionaryAsync(item => item.Key, item => item.Count, cancellationToken);
        return [.. RetentionPolicy.Periods.Select(period => counts.GetValueOrDefault(period.Status))];
    }

    /// <summary>One branch for each period of the policy.</summary>
    private IQueryable<CustomerFile> Due(DateTimeOffset now) => RetentionPolicy.Periods
        .Select(period =>
        {
            var (status, end) = (period.Status, ErasureRule.EndOfUpdates(period, now));
            return database.CustomerFiles.AsNoTracking().Where(file => file.Status == status && file.UpdatedAt < end);
        })
        .Aggregate((all, next) => all.Concat(next));
}
