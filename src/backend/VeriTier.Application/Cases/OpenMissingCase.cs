using VeriTier.Application.RiskScoring;
using VeriTier.Domain;
using VeriTier.Domain.Cases;

namespace VeriTier.Application.Cases;

public enum MissingCase
{
    NotNeeded,
    AlreadyThere,
    Opened,
}

/// <summary>
/// Opens the case of a file that was submitted by a release without cases (ADR-0016). It happens at the real time and in
/// the name of the system.
/// </summary>
public sealed class OpenMissingCase(
    IAssessmentRepository assessments, IReviewCaseRepository cases, IUnitOfWork unitOfWork, TimeProvider clock)
{
    /// <summary>No account has this id, and it is not one of the demo users.</summary>
    public static Actor SystemUser { get; } = new(new Guid("00000000-0000-4000-8000-0000000000e1"), []);

    /// <param name="dryRun">Says what would happen and writes nothing.</param>
    public async Task<Result<MissingCase>> ExecuteAsync(Guid customerFileId, bool dryRun, CancellationToken cancellationToken)
    {
        if (await assessments.FindLatestAsync(customerFileId, cancellationToken) is not var (run, assessment))
        {
            return new AssessmentNotFound();
        }

        if (!ReviewCase.IsNeeded(run, assessment))
        {
            return MissingCase.NotNeeded;
        }

        if (await cases.ExistsForAssessmentAsync(assessment.Id, cancellationToken))
        {
            return MissingCase.AlreadyThere;
        }

        if (dryRun)
        {
            return MissingCase.Opened;
        }

        var now = clock.GetUtcNow();
        var reviewCase = ReviewCase.Open(Guid.CreateVersion7(now), run, assessment, now);
        cases.Add(reviewCase);
        return await unitOfWork.CommitAsync(reviewCase.OpenedBy(SystemUser, now), cancellationToken) switch
        {
            CommitOutcome.Saved => MissingCase.Opened,
            // Another process opened it after the check.
            CommitOutcome.DuplicateCase => MissingCase.AlreadyThere,
            var outcome => throw new InvalidOperationException($"Unknown commit outcome {outcome}."),
        };
    }
}
