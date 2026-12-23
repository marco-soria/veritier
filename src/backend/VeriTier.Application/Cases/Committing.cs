using VeriTier.Domain;
using VeriTier.Domain.Audit;
using VeriTier.Domain.Cases;

namespace VeriTier.Application.Cases;

internal static class Committing
{
    /// <summary>Whoever opens a case writes this, after the entry of a submission or alone.</summary>
    public static AuditFact OpenedBy(this ReviewCase reviewCase, Actor actor, DateTimeOffset now) => new(
        now, actor, AuditAction.ReviewCaseOpened, nameof(ReviewCase), reviewCase.Id, null, reviewCase.Status.ToString());

    /// <summary>Commits, and gives a request that lost a race the same failure as the check before saving.</summary>
    public static async Task<Result<ReviewCaseState>> CommitAsync(
        this ReviewCase reviewCase, IUnitOfWork unitOfWork, AuditFact fact, CancellationToken cancellationToken) =>
        await unitOfWork.CommitAsync(fact, cancellationToken) switch
        {
            CommitOutcome.Saved => ReviewCaseState.From(reviewCase),
            CommitOutcome.StaleVersion => new StaleVersion(),
            var outcome => throw new InvalidOperationException($"Unknown commit outcome {outcome}."),
        };
}
