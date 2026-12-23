using VeriTier.Application.RiskScoring;
using VeriTier.Application.Screening;
using VeriTier.Domain;
using VeriTier.Domain.Audit;
using VeriTier.Domain.Cases;
using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Application.Cases;

/// <summary>What the caller sent. Closed-list values are text, so that a bad one gets its own field code.</summary>
public sealed class FindingsInput
{
    /// <summary>The version the caller saw.</summary>
    public int? Version { get; init; }

    public IReadOnlyList<FindingInput?>? Findings { get; init; }
}

public sealed class FindingInput
{
    public string? Reference { get; init; }

    public string? Finding { get; init; }

    public string? Reason { get; init; }
}

/// <summary>Ends the work on a case with a finding for every hit. Domain derives the outcome.</summary>
public sealed class FinishReviewCase(
    IReviewCaseRepository cases,
    IAssessmentRepository assessments,
    IScreeningListRepository lists,
    IUnitOfWork unitOfWork,
    TimeProvider clock)
{
    public async Task<Result<ReviewCaseState>> ExecuteAsync(
        Actor actor, Guid id, FindingsInput input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(input);
        var findings = Parse(input);
        if (findings.Failure is not null)
        {
            return findings.Failure;
        }

        var reviewCase = await cases.FindAsync(id, cancellationToken);
        if (reviewCase is null)
        {
            return new CaseNotFound();
        }

        var (run, assessment) = await assessments.FindAsync(reviewCase.RiskAssessmentId, cancellationToken)
            ?? throw new InvalidOperationException("The assessment of the case was not found.");
        var list = await lists.FindAsync(run.ScreeningListId, cancellationToken)
            ?? throw new InvalidOperationException("The screening list of the case was not found.");
        var now = clock.GetUtcNow();
        var before = reviewCase.Status.ToString();
        if (reviewCase.Finish(input.Version!.Value, findings.Value, run, assessment, list, actor, now) is { } failure)
        {
            return failure;
        }

        var fact = new AuditFact(
            now, actor, AuditAction.ReviewCaseFinished, nameof(ReviewCase), id, before, reviewCase.Status.ToString(),
            EvidenceHash: ReviewCaseEvidence.ComputeHash(reviewCase));
        return await reviewCase.CommitAsync(unitOfWork, fact, cancellationToken);
    }

    /// <summary>Reports every value that cannot be read at once. Domain checks what they mean.</summary>
    private static Result<List<ReviewCaseFinding>> Parse(FindingsInput input)
    {
        var errors = new List<FieldError>();
        if (input.Version is null)
        {
            errors.Add(new FieldError("version", FieldCodes.Required));
        }

        if (input.Findings is null)
        {
            errors.Add(new FieldError(ReviewCase.FindingsField, FieldCodes.Required));
        }

        var findings = new List<ReviewCaseFinding>();
        foreach (var (position, item) in (input.Findings ?? []).Index())
        {
            if (string.IsNullOrEmpty(item?.Reference))
            {
                errors.Add(new FieldError(ReviewCase.FieldOf(position, "reference"), FieldCodes.Required));
            }

            var finding = Take<HitFinding>(ReviewCase.FieldOf(position, "finding"), item?.Finding);
            var reason = item?.Reason is null
                ? null
                : Take<FalsePositiveReason>(ReviewCase.FieldOf(position, "reason"), item.Reason);
            if (errors.Count == 0)
            {
                findings.Add(new ReviewCaseFinding { Reference = item!.Reference!, Finding = finding!.Value, Reason = reason });
            }
        }

        return errors.Count > 0 ? new InvalidFields(errors) : findings;

        T? Take<T>(string field, string? text)
            where T : struct, Enum
        {
            var parsed = ClosedList.Parse<T>(field, text);
            if (parsed.Failure is null)
            {
                return parsed.Value;
            }

            errors.AddRange(((InvalidFields)parsed.Failure).Errors);
            return null;
        }
    }
}
