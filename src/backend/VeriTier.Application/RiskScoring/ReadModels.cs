using VeriTier.Domain.Screening;

namespace VeriTier.Application.RiskScoring;

// Classes, not records: a record's ToString() prints every member, and these describe a person or hold names.

public sealed class AssessmentDetails
{
    public required int PolicyVersion { get; init; }

    public required string Tier { get; init; }

    public required int Points { get; init; }

    public required DateTimeOffset AssessedAt { get; init; }

    /// <summary>In the order of the policy, zeros included.</summary>
    public required IReadOnlyList<ContributionItem> Contributions { get; init; }

    public required IReadOnlyList<string> Rules { get; init; }

    public required ScreeningRunDetails Run { get; init; }
}

public sealed class ContributionItem
{
    public required string Factor { get; init; }

    public required string Value { get; init; }

    /// <summary>The fields that caused a country risk.</summary>
    public required IReadOnlyList<string> Causes { get; init; }

    public required int Points { get; init; }
}

public sealed class ScreeningRunDetails
{
    public required Guid ListId { get; init; }

    public required int ListNumber { get; init; }

    public required int RuleVersion { get; init; }

    public required decimal Threshold { get; init; }

    /// <summary>Strong ones first, then by score, then by reference.</summary>
    public required IReadOnlyList<HitItem> Hits { get; init; }
}

public sealed class HitItem
{
    public required string Reference { get; init; }

    public required string Kind { get; init; }

    /// <summary>The name that matched, read from the list version.</summary>
    public required string Name { get; init; }

    public required bool IsMainName { get; init; }

    public required decimal SortedText { get; init; }

    public required decimal TokenAlignment { get; init; }

    public required bool SameDateOfBirth { get; init; }

    public required bool SameNationality { get; init; }

    /// <summary>The higher of the two scores decided.</summary>
    public decimal Score => new NameScore(SortedText, TokenAlignment).Value;

    public string Strength => ScreeningHit.StrengthOf(SameDateOfBirth, SameNationality).ToString();
}
