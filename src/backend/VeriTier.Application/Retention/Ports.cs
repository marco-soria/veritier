using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Retention;

namespace VeriTier.Application.Retention;

/// <summary>Adds closings. They are saved by <see cref="IUnitOfWork"/> and never change; only an erasure removes them.</summary>
public interface IClosureRepository
{
    void Add(FileClosure closure);
}

/// <summary>The only port that removes rows. <see cref="IUnitOfWork"/> saves what it marked, with the entry of the erasure.</summary>
public interface IErasureRepository
{
    Task<CustomerFile?> FindAsync(Guid id, CancellationToken cancellationToken);

    /// <summary>Marks every row that describes the customer as removed: all but the file, its preparers and the audit entries.</summary>
    Task RemoveRowsAsync(Guid customerFileId, CancellationToken cancellationToken);

    void Add(FileErasure erasure);

    /// <summary>Whether the last entry about any of these is still this one. For the condition of a commit.</summary>
    Task<bool> IsLastEntryAsync(IReadOnlyCollection<Guid> subjects, long sequence, CancellationToken cancellationToken);
}

/// <summary>
/// Removes what the database still has of deleted values: dead rows, their index entries and the statistics of the planner. Not in a
/// transaction, and a failure never undoes or fails an erasure.
/// </summary>
public interface IErasedDataCleaner
{
    /// <summary>Whether something was erased after the last cleanup that finished.</summary>
    Task<bool> IsPendingAsync(CancellationToken cancellationToken);

    /// <summary>Logs a failure without values and returns. It has its own time limit, because the caller may be gone.</summary>
    /// <param name="hasErased">False looks first whether an earlier cleanup did not finish.</param>
    Task CleanIfPendingAsync(bool hasErased);
}

public interface IRetentionQueries
{
    /// <summary>The files whose period is over, the longest without a change first.</summary>
    Task<IReadOnlyList<DueFile>> ListDueAsync(DateTimeOffset now, TimeCursor? after, int count, CancellationToken cancellationToken);

    Task<int> CountDueAsync(DateTimeOffset now, CancellationToken cancellationToken);

    /// <summary>In the order of the periods of the policy.</summary>
    Task<IReadOnlyList<int>> CountDueByPeriodAsync(DateTimeOffset now, CancellationToken cancellationToken);
}

/// <summary>Never a name: whoever erases does not need it.</summary>
public sealed record DueFile(Guid Id, CustomerFileStatus Status, DateTimeOffset UpdatedAt);
