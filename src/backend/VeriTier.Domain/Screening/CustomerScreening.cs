using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Domain.Screening;

public enum HitStrength
{
    /// <summary>Only the name reaches the threshold.</summary>
    Weak,

    /// <summary>The date of birth or a nationality is the same too.</summary>
    Strong,
}

/// <summary>An entry whose name reaches the threshold, with everything that explains why.</summary>
public sealed class ScreeningHit
{
    public required string Reference { get; init; }

    public required ScreeningEntryKind Kind { get; init; }

    /// <summary>The name of the entry with the highest score.</summary>
    public required PersonName MatchedName { get; init; }

    public required bool IsMainName { get; init; }

    public required NameScore Score { get; init; }

    public required bool SameDateOfBirth { get; init; }

    public required bool SameNationality { get; init; }

    public HitStrength Strength => SameDateOfBirth || SameNationality ? HitStrength.Strong : HitStrength.Weak;
}

/// <summary>The same customer and list version always give the same hits, under one <see cref="NameMatching.RuleVersion"/>.</summary>
public static class CustomerScreening
{
    /// <summary>At most one hit per entry. Strong ones first, then by score, then by reference.</summary>
    public static IReadOnlyList<ScreeningHit> Screen(PersonalDetails customer, ScreeningListVersion list)
    {
        ArgumentNullException.ThrowIfNull(customer);
        ArgumentNullException.ThrowIfNull(list);
        var name = NormalizedName.From($"{customer.GivenName.Value} {customer.FamilyName.Value}");
        if (name.Letters == 0)
        {
            // No hits would look like a clean result.
            throw new InvalidOperationException("The customer's name has no letter to compare.");
        }

        return
        [
            .. list.Entries.Select(entry => Compare(customer, name, entry))
                .Where(hit => hit.Score.Value >= list.Threshold)
                .OrderByDescending(hit => hit.Strength)
                .ThenByDescending(hit => hit.Score.Value)
                .ThenBy(hit => hit.Reference, StringComparer.Ordinal),
        ];
    }

    private static ScreeningHit Compare(PersonalDetails customer, NormalizedName name, ScreeningEntry entry)
    {
        // MaxBy keeps the first of equal scores, so the main name wins a tie.
        var (matched, score) = entry.OtherNames.Prepend(entry.Name)
            .Select(candidate => (Name: candidate, Score: NameMatching.Compare(name, NormalizedName.From(candidate.Value))))
            .MaxBy(candidate => candidate.Score.Value);
        return new ScreeningHit
        {
            Reference = entry.Reference,
            Kind = entry.Kind,
            MatchedName = matched,
            IsMainName = ReferenceEquals(matched, entry.Name),
            Score = score,
            SameDateOfBirth = entry.DateOfBirth == customer.DateOfBirth,
            SameNationality = entry.Nationalities.Any(country => country.Code == customer.Nationality.Code),
        };
    }
}
