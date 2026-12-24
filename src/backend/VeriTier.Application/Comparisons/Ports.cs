using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Screening;

namespace VeriTier.Application.Comparisons;

/// <summary>Adds comparisons. They are saved by <see cref="IUnitOfWork"/> and never change.</summary>
public interface IComparisonRepository
{
    /// <summary>
    /// Approved files whose newest assessment used an older list and was not compared with this version yet. By id, so that every
    /// request goes on where the last one stopped.
    /// </summary>
    Task<IReadOnlyList<Guid>> ListWaitingAsync(int listNumber, int count, CancellationToken cancellationToken);

    Task<int> CountWaitingAsync(int listNumber, CancellationToken cancellationToken);

    /// <summary>Only for reading. Null when the file is not approved any more.</summary>
    Task<CustomerFile?> FindApprovedAsync(Guid customerFileId, CancellationToken cancellationToken);

    /// <summary>
    /// Reads the database: the file is approved, this is its newest assessment, and nobody compared it with this list version.
    /// </summary>
    Task<bool> IsWaitingAsync(Guid customerFileId, Guid assessmentId, int listNumber, CancellationToken cancellationToken);

    /// <summary>Reads the database: the comparison of an assessment with the newest list version, or null when there is none.</summary>
    Task<NewestComparison?> FindNewestAsync(Guid assessmentId, CancellationToken cancellationToken);

    void Add(FileComparison comparison);
}

public sealed record NewestComparison(Guid Id, int NewHits);

public interface IComparisonQueries
{
    Task<ComparisonStatus> GetStatusAsync(CancellationToken cancellationToken);
}

/// <summary>Two numbers about the approved files. They are not parts of one total: a file can be in both.</summary>
/// <param name="ListNumber">The active list version. Null before the first one.</param>
/// <param name="NotCompared">Approved files that were not compared with it.</param>
/// <param name="WithNewHits">Approved files whose newest comparison has new hits, whatever its list version.</param>
public sealed record ComparisonStatus(int? ListNumber, int NotCompared, int WithNewHits);
