using VeriTier.Domain.RiskScoring;
using VeriTier.Domain.Screening;

namespace VeriTier.Domain.Cases;

// Stored and sent by name: renaming a member needs a data migration.

public enum ReviewCaseStatus
{
    Open,
    InProgress,
    Dismissed,
    Escalated,

    // Known since this release and written by the next one (VT-D-084).
    Approved,
    Rejected,
}

/// <summary>How the work on a case ended. The status can move on after it; the outcome cannot.</summary>
public enum ReviewOutcome
{
    /// <summary>Nothing is left to decide.</summary>
    Dismissed,

    /// <summary>A reviewer decides.</summary>
    Escalated,
}

public enum HitFinding
{
    /// <summary>The entry is another person.</summary>
    FalsePositive,

    /// <summary>The entry is the customer.</summary>
    ConfirmedMatch,

    Unclear,
}

/// <summary>Why the entry is another person. A closed list, because free text can hold personal data (ADR-0016).</summary>
public enum FalsePositiveReason
{
    DifferentName,
    DifferentDateOfBirth,
    DifferentNationality,
}

/// <summary>
/// The review of one assessment that has a hit or an Enhanced tier (ADR-0016). It never changes the tier. It holds references
/// to the hits and never a name.
/// </summary>
public sealed class ReviewCase
{
    /// <summary>The name that the caller uses in the request body.</summary>
    public const string FindingsField = "findings";

    private readonly List<ReviewCaseFinding> _findings = [];

    private ReviewCase()
    {
    }

    public Guid Id { get; private init; }

    public Guid CustomerFileId { get; private init; }

    public Guid RiskAssessmentId { get; private init; }

    public ReviewCaseStatus Status { get; private set; }

    /// <summary>Goes up by one with every transition, which names the version that its author saw.</summary>
    public int Version { get; private set; }

    public DateTimeOffset OpenedAt { get; private init; }

    public Guid? StartedBy { get; private set; }

    public DateTimeOffset? StartedAt { get; private set; }

    public Guid? FinishedBy { get; private set; }

    public DateTimeOffset? FinishedAt { get; private set; }

    /// <summary>Set once, when the case is finished. It is not derived again: the rule can change later.</summary>
    public ReviewOutcome? Outcome { get; private set; }

    /// <summary>One for each hit once the case is finished, and none before.</summary>
    public IReadOnlyCollection<ReviewCaseFinding> Findings => _findings;

    public static bool IsNeeded(ScreeningRun run, RiskAssessment assessment)
    {
        CheckTogether(run, assessment);
        return run.Hits.Count > 0 || assessment.Tier == DueDiligenceTier.Enhanced;
    }

    /// <exception cref="InvalidOperationException">The assessment needs no case: the caller did not check it.</exception>
    public static ReviewCase Open(Guid id, ScreeningRun run, RiskAssessment assessment, DateTimeOffset now) =>
        IsNeeded(run, assessment)
            ? new ReviewCase
            {
                Id = id,
                CustomerFileId = assessment.CustomerFileId,
                RiskAssessmentId = assessment.Id,
                Status = ReviewCaseStatus.Open,
                Version = 1,
                OpenedAt = StoredTime.Cut(now),
            }
            : throw new InvalidOperationException("The assessment does not need a case.");

    /// <summary>True for whoever started or finished the case. They cannot decide on it (ADR-0004).</summary>
    public bool HasWorked(Guid userId) => StartedBy == userId || FinishedBy == userId;

    /// <returns>Null when the case was started.</returns>
    public Failure? Start(int version, Actor actor, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (version != Version)
        {
            return new StaleVersion();
        }

        if (Status != ReviewCaseStatus.Open)
        {
            return new CaseNotOpen();
        }

        Status = ReviewCaseStatus.InProgress;
        StartedBy = actor.UserId;
        StartedAt = StoredTime.Cut(now);
        Version++;
        return null;
    }

