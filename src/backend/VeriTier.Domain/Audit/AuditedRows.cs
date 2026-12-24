using VeriTier.Domain.Cases;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Decisions;
using VeriTier.Domain.Retention;
using VeriTier.Domain.Reviews;
using VeriTier.Domain.RiskScoring;
using VeriTier.Domain.Screening;

namespace VeriTier.Domain.Audit;

// What the check keeps of each row. The hashes are computed when the row is read, so that the rest of it can be let go: the
// api has 512 MiB, and the whole rows of 20,000 files took most of it (ADR-0018).

public sealed class AuditedEntry
{
    private static readonly Dictionary<string, string> _states =
        Enum.GetNames<CustomerFileStatus>().Concat(Enum.GetNames<ReviewCaseStatus>()).Distinct().ToDictionary(name => name, StringComparer.Ordinal);

    public required long Sequence { get; init; }

    public required DateTimeOffset Time { get; init; }

    public required Guid ActorId { get; init; }

    /// <summary>Null when this release does not know it.</summary>
    public required AuditAction? Action { get; init; }

    public required AuditSubject? Subject { get; init; }

    public required Guid EntityId { get; init; }

    public required string? StateAfter { get; init; }

    public required Digest? Evidence { get; init; }

    public required Digest PreviousHash { get; init; }

    public required Digest Hash { get; init; }

    /// <summary>The stored hash is the one of the stored fields.</summary>
    public required bool IsIntact { get; init; }

    public static AuditedEntry From(StoredAuditEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return new AuditedEntry
        {
            Sequence = entry.Sequence,
            Time = entry.Time,
            ActorId = entry.ActorId,
            Action = entry.KnownAction,
            Subject = entry.Subject,
            EntityId = entry.EntityId,
            // One text for all the entries that have it.
            StateAfter = entry.StateAfter is null ? null : _states.GetValueOrDefault(entry.StateAfter, entry.StateAfter),
            Evidence = entry.EvidenceHash is null ? null : Digest.From(entry.EvidenceHash),
            PreviousHash = Digest.From(entry.PreviousHash),
            Hash = Digest.From(entry.Hash),
            IsIntact = entry.ComputeHash().AsSpan().SequenceEqual(entry.Hash),
        };
    }
}

/// <summary>Not the aggregate, which would load the personal values.</summary>
public sealed class AuditedFile
{
    public required Guid Id { get; init; }

    public required CustomerFileStatus Status { get; init; }

    public required DueDiligenceTier? Tier { get; init; }

    public required int? Points { get; init; }

    /// <summary>There is a personal or declared value.</summary>
    public required bool HasData { get; init; }

    /// <summary>The period until the erasure runs from it.</summary>
    public required DateTimeOffset UpdatedAt { get; init; }

    public required Guid? SubmittedBy { get; init; }

    public required DateTimeOffset? SubmittedAt { get; init; }

    public required DateOnly? NextReviewOn { get; init; }

    public required IReadOnlyCollection<Guid> Preparers { get; init; }
}

public sealed class AuditedAssessment
{
    public required Guid Id { get; init; }

    public required Guid CustomerFileId { get; init; }

    public required Guid ScreeningRunId { get; init; }

    public required DueDiligenceTier Tier { get; init; }

    public required int Points { get; init; }

    /// <summary>Null without its run, which is unreadable or missing.</summary>
    public required AuditedRun? Run { get; init; }

    public static AuditedAssessment From(ScreeningRun? run, RiskAssessment assessment)
    {
        ArgumentNullException.ThrowIfNull(assessment);
        return new AuditedAssessment
        {
            Id = assessment.Id,
            CustomerFileId = assessment.CustomerFileId,
            ScreeningRunId = assessment.ScreeningRunId,
            Tier = assessment.Tier,
            Points = assessment.Points,
            Run = run is null ? null : new AuditedRun(
                run.ScreeningListId, Digest.From(AssessmentEvidence.ComputeHash(run, assessment)), ReviewCase.IsNeeded(run, assessment)),
        };
    }
}

/// <summary>What only a run and its assessment say together.</summary>
public sealed record AuditedRun(Guid ScreeningListId, Digest Evidence, bool NeedsCase);

public sealed class AuditedCase
{
    public required Guid Id { get; init; }

    public required Guid CustomerFileId { get; init; }

    public required Guid RiskAssessmentId { get; init; }

    public required ReviewCaseStatus Status { get; init; }

    public required DateTimeOffset OpenedAt { get; init; }

    public required Guid? StartedBy { get; init; }

    public required DateTimeOffset? StartedAt { get; init; }

    public required Guid? FinishedBy { get; init; }

    public required DateTimeOffset? FinishedAt { get; init; }

    public required ReviewOutcome? Outcome { get; init; }

    public required Digest Evidence { get; init; }

