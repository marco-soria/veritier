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

    /// <summary>The name of the entry with the highest score, and among those the highest sorted text.</summary>
    public required PersonName MatchedName { get; init; }

    /// <summary>0 for the entry's main name, then its other names from 1 on.</summary>
    public required int NameIndex { get; init; }

    public bool IsMainName => NameIndex == 0;

    public required NameScore Score { get; init; }

    public required bool SameDateOfBirth { get; init; }

    public required bool SameNationality { get; init; }

    public HitStrength Strength => StrengthOf(SameDateOfBirth, SameNationality);

    public static HitStrength StrengthOf(bool sameDateOfBirth, bool sameNationality) =>
        sameDateOfBirth || sameNationality ? HitStrength.Strong : HitStrength.Weak;
}

/// <summary>The same customer and list version always give the same hits, under one <see cref="NameMatching.RuleVersion"/>.</summary>
public static class CustomerScreening
{
    /// <summary>False when the two names together have no letter to compare. Such a customer cannot be screened.</summary>
    public static bool CanCompare(PersonName givenName, PersonName familyName) => Normalize(givenName, familyName).Letters > 0;

    /// <summary>At most one hit per entry. Strong ones first, then by score, then by reference.</summary>
    public static IReadOnlyList<ScreeningHit> Screen(PersonalDetails customer, ScreeningListVersion list)
    {
        ArgumentNullException.ThrowIfNull(customer);
        ArgumentNullException.ThrowIfNull(list);
        var name = Normalize(customer.GivenName, customer.FamilyName);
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

    private static NormalizedName Normalize(PersonName givenName, PersonName familyName)
    {
        ArgumentNullException.ThrowIfNull(givenName);
        ArgumentNullException.ThrowIfNull(familyName);
        return NormalizedName.From($"{givenName.Value} {familyName.Value}");
    }

    private static ScreeningHit Compare(PersonalDetails customer, NormalizedName name, ScreeningEntry entry)
    {
        // Between equal scores the higher sorted text wins: an equal name must not lose to one that only has a part more
        // (VT-R-025). MaxBy keeps the first of what is still equal, so then the main name wins.
        var (matched, index, score) = entry.OtherNames.Prepend(entry.Name)
            .Select((candidate, index) => (
                Name: candidate, Index: index, Score: NameMatching.Compare(name, NormalizedName.From(candidate.Value))))
            .MaxBy(candidate => (candidate.Score.Value, candidate.Score.SortedText));
        return new ScreeningHit
        {
            Reference = entry.Reference,
            Kind = entry.Kind,
            MatchedName = matched,
            NameIndex = index,
            Score = score,
            SameDateOfBirth = entry.DateOfBirth == customer.DateOfBirth,
            SameNationality = entry.Nationalities.Any(country => country.Code == customer.Nationality.Code),
        };
    }
}