    /// <summary>Records what each hit is and derives the outcome. The caller cannot choose it.</summary>
    /// <param name="findings">One for each hit of the run. The fields of a failure name them by their position.</param>
    /// <param name="list">The list version of the run: a reason must fit what the entry says.</param>
    /// <returns>Null when the case was finished.</returns>
    /// <exception cref="InvalidOperationException">The run, the assessment or the list is not the one of the case.</exception>
    public Failure? Finish(
        int version,
        IReadOnlyList<ReviewCaseFinding> findings,
        ScreeningRun run,
        RiskAssessment assessment,
        ScreeningListVersion list,
        Actor actor,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(findings);
        ArgumentNullException.ThrowIfNull(list);
        ArgumentNullException.ThrowIfNull(actor);
        CheckTogether(run, assessment);
        if (assessment.Id != RiskAssessmentId || run.ScreeningListId != list.Id)
        {
            throw new InvalidOperationException("The assessment or the list is not the one of the case.");
        }

        if (version != Version)
        {
            return new StaleVersion();
        }

        if (Status != ReviewCaseStatus.InProgress)
        {
            return new CaseNotInProgress();
        }

        var errors = Check(findings, run, list);
        if (errors.Count > 0)
        {
            return new InvalidFields(errors);
        }

        _findings.AddRange(findings);
        Outcome = assessment.Tier != DueDiligenceTier.Enhanced
            && findings.All(finding => finding.Finding == HitFinding.FalsePositive)
                ? ReviewOutcome.Dismissed
                : ReviewOutcome.Escalated;
        Status = Outcome == ReviewOutcome.Dismissed ? ReviewCaseStatus.Dismissed : ReviewCaseStatus.Escalated;
        FinishedBy = actor.UserId;
        FinishedAt = StoredTime.Cut(now);
        Version++;
        return null;
    }

    public static string FieldOf(int position, string name) => $"{FindingsField}[{position}].{name}";

    private static List<FieldError> Check(
        IReadOnlyList<ReviewCaseFinding> findings, ScreeningRun run, ScreeningListVersion list)
    {
        var errors = new List<FieldError>();
        var missing = run.Hits.ToDictionary(hit => hit.Reference, StringComparer.Ordinal);
        foreach (var (position, finding) in findings.Index())
        {
            // Unknown or repeated. The code does not say which, and the value is not repeated.
            if (!missing.Remove(finding.Reference, out var hit))
            {
                errors.Add(new FieldError(FieldOf(position, "reference"), FieldCodes.Invalid));
                continue;
            }

            var entry = list.Entries.Single(entry => entry.Reference == hit.Reference);
            var code = (finding.Finding, finding.Reason) switch
            {
                (HitFinding.FalsePositive, null) => FieldCodes.Required,
                (HitFinding.FalsePositive, FalsePositiveReason.DifferentName) => CheckDifference(true, hit.SameName),
                (HitFinding.FalsePositive, FalsePositiveReason.DifferentDateOfBirth) =>
                    CheckDifference(entry.DateOfBirth is not null, hit.SameDateOfBirth),
                (HitFinding.FalsePositive, FalsePositiveReason.DifferentNationality) =>
                    CheckDifference(entry.Nationalities.Count > 0, hit.SameNationality),
                (not HitFinding.FalsePositive, null) => null,
                _ => FieldCodes.Invalid,
            };
            if (code is not null)
            {
                errors.Add(new FieldError(FieldOf(position, "reason"), code));
            }
        }

        if (missing.Count > 0)
        {
            errors.Add(new FieldError(FindingsField, FieldCodes.Required));
        }

        return errors;
    }

    private static string? CheckDifference(bool isOnTheList, bool isSame) =>
        !isOnTheList ? FieldCodes.NotOnTheList : isSame ? FieldCodes.SameValue : null;

    private static void CheckTogether(ScreeningRun run, RiskAssessment assessment)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(assessment);
        if (assessment.ScreeningRunId != run.Id)
        {
            throw new InvalidOperationException("The assessment belongs to another screening run.");
        }
    }
}

/// <summary>What one hit is.</summary>
public sealed class ReviewCaseFinding
{
    public required string Reference { get; init; }

    public required HitFinding Finding { get; init; }

    /// <summary>Only for a false positive, which must have one.</summary>
    public required FalsePositiveReason? Reason { get; init; }
}
