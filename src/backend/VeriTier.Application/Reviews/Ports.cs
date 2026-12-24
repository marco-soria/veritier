using VeriTier.Domain.Reviews;

namespace VeriTier.Application.Reviews;

/// <summary>Adds reviews. They are saved by <see cref="IUnitOfWork"/> and never change.</summary>
public interface IReviewRepository
{
    void Add(FileReview review);
}

public interface IReviewQueries
{
    /// <summary>In the order of the next review date.</summary>
    Task<IReadOnlyList<ReviewFileItem>> ListAsync(ReviewCriteria criteria, int count, CancellationToken cancellationToken);

    /// <summary>All that match, wherever the page starts.</summary>
    Task<int> CountAsync(ReviewCriteria criteria, CancellationToken cancellationToken);

    /// <summary>
    /// The earliest next review date of the approved files with the name and the tier of the criteria, whatever the status. Null
    /// when there are none.
    /// </summary>
    Task<DateOnly?> EarliestAsync(ReviewCriteria criteria, CancellationToken cancellationToken);

    /// <summary>Null when there is no such file.</summary>
    /// <param name="userId">Who is asking, to say what they did. The answer has no user id.</param>
    Task<ReviewFacts?> GetFactsAsync(Guid customerFileId, Guid userId, CancellationToken cancellationToken);

    /// <summary>Null when the file is not approved.</summary>
    Task<ListComparison?> GetComparisonAsync(Guid customerFileId, CancellationToken cancellationToken);
}
