using VeriTier.Application.RiskScoring;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.RiskScoring;

namespace VeriTier.Application.Reviews;

// Classes, not records: a record's ToString() prints every member, and an item holds personal values.

public sealed class ReviewFileItem
{
    public required Guid Id { get; init; }

    public required string GivenName { get; init; }

    public required string FamilyName { get; init; }

    public required string Tier { get; init; }

    /// <summary>The next review date of the newest approval.</summary>
    public required DateOnly DueOn { get; init; }

    /// <summary>Until <see cref="DueOn"/>, in UTC. Below zero the file is overdue.</summary>
    public required int DaysUntilDue { get; init; }

    /// <summary>Null unless the file is in review.</summary>
    public required DateTimeOffset? StartedAt { get; init; }

    /// <summary>The number of the list version that new hits were found on. Null without any.</summary>
    public required int? NewHitsOnList { get; init; }
}

/// <summary>One page of the queue.</summary>
/// <param name="next">Pass it as <c>after</c> for the next page, with the same criteria and order; null on the last one.</param>
/// <param name="total">How many match, on the first page only.</param>
/// <param name="nextDueOn">
/// The next date, on the first page and only when no approved file with this name and tier is due.
/// </param>
public sealed class ReviewPage(IReadOnlyList<ReviewFileItem> items, string? next, int? total, DateOnly? nextDueOn)
{
    public IReadOnlyList<ReviewFileItem> Items { get; } = items;

    public string? Next { get; } = next;

    public int? Total { get; } = total;

    public DateOnly? NextDueOn { get; } = nextDueOn;
}

/// <summary>What the options of a file depend on, apart from the user.</summary>
public sealed class ReviewFacts
{
    public required CustomerFileStatus Status { get; init; }

    public required int Version { get; init; }

    public required DateOnly? NextReviewOn { get; init; }

    public required DueDiligenceTier? Tier { get; init; }

    /// <summary>In the case of the newest assessment.</summary>
    public required bool HasConfirmedPep { get; init; }

    /// <summary>Null unless the file is in review.</summary>
    public required CurrentReview? Current { get; init; }
}

/// <summary>An approved file and the lists that are newer than its approval (ADR-0021).</summary>
public sealed class ListComparison
{
    /// <summary>The active list version, when the file was not compared with it yet.</summary>
    public required int? NotComparedWith { get; init; }

    /// <summary>The newest one. Null when the file was never compared since its approval.</summary>
    public required ComparisonDetails? Newest { get; init; }
}

public sealed class ComparisonDetails
{
    public required Guid ListId { get; init; }

    public required int ListNumber { get; init; }

    public required DateTimeOffset ComparedAt { get; init; }

    /// <summary>Only those that are new since the approval. Strong ones first, then by score, then by reference.</summary>
    public required IReadOnlyList<NewHitItem> NewHits { get; init; }
}

public sealed class NewHitItem : HitItem
{
    /// <summary>Never <c>Known</c>.</summary>
    public required string Novelty { get; init; }
}

public sealed class CurrentReview
{
    public required string Reason { get; init; }

    public required DateOnly DueOn { get; init; }

    public required DateTimeOffset StartedAt { get; init; }

    public required bool ByYou { get; init; }
}
