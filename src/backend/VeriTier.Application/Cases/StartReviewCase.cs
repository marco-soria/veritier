using VeriTier.Domain;
using VeriTier.Domain.Audit;
using VeriTier.Domain.Cases;

namespace VeriTier.Application.Cases;

/// <summary>Takes an open case. The caller names the version they saw.</summary>
public sealed class StartReviewCase(IReviewCaseRepository cases, IUnitOfWork unitOfWork, TimeProvider clock)
{
    public async Task<Result<ReviewCaseState>> ExecuteAsync(
        Actor actor, Guid id, int? version, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (version is null)
        {
            return new InvalidFields("version", FieldCodes.Required);
        }

        var reviewCase = await cases.FindAsync(id, cancellationToken);
        if (reviewCase is null)
        {
            return new CaseNotFound();
        }

        var now = clock.GetUtcNow();
        var before = reviewCase.Status.ToString();
        if (reviewCase.Start(version.Value, actor, now) is { } failure)
        {
            return failure;
        }

        var fact = new AuditFact(
            now, actor, AuditAction.ReviewCaseStarted, nameof(ReviewCase), id, before, reviewCase.Status.ToString());
        return await reviewCase.CommitAsync(unitOfWork, fact, cancellationToken);
    }
}
