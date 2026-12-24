using System.Globalization;
using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Domain.Screening;

// Classes, not records: a record's ToString() prints every member, and these hold names.

public enum ScreeningEntryKind
{
    Sanctions,
    Pep,
}

/// <summary>One person on a list. The source is trusted to follow the rules, so an entry that breaks one throws.</summary>
public sealed class ScreeningEntry
{
    public const int MaxReferenceLength = 20;

    private ScreeningEntry()
    {
    }

    /// <summary>Capital letters, digits and hyphens. It names the entry without naming the person.</summary>
    public string Reference { get; private init; } = null!;

    public ScreeningEntryKind Kind { get; private init; }

    public PersonName Name { get; private init; } = null!;

    public IReadOnlyList<PersonName> OtherNames { get; private init; } = null!;

    public DateOnly? DateOfBirth { get; private init; }

    public IReadOnlyList<Country> Nationalities { get; private init; } = null!;

    public static bool IsReference(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return text.Length is > 0 and <= MaxReferenceLength
            && text.All(letter => char.IsAsciiLetterUpper(letter) || char.IsAsciiDigit(letter) || letter == '-');
    }

    /// <summary>
    /// Everything that a person judges a hit by is the same: the kind, the names, the date of birth and the nationalities. The order
    /// of the other names and of the nationalities says nothing.
    /// </summary>
    public bool HasContentOf(ScreeningEntry other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Kind == other.Kind
            && Name.Value == other.Name.Value
            && DateOfBirth == other.DateOfBirth
            && OtherNames.Select(name => name.Value).ToHashSet(StringComparer.Ordinal).SetEquals(other.OtherNames.Select(name => name.Value))
            && Nationalities.Select(country => country.Code).ToHashSet(StringComparer.Ordinal)
                .SetEquals(other.Nationalities.Select(country => country.Code));
    }

    /// <exception cref="InvalidOperationException">A rule is broken. The message has the reference at most, never a name.</exception>
    public static ScreeningEntry Create(
        string reference,
        string kind,
        string name,
        IEnumerable<string> otherNames,
        string? dateOfBirth,
        IEnumerable<string> nationalities)
    {
        if (reference is null || !IsReference(reference))
        {
            throw new InvalidOperationException("A screening entry has a reference that is not valid.");
        }

        return new ScreeningEntry
        {
            Reference = reference,
            Kind = Enum.GetNames<ScreeningEntryKind>().Contains(kind) ? Enum.Parse<ScreeningEntryKind>(kind) : throw Broken("kind"),
            Name = ParseName(name),
            OtherNames = [.. (otherNames ?? throw Broken("other names")).Select(ParseName)],
            DateOfBirth = dateOfBirth is null ? null : ParseDate(dateOfBirth),
            Nationalities = [.. (nationalities ?? throw Broken("nationalities")).Select(ParseCountry)],
        };

        // A name without a letter to compare would never match anybody.
        PersonName ParseName(string text) =>
            PersonName.Parse("name", text) is { Failure: null } parsed && NormalizedName.From(parsed.Value.Value).Letters > 0
                ? parsed.Value
                : throw Broken("name");

        DateOnly ParseDate(string text) =>
            DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
                ? date
                : throw Broken("date of birth");

        Country ParseCountry(string text) =>
            Country.Parse("nationality", text) is { Failure: null } parsed ? parsed.Value : throw Broken("nationality");

        InvalidOperationException Broken(string field) => new($"The screening entry {reference} has a {field} that is not valid.");
    }
}
