using VeriTier.Application.Reviews;
using VeriTier.Domain.Reviews;

namespace VeriTier.Adapters.Persistence;

internal sealed class ReviewRepository(VeriTierDbContext database) : IReviewRepository
{
    public void Add(FileReview review) => database.FileReviews.Add(review);
}
