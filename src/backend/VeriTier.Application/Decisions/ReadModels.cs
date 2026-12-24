namespace VeriTier.Application.Decisions;

// Classes, not records: a record's ToString() prints every member, and these hold personal values.

public sealed class WaitingFileItem
{
    public required Guid Id { get; init; }

    public required string GivenName { get; init; }

    public required string FamilyName { get; init; }

    public required string Tier { get; init; }

    public required int Points { get; init; }

    public required DateTimeOffset SubmittedAt { get; init; }

    /// <summary>How the case ended, or null when the file needed none.</summary>
    public required string? CaseOutcome { get; init; }

    /// <summary>The newest assessment. Also the cursor: these ids sort by submission, and those of files do not.</summary>
    public required Guid AssessmentId { get; init; }
}

/// <param name="items">The oldest submission first.</param>
/// <param name="next">Pass it as <c>after</c> for the next page; null on the last one.</param>
public sealed class WaitingFilePage(IReadOnlyList<WaitingFileItem> items, Guid? next)
{
    public IReadOnlyList<WaitingFileItem> Items { get; } = items;

    public Guid? Next { get; } = next;
}

public sealed class DecisionItem
{
    public required string Kind { get; init; }

    public required string? Reason { get; init; }

    /// <summary>The decider stated that the unclear hits are other people.</summary>
    public required bool Statement { get; init; }

    public required DateTimeOffset DecidedAt { get; init; }

    public required bool ByYou { get; init; }

    public required DateOnly? NextReviewOn { get; init; }
}
