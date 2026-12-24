namespace VeriTier.Domain.Audit;

// Sent by name, in the order in which the page shows them.
public enum AuditCheckGroup
{
    StoredValues,
    Chain,
    Assessments,
    Cases,
    Decisions,
    Reviews,
    Comparisons,
    Closures,
    Erasures,
    FileStates,
    Preparers,
    FourEyes,

    /// <summary>Only when a kept head was given.</summary>
    Head,
}

/// <summary>What a failure is about, so that the page can link to it.</summary>
public enum AuditSubject
{
    CustomerFile,
    ReviewCase,
    ScreeningListVersion,
}

/// <summary>Stable: the SPA owns the wording, and <c>docs/adr/0018-checking-the-audit-trail.md</c> lists them.</summary>
public static class AuditFailureCodes
{
    public const string UnreadableValue = "unreadable_value";

    public const string ChainBroken = "chain_broken";
    public const string EntryChanged = "entry_changed";
    public const string UnexpectedEvidence = "unexpected_evidence";

    public const string RunMissing = "run_missing";
    public const string ListMissing = "list_missing";
    public const string AssessmentChanged = "assessment_changed";
    public const string SubmissionUnmatched = "submission_unmatched";
    public const string TierCopyDiffers = "tier_copy_differs";

    public const string AssessmentMissing = "assessment_missing";
    public const string CaseMissing = "case_missing";
    public const string CaseNotNeeded = "case_not_needed";
    public const string CaseMoved = "case_moved";
    public const string CaseDeleted = "case_deleted";
    public const string CaseChanged = "case_changed";
    public const string CaseEndUnmatched = "case_end_unmatched";
    public const string CaseStateDiffers = "case_state_differs";
    public const string CaseOpeningDiffers = "case_opening_differs";
    public const string CaseStartDiffers = "case_start_differs";
    public const string CaseEndDiffers = "case_end_differs";
    public const string CaseOutcomeDiffers = "case_outcome_differs";

    public const string DecisionChanged = "decision_changed";
    public const string DecisionUnmatched = "decision_unmatched";
    public const string DeciderDiffers = "decider_differs";

    public const string ReviewChanged = "review_changed";
    public const string ReviewUnmatched = "review_unmatched";
    public const string StarterDiffers = "starter_differs";

    public const string ComparisonChanged = "comparison_changed";
    public const string ComparisonUnmatched = "comparison_unmatched";
    public const string ComparerDiffers = "comparer_differs";

    public const string ClosureChanged = "closure_changed";
    public const string ClosureUnmatched = "closure_unmatched";
    public const string CloserDiffers = "closer_differs";

    public const string ErasureChanged = "erasure_changed";
    public const string ErasureUnmatched = "erasure_unmatched";
    public const string EraserDiffers = "eraser_differs";
    public const string ErasureCountsDiffer = "erasure_counts_differ";
    public const string ErasedRowsLeft = "erased_rows_left";
    public const string ErasedValuesLeft = "erased_values_left";
    public const string ErasureMissing = "erasure_missing";

    public const string FileMissing = "file_missing";
    public const string FileStateDiffers = "file_state_differs";
    public const string NextReviewDiffers = "next_review_differs";
    public const string UpdateTimeDiffers = "update_time_differs";

    public const string PreparersDiffer = "preparers_differ";
    public const string SubmissionDiffers = "submission_differs";

    public const string FourEyesBroken = "four_eyes_broken";
    public const string FourEyesUnproven = "four_eyes_unproven";

    public const string HeadChanged = "head_changed";
    public const string HeadMissing = "head_missing";
}

/// <summary>It never holds a value of the customer: a code, and where to look.</summary>
/// <param name="Sequence">The audit entry that it is about, when there is one.</param>
public sealed record AuditFailure(
    AuditCheckGroup Group, string Code, long? Sequence = null, AuditSubject? Subject = null, Guid? SubjectId = null);

/// <param name="NotChecked">How many rows the group could not check, because something that they need is missing or unreadable.</param>
public sealed record AuditGroupResult(AuditCheckGroup Group, int Failures, int NotChecked);

public sealed class AuditCheckResult(IReadOnlyList<AuditGroupResult> groups, IReadOnlyList<AuditFailure> failures)
{
    public IReadOnlyList<AuditGroupResult> Groups { get; } = groups;

    public IReadOnlyList<AuditFailure> Failures { get; } = failures;
}

public enum AuditedRow
{
    AuditEntry,
    CustomerFile,
    ScreeningRun,
    RiskAssessment,
    ReviewCase,
    Decision,
    Review,
    Comparison,
    Closure,
    Erasure,
    ScreeningList,
}

/// <summary>A row with a value outside its closed list, or a time out of range.</summary>
/// <param name="Sequence">Of an audit entry.</param>
/// <param name="Id">Of the row. Of an audit entry, what the entry is about.</param>
/// <param name="CustomerFileId">The file that the row belongs to, when it says so.</param>
/// <param name="IsLeftOut">The check needs the value, so the row is not among the ones it reads.</param>
public sealed record UnreadableRow(AuditedRow Row, long? Sequence, Guid Id, Guid? CustomerFileId, bool IsLeftOut);

/// <summary>One moment of the database, each row reduced to what the check compares.</summary>
public sealed class AuditSnapshot
{
    /// <summary>In the order of the sequence.</summary>
    public required IReadOnlyList<AuditedEntry> Entries { get; init; }

    public required IReadOnlyList<AuditedFile> Files { get; init; }

    public required IReadOnlyList<AuditedAssessment> Assessments { get; init; }

    public required IReadOnlyList<AuditedCase> Cases { get; init; }

    public required IReadOnlyList<AuditedDecision> Decisions { get; init; }

    public required IReadOnlyList<AuditedReview> Reviews { get; init; }

    public required IReadOnlyList<AuditedComparison> Comparisons { get; init; }

    public required IReadOnlyList<AuditedClosure> Closures { get; init; }

    public required IReadOnlyList<AuditedErasure> Erasures { get; init; }

    /// <summary>Of each screening run of a file that has the record of an erasure. The runs of the others are in their assessments.</summary>
    public required IReadOnlyList<Guid> ErasedFilesWithRuns { get; init; }

    public required IReadOnlySet<Guid> ListIds { get; init; }

    public required IReadOnlyList<UnreadableRow> Unreadable { get; init; }

    /// <summary>Only the rows of one file and the entries about it and its cases, so an entry does not follow the one before it.</summary>
    public bool IsOfOneFile { get; init; }
}

/// <summary>The last entry at some moment. Kept outside the system, it proves later that the entry is still in place.</summary>
public sealed record AuditHead(long Sequence, Digest Hash);
