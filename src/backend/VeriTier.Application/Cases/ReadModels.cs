using VeriTier.Domain.Cases;
using VeriTier.Domain.Screening;

namespace VeriTier.Application.Cases;

// Classes, not records: a record's ToString() prints every member, and these hold personal values.

public sealed class ReviewCaseListItem
{
    public required Guid Id { get; init; }

    public required Guid CustomerFileId { get; init; }

    public required string Status { get; init; }

    /// <summary>The state of the customer file, which has the decision.</summary>
    public required string FileStatus { get; init; }

    public required string GivenName { get; init; }

    public required string FamilyName { get; init; }

    /// <summary>The tier of the assessment that opened the case, like <see cref="Points"/>.</summary>
    public required string Tier { get; init; }

    public required int Points { get; init; }

    public required int StrongHits { get; init; }

    public required int WeakHits { get; init; }

    public required DateTimeOffset OpenedAt { get; init; }
}

/// <param name="items">Oldest first.</param>
/// <param name="next">Pass it as <c>after</c> for the next page; null on the last one.</param>
public sealed class ReviewCasePage(IReadOnlyList<ReviewCaseListItem> items, Guid? next)
{
    public IReadOnlyList<ReviewCaseListItem> Items { get; } = items;

    public Guid? Next { get; } = next;
}

public sealed class ReviewCaseDetails
{
    public required Guid Id { get; init; }

    public required Guid CustomerFileId { get; init; }

    public required string Status { get; init; }

    public required int Version { get; init; }

    public required string FileStatus { get; init; }

    /// <summary>The file was submitted again after this case, so another assessment is the current one.</summary>
    public required bool IsEarlierSubmission { get; init; }

    public required DateTimeOffset OpenedAt { get; init; }

    public required DateTimeOffset? StartedAt { get; init; }

    public required bool StartedByYou { get; init; }

    public required DateTimeOffset? FinishedAt { get; init; }

    public required bool FinishedByYou { get; init; }

    /// <summary>Null until the case is finished.</summary>
    public required string? Outcome { get; init; }

    public required string Tier { get; init; }

    public required int Points { get; init; }

    /// <summary>
    /// Null when the file waits for information or was submitted again: its values may not be the ones that were screened, and
    /// beside the results they would be wrong (ADR-0017).
    /// </summary>
    public required ReviewCaseCustomer? Customer { get; init; }

    /// <summary>Strong ones first, then by score, then by reference.</summary>
    public required IReadOnlyList<ReviewCaseHit> Hits { get; init; }
}

public sealed class ReviewCaseCustomer
{
    public required string GivenName { get; init; }

    public required string FamilyName { get; init; }

    public required DateOnly DateOfBirth { get; init; }

    public required string Nationality { get; init; }
}

/// <summary>A hit with what the list says about its entry.</summary>
public sealed class ReviewCaseHit
{
    public required string Reference { get; init; }

    public required string Kind { get; init; }

    /// <summary>The name that matched, read from the list version.</summary>
    public required string Name { get; init; }

    public required bool IsMainName { get; init; }

    /// <summary>Null when the list does not have it.</summary>
    public required DateOnly? DateOfBirth { get; init; }

    /// <summary>Empty when the list has none.</summary>
    public required IReadOnlyList<string> Nationalities { get; init; }

    public required decimal Score { get; init; }

    /// <summary>The whole names are equal, which a score of 1 alone does not say.</summary>
    public required bool SameName { get; init; }

    public required bool SameDateOfBirth { get; init; }

    public required bool SameNationality { get; init; }

    public string Strength => ScreeningHit.StrengthOf(SameDateOfBirth, SameNationality).ToString();

    /// <summary>Null until the case is finished.</summary>
    public required string? Finding { get; init; }

    public required string? Reason { get; init; }
}

/// <summary>The answer to a command, from the aggregate it saved.</summary>
public sealed class ReviewCaseState
{
    public required Guid Id { get; init; }

    public required string Status { get; init; }

    public required int Version { get; init; }

    public required string? Outcome { get; init; }

    internal static ReviewCaseState From(ReviewCase reviewCase) => new()
    {
        Id = reviewCase.Id,
        Status = reviewCase.Status.ToString(),
        Version = reviewCase.Version,
        Outcome = reviewCase.Outcome?.ToString(),
    };
}
