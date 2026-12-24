using VeriTier.Application.Cases;
using VeriTier.Application.RiskScoring;
using VeriTier.Application.Screening;
using VeriTier.Domain;
using VeriTier.Domain.Audit;
using VeriTier.Domain.Cases;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.RiskScoring;
using VeriTier.Domain.Screening;

namespace VeriTier.Application.CustomerFiles;

/// <summary>
/// Screens a draft or a corrected file against the active list, scores it, submits it and opens a case when it needs one, all in one commit. The
/// caller names the version they saw.
/// </summary>
public sealed class SubmitCustomerFile(
    ICustomerFileRepository files,
    IScreeningListRepository lists,
    IAssessmentRepository assessments,
    IReviewCaseRepository cases,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public async Task<Result<CustomerFileDetails>> ExecuteAsync(
        Actor actor, Guid id, int? version, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (version is null)
        {
            return new InvalidFields(ValidatedInput.VersionField, FieldCodes.Required);
        }

        var file = await files.FindAsync(id, cancellationToken);
        if (file is null)
        {
            return new CustomerFileNotFound();
        }

        if (file.Version != version)
        {
            return new StaleVersion();
        }

        if (!file.IsEditable)
        {
            return new NotADraft();
        }

        var list = await lists.FindActiveAsync(cancellationToken);
        if (list is null)
        {
            return new NoScreeningList();
        }

        // A draft from before this was checked on saving.
        if (!CustomerScreening.CanCompare(file.Person.GivenName, file.Person.FamilyName))
        {
            return ValidatedInput.NothingToCompare();
        }

        // Everything is computed before the commit, which holds the lock of the audit chain.
        var now = clock.GetUtcNow();
        var run = ScreeningRun.Screen(Guid.CreateVersion7(now), file, list, now);
        var assessment = RiskAssessment.Assess(Guid.CreateVersion7(now), file, run, now);
        var before = file.Status.ToString();
        file.Submit(assessment, actor, now);
        assessments.Add(run, assessment);
        var fact = new AuditFact(
            now, actor, AuditAction.CustomerFileSubmitted, nameof(CustomerFile), id, before, file.Status.ToString(),
            run.ListNumber, assessment.PolicyVersion, AssessmentEvidence.ComputeHash(run, assessment));
        if (!ReviewCase.IsNeeded(run, assessment))
        {
            return await files.CommitAsync(unitOfWork, file, fact, cancellationToken);
        }

        var reviewCase = ReviewCase.Open(Guid.CreateVersion7(now), run, assessment, now);
        cases.Add(reviewCase);
        return await files.CommitAsync(unitOfWork, file, fact, cancellationToken, reviewCase.OpenedBy(actor, now));
    }
}
