using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.RiskScoring;

namespace VeriTier.Domain.Reviews;

/// <summary>Whether the user can start a review now, or why not.</summary>
public sealed class ReviewOption
{
    /// <summary>Null when the user can start one.</summary>
    public Failure? Refusal { get; init; }

    /// <summary>One of these is required. Empty when the user cannot start one.</summary>
    public IReadOnlyList<ReviewReason> Reasons { get; init; } = [];
}

/// <summary>Who can start a review, when and why (ADR-0020). The command enforces it and a query shows it.</summary>
public static class ReviewRule
{
    /// <summary>The first check that fails is the answer.</summary>
    /// <param name="version">Of the file.</param>
    /// <param name="newHits">Of the newest comparison of the file with a list (ADR-0021). 0 without one.</param>
    /// <param name="seenVersion">The one that the user saw.</param>
    public static ReviewOption Evaluate(
        CustomerFileStatus status, int version, DateOnly? nextReviewOn, int newHits, int seenVersion, Actor actor,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(actor);
        if (version != seenVersion)
        {
            return new ReviewOption { Refusal = new StaleVersion() };
        }

        if (status != CustomerFileStatus.Approved)
        {
            return new ReviewOption { Refusal = new NotApproved() };
        }

        if (nextReviewOn is not { } dueOn)
        {
            throw new InvalidOperationException("An approved customer file has no next review date.");
        }

        if (!actor.Roles.Overlaps([Role.Analyst, Role.Reviewer]))
        {
            return new ReviewOption { Refusal = new ReadOnlyUser() };
        }

        return new ReviewOption
        {
            // New hits come first, also on a due file: the review keeps the date anyway, and the history must say why.
            Reasons = newHits > 0 ? [ReviewReason.NewScreeningList]
                : DaysUntil(dueOn, now) <= 0 ? [ReviewReason.Due]
                : [ReviewReason.CircumstancesChanged, ReviewReason.RequestedEarly],
        };
    }

    /// <summary>The day of the review in UTC, as ADR-0017 counts it. A file is due at 0 and overdue below.</summary>
    public static int DaysUntil(DateOnly dueOn, DateTimeOffset now) => dueOn.DayNumber - Today(now).DayNumber;

    public static DateOnly Today(DateTimeOffset now) => DateOnly.FromDateTime(now.UtcDateTime);

    /// <summary>
    /// Whoever starts a review never decides on the file, so a reviewer who starts this one leaves it to another reviewer. What
    /// the new submission gives is not known yet: this is from the earlier one.
    /// </summary>
    public static bool LeavesItToAnotherReviewer(DueDiligenceTier? tier, bool hasConfirmedPep, Actor actor)
    {
        ArgumentNullException.ThrowIfNull(actor);
        return actor.Roles.Contains(Role.Reviewer) && (tier == DueDiligenceTier.Enhanced || hasConfirmedPep);
    }
}
