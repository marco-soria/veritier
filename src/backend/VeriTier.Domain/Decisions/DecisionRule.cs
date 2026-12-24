using VeriTier.Domain.Cases;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.RiskScoring;
using VeriTier.Domain.Screening;

namespace VeriTier.Domain.Decisions;

// Classes, not records: a record's ToString() prints every member, and these lead to personal values.

/// <summary>All that a decision depends on, apart from the user.</summary>
public sealed class DecisionBasis
{
    /// <param name="assessed">The newest assessment with its run and the list version of that run. Null in a draft.</param>
    /// <param name="cases">Every case of the file, the ones of earlier submissions too.</param>
    /// <exception cref="InvalidOperationException">The parts do not belong together.</exception>
    public DecisionBasis(
        CustomerFile file,
        (ScreeningRun Run, RiskAssessment Assessment, ScreeningListVersion List)? assessed,
        IReadOnlyList<ReviewCase> cases)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(cases);
        if ((assessed is var (run, assessment, list)
                && (assessment.CustomerFileId != file.Id || assessment.ScreeningRunId != run.Id || run.ScreeningListId != list.Id))
            || cases.Any(item => item.CustomerFileId != file.Id))
        {
            throw new InvalidOperationException("The assessment, the list or a case is not one of the customer file.");
        }

        (File, Run, Assessment, List, Cases) = (file, assessed?.Run, assessed?.Assessment, assessed?.List, cases);
    }

    public CustomerFile File { get; }

    public ScreeningRun? Run { get; }

    public RiskAssessment? Assessment { get; }

    public ScreeningListVersion? List { get; }

    public IReadOnlyList<ReviewCase> Cases { get; }
}

/// <summary>One kind of decision: what it needs, or why the user cannot take it.</summary>
public sealed class DecisionOption
{
    public required DecisionKind Kind { get; init; }

    /// <summary>Null when the user can take this decision. The rest is empty when they cannot.</summary>
    public Failure? Refusal { get; init; }

    /// <summary>One of these is required. Empty when the decision has no reason.</summary>
    public IReadOnlyList<DecisionReason> Reasons { get; init; } = [];

    /// <summary>A hit is unclear, so the user has to state that it is another person.</summary>
    public bool NeedsStatement { get; init; }

    /// <summary>What an approval at this moment gives the file.</summary>
    public DateOnly? NextReviewOn { get; init; }
}

/// <summary>What a user can do with a file, and why not (ADR-0017). The command enforces it and a query shows it.</summary>
public static class DecisionRule
{
    /// <returns>One option for each kind. The first check that fails is the answer.</returns>
    /// <param name="version">The one that the user saw.</param>
    public static IReadOnlyList<DecisionOption> Evaluate(DecisionBasis basis, int version, Actor actor, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(basis);
        ArgumentNullException.ThrowIfNull(actor);
        if (RefusalForAll(basis, version, actor) is { } refusal)
        {
            return [.. Enum.GetValues<DecisionKind>().Select(kind => Refused(kind, refusal))];
        }

        var kinds = basis.List!.Entries.ToDictionary(entry => entry.Reference, entry => entry.Kind, StringComparer.Ordinal);
        var findings = CurrentCase(basis)?.Findings ?? [];
        if (HasConfirmed(ScreeningEntryKind.Sanctions))
        {
            var match = new SanctionsMatch();
            return
            [
                Refused(DecisionKind.Approve, match),
                new DecisionOption { Kind = DecisionKind.Reject, Reasons = [DecisionReason.ConfirmedSanctionsMatch] },
                Refused(DecisionKind.RequestInformation, match),
            ];
        }

        // A confirmed PEP is reviewed as an Enhanced file, whatever the tier.
        var tier = HasConfirmed(ScreeningEntryKind.Pep) ? DueDiligenceTier.Enhanced : basis.Assessment!.Tier;
        return
        [
            new DecisionOption
            {
                Kind = DecisionKind.Approve,
                NeedsStatement = findings.Any(finding => finding.Finding == HitFinding.Unclear),
                NextReviewOn = DateOnly.FromDateTime(now.UtcDateTime)
                    .AddMonths(RiskPolicy.Tiers.Single(item => item.Tier == tier).ReviewEveryMonths),
            },
            new DecisionOption
            {
                Kind = DecisionKind.Reject,
                Reasons = [DecisionReason.RiskTooHigh, DecisionReason.InformationNotReliable],
            },
            new DecisionOption
            {
                Kind = DecisionKind.RequestInformation,
                Reasons =
                [
                    DecisionReason.Identity, DecisionReason.Document, DecisionReason.Residence, DecisionReason.OccupationAndFunds,
                ],
            },
        ];

        bool HasConfirmed(ScreeningEntryKind kind) => findings.Any(
            finding => finding.Finding == HitFinding.ConfirmedMatch && kinds[finding.Reference] == kind);
    }

    private static Failure? RefusalForAll(DecisionBasis basis, int version, Actor actor)
    {
        var file = basis.File;
        if (file.Version != version)
        {
            return new StaleVersion();
        }

        if (file.Status != CustomerFileStatus.Submitted)
        {
            return new NotSubmitted();
        }

        if (basis.Run is null || basis.Assessment is null)
        {
            throw new InvalidOperationException("A submitted customer file has no assessment.");
        }

        var current = CurrentCase(basis);
        // A case that is needed and missing is not finished.
        if (current is null ? ReviewCase.IsNeeded(basis.Run, basis.Assessment) : current.Outcome is null)
        {
            return new CaseNotFinished();
        }

        if (!actor.Roles.Overlaps([Role.Analyst, Role.Reviewer]))
        {
            return new ReadOnlyUser();
        }

        // Four-eyes, for every role and every kind (ADR-0004).
        if (file.Preparers.Any(preparer => preparer.UserId == actor.UserId))
        {
            return new PreparedByYou();
        }

        if (basis.Cases.Any(item => item.HasWorked(actor.UserId)))
        {
            return new WorkedByYou();
        }

        var needsReviewer = basis.Assessment.Tier == DueDiligenceTier.Enhanced || current?.Outcome == ReviewOutcome.Escalated;
        return needsReviewer && !actor.Roles.Contains(Role.Reviewer) ? new NeedsReviewer() : null;
    }

    private static ReviewCase? CurrentCase(DecisionBasis basis) =>
        basis.Cases.SingleOrDefault(item => item.RiskAssessmentId == basis.Assessment!.Id);

    private static DecisionOption Refused(DecisionKind kind, Failure refusal) => new() { Kind = kind, Refusal = refusal };
}