    public static AuditedCase From(ReviewCase item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new AuditedCase
        {
            Id = item.Id,
            CustomerFileId = item.CustomerFileId,
            RiskAssessmentId = item.RiskAssessmentId,
            Status = item.Status,
            OpenedAt = item.OpenedAt,
            StartedBy = item.StartedBy,
            StartedAt = item.StartedAt,
            FinishedBy = item.FinishedBy,
            FinishedAt = item.FinishedAt,
            Outcome = item.Outcome,
            Evidence = Digest.From(ReviewCaseEvidence.ComputeHash(item)),
        };
    }
}

public sealed class AuditedDecision
{
    public required Guid CustomerFileId { get; init; }

    public required Guid RiskAssessmentId { get; init; }

    public required DecisionKind Kind { get; init; }

    public required Guid DecidedBy { get; init; }

    public required DateTimeOffset DecidedAt { get; init; }

    public required DateOnly? NextReviewOn { get; init; }

    public required Digest Evidence { get; init; }

    public static AuditedDecision From(CustomerFileDecision decision)
    {
        ArgumentNullException.ThrowIfNull(decision);
        return new AuditedDecision
        {
            CustomerFileId = decision.CustomerFileId,
            RiskAssessmentId = decision.RiskAssessmentId,
            Kind = decision.Kind,
            DecidedBy = decision.DecidedBy,
            DecidedAt = decision.DecidedAt,
            NextReviewOn = decision.NextReviewOn,
            Evidence = Digest.From(DecisionEvidence.ComputeHash(decision)),
        };
    }
}

public sealed class AuditedReview
{
    public required Guid CustomerFileId { get; init; }

    public required Guid RiskAssessmentId { get; init; }

    public required Guid StartedBy { get; init; }

    public required DateTimeOffset StartedAt { get; init; }

    public required Digest Evidence { get; init; }

    public static AuditedReview From(FileReview review)
    {
        ArgumentNullException.ThrowIfNull(review);
        return new AuditedReview
        {
            CustomerFileId = review.CustomerFileId,
            RiskAssessmentId = review.RiskAssessmentId,
            StartedBy = review.StartedBy,
            StartedAt = review.StartedAt,
            Evidence = Digest.From(ReviewEvidence.ComputeHash(review)),
        };
    }
}

public sealed class AuditedClosure
{
    public required Guid CustomerFileId { get; init; }

    public required Guid ClosedBy { get; init; }

    public required DateTimeOffset ClosedAt { get; init; }

    public required Digest Evidence { get; init; }

    public static AuditedClosure From(FileClosure closure)
    {
        ArgumentNullException.ThrowIfNull(closure);
        return new AuditedClosure
        {
            CustomerFileId = closure.CustomerFileId,
            ClosedBy = closure.ClosedBy,
            ClosedAt = closure.ClosedAt,
            Evidence = Digest.From(ClosureEvidence.ComputeHash(closure)),
        };
    }
}

public sealed class AuditedErasure
{
    public required Guid CustomerFileId { get; init; }

    public required Guid ErasedBy { get; init; }

    public required DateTimeOffset ErasedAt { get; init; }

    public required int Assessments { get; init; }

    public required int Decisions { get; init; }

    public required int Reviews { get; init; }

    public required int Comparisons { get; init; }

    public required IReadOnlyList<Guid> CaseIds { get; init; }

    public required Digest Evidence { get; init; }

    public static AuditedErasure From(FileErasure erasure)
    {
        ArgumentNullException.ThrowIfNull(erasure);
        return new AuditedErasure
        {
            CustomerFileId = erasure.CustomerFileId,
            ErasedBy = erasure.ErasedBy,
            ErasedAt = erasure.ErasedAt,
            Assessments = erasure.Assessments,
            Decisions = erasure.Decisions,
            Reviews = erasure.Reviews,
            Comparisons = erasure.Comparisons,
            CaseIds = [.. erasure.CaseIds],
            Evidence = Digest.From(ErasureEvidence.ComputeHash(erasure)),
        };
    }
}

public sealed class AuditedComparison
{
    public required Guid CustomerFileId { get; init; }

    public required Guid RiskAssessmentId { get; init; }

    public required Guid ScreeningListId { get; init; }

    public required Guid ComparedBy { get; init; }

    public required DateTimeOffset ComparedAt { get; init; }

    public required Digest Evidence { get; init; }

    public static AuditedComparison From(FileComparison comparison)
    {
        ArgumentNullException.ThrowIfNull(comparison);
        return new AuditedComparison
        {
            CustomerFileId = comparison.CustomerFileId,
            RiskAssessmentId = comparison.RiskAssessmentId,
            ScreeningListId = comparison.ScreeningListId,
            ComparedBy = comparison.ComparedBy,
            ComparedAt = comparison.ComparedAt,
            Evidence = Digest.From(ComparisonEvidence.ComputeHash(comparison)),
        };
    }
}
