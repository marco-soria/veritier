using VeriTier.Domain;
using VeriTier.Domain.Retention;

namespace VeriTier.Application.Retention;

/// <param name="Due">How many files are due now on this basis.</param>
public sealed record RetentionPeriodItem(string Basis, string Status, int Days, int Due);

/// <param name="DueOn">The first day on which it could be erased, in UTC.</param>
public sealed record DueFileItem(Guid Id, string Status, DateOnly DueOn);

/// <param name="Files">The first ones that a run erases.</param>
public sealed record RetentionStatus(
    int PolicyVersion, IReadOnlyList<RetentionPeriodItem> Periods, int Due, IReadOnlyList<DueFileItem> Files, bool IsCleanupPending);

/// <summary>The policy and what is due. Nothing runs in the background: a file is due by comparing its day when somebody reads.</summary>
public sealed class GetRetention(IRetentionQueries queries, IErasedDataCleaner cleaner, TimeProvider clock)
{
    public const int FirstFiles = 10;

    public async Task<RetentionStatus> ExecuteAsync(CancellationToken cancellationToken)
    {
        var now = clock.GetUtcNow();
        var counts = await queries.CountDueByPeriodAsync(now, cancellationToken);
        var files = await queries.ListDueAsync(now, null, FirstFiles, cancellationToken);
        return new RetentionStatus(
            RetentionPolicy.Version,
            [.. RetentionPolicy.Periods.Zip(counts, (period, due) =>
                new RetentionPeriodItem(period.Basis.ToString(), period.Status.ToString(), period.Days, due))],
            counts.Sum(),
            [.. files.Select(file => new DueFileItem(file.Id, file.Status.ToString(), ErasureRule.DueOn(file.Status, file.UpdatedAt)!.Value))],
            await cleaner.IsPendingAsync(cancellationToken));
    }
}
