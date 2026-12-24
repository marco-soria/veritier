using VeriTier.Application.CustomerFiles;
using VeriTier.Application.RiskScoring;
using VeriTier.Domain;
using VeriTier.Domain.Audit;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Reviews;

namespace VeriTier.Application.Reviews;

/// <summary>What the caller sent. The reason is text, so that a bad one gets its own field code.</summary>
public sealed class StartReviewInput
{
    /// <summary>The version the caller saw.</summary>
    public int? Version { get; init; }

    public string? Reason { get; init; }
}

/// <summary>Sends an approved file back to be checked and submitted again. Domain says whether the user can.</summary>
public sealed class StartFileReview(
    ICustomerFileRepository files, IAssessmentRepository assessments, IReviewRepository reviews, IUnitOfWork unitOfWork, TimeProvider clock)
{
    public async Task<Result<CustomerFileDetails>> ExecuteAsync(
        Actor actor, Guid id, StartReviewInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(input);
        var errors = new List<FieldError>();
        if (input.Version is null)
        {
            errors.Add(new FieldError(ValidatedInput.VersionField, FieldCodes.Required));
        }

        var reason = ClosedList.Parse<ReviewReason>(FileReview.ReasonField, input.Reason);
        if (reason.Failure is InvalidFields invalid)
        {
            errors.AddRange(invalid.Errors);
        }

        if (errors.Count > 0)
        {
            return new InvalidFields(errors);
        }

        // The file comes first: a newer assessment makes its version stale, and the commit notices.
        var file = await files.FindAsync(id, cancellationToken);
        if (file is null)
        {
            return new CustomerFileNotFound();
        }

        var assessed = await assessments.FindLatestAsync(id, cancellationToken);
        var now = clock.GetUtcNow();
        var before = file.Status.ToString();
        // A file without an assessment is a draft, which the rule refuses.
        var started = FileReview.Start(
            Guid.CreateVersion7(now), file, assessed?.Assessment.Id ?? Guid.Empty, input.Version!.Value, reason.Value, actor, now);
        if (started.Failure is not null)
        {
            return started.Failure;
        }

        reviews.Add(started.Value);
        var fact = new AuditFact(
            now, actor, AuditAction.ReviewStarted, nameof(CustomerFile), id, before, file.Status.ToString(),
            EvidenceHash: ReviewEvidence.ComputeHash(started.Value));
        return await files.CommitAsync(unitOfWork, file, fact, cancellationToken);
    }
}
