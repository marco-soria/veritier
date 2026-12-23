using Microsoft.EntityFrameworkCore;
using VeriTier.Application.Cases;
using VeriTier.Domain.Cases;

namespace VeriTier.Adapters.Persistence;

internal sealed class ReviewCaseRepository(VeriTierDbContext database) : IReviewCaseRepository
{
    // The findings are owned, so they load with the case.
    public Task<ReviewCase?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        database.ReviewCases.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

    public Task<bool> ExistsForAssessmentAsync(Guid assessmentId, CancellationToken cancellationToken) =>
        database.ReviewCases.AnyAsync(item => item.RiskAssessmentId == assessmentId, cancellationToken);

    public void Add(ReviewCase reviewCase) => database.ReviewCases.Add(reviewCase);
}
