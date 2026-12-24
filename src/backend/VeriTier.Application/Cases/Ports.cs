using VeriTier.Domain.Cases;

namespace VeriTier.Application.Cases;

/// <summary>Loads and adds whole cases. Changes are saved by <see cref="IUnitOfWork"/>.</summary>
public interface IReviewCaseRepository
{
    Task<ReviewCase?> FindAsync(Guid id, CancellationToken cancellationToken);

    Task<bool> ExistsForAssessmentAsync(Guid assessmentId, CancellationToken cancellationToken);

    void Add(ReviewCase reviewCase);
}

public interface IReviewCaseQueries
{
    Task<IReadOnlyList<ReviewCaseListItem>> ListAsync(
        ReviewCaseCriteria criteria, int count, CancellationToken cancellationToken);

    /// <summary>All that match, wherever the page starts.</summary>
    Task<int> CountAsync(ReviewCaseCriteria criteria, CancellationToken cancellationToken);

    /// <param name="userId">Who is asking, to say what they did. The answer has no user id.</param>
    Task<ReviewCaseDetails?> GetAsync(Guid id, Guid userId, CancellationToken cancellationToken);

    /// <summary>The newest case of the file, or null when it has none.</summary>
    Task<ReviewCaseListItem?> GetLatestOfFileAsync(Guid customerFileId, CancellationToken cancellationToken);
}
