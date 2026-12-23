using System.Globalization;
using System.Text;
using VeriTier.Application.CustomerFiles;
using VeriTier.Application.Screening;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Screening;

namespace VeriTier.Adapters.DemoData;

/// <summary>
/// The 200 invented customers (ADR-0015). The same entries always give the same customers. Only the planted ones depend on
/// the entries.
/// </summary>
public static class DemoCustomers
{
    private const int Seed = 202612;

    // The countries of the synthetic list, so that a nationality alone never tells a planted file apart.
    private static readonly string[] _countries = ["AR", "BR", "CL", "CO", "EC", "ES", "FR", "IT", "MX", "PE", "PT", "UY"];

    private static readonly NameVariation[] _variations = Enum.GetValues<NameVariation>();

    // Declared data that fits together, from few points to many.
    private static readonly Profile[] _low =
    [
        new(Occupation.Salaried, [MonthlyVolume.Under1000, MonthlyVolume.From1000To4999], [SourceOfFunds.Salary, SourceOfFunds.Savings]),
        new(Occupation.PublicSector, [MonthlyVolume.Under1000, MonthlyVolume.From1000To4999], [SourceOfFunds.Salary]),
        new(Occupation.Retired, [MonthlyVolume.Under1000, MonthlyVolume.From1000To4999], [SourceOfFunds.Pension, SourceOfFunds.Savings]),
        new(Occupation.Student, [MonthlyVolume.Under1000], [SourceOfFunds.FamilySupport, SourceOfFunds.Savings]),
        new(Occupation.NotEmployed, [MonthlyVolume.Under1000], [SourceOfFunds.FamilySupport]),
    ];

    private static readonly Profile[] _middle =
    [
        new(Occupation.SelfEmployed, [MonthlyVolume.From5000To19999], [SourceOfFunds.BusinessIncome]),
        new(Occupation.BusinessOwner, [MonthlyVolume.From5000To19999], [SourceOfFunds.BusinessIncome, SourceOfFunds.Investments]),
        new(Occupation.Salaried, [MonthlyVolume.From20000], [SourceOfFunds.Investments, SourceOfFunds.Inheritance]),
        new(Occupation.CashIntensiveTrade, [MonthlyVolume.From1000To4999], [SourceOfFunds.BusinessIncome]),
    ];

    private static readonly Profile[] _high =
    [
        new(Occupation.CashIntensiveTrade, [MonthlyVolume.From20000], [SourceOfFunds.BusinessIncome, SourceOfFunds.PropertySale]),
        new(Occupation.BusinessOwner, [MonthlyVolume.From20000], [SourceOfFunds.Inheritance, SourceOfFunds.PropertySale]),
    ];

    /// <summary>In the order in which they are created: the groups are mixed.</summary>
    /// <exception cref="InvalidOperationException">The list has too few entries of some kind to plant.</exception>
    public static IReadOnlyList<DemoCustomer> Create(IReadOnlyList<ScreeningEntryItem> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        List<Draft> drafts =
        [
            .. Ordinary(DemoGroup.Draft, 20),
            .. Ordinary(DemoGroup.Clean, 130),
            .. Planted(entries),
            .. Ordinary(DemoGroup.DeclaredPep, 6),
            .. Ordinary(DemoGroup.InventedCountry, 4),
        ];
        var order = Enumerable.Range(0, drafts.Count).ToArray();
        NewRandom(-1).Shuffle(order);
        return [.. order.Select((index, position) => drafts[index].Numbered(position + 1))];
    }

    /// <summary>The name of an entry, changed in one way. Null when that way does not fit the entry.</summary>
    public static string? Vary(ScreeningEntryItem entry, NameVariation variation)
    {
        ArgumentNullException.ThrowIfNull(entry);
        var words = entry.Name.Split(' ');
        return variation switch
        {
            NameVariation.Equal => entry.Name,
            NameVariation.MissingSurname => words.Length > 2 && words.All(IsPlain) ? string.Join(' ', words[..^1]) : null,
            NameVariation.OtherOrder => words.All(IsPlain) ? string.Join(' ', words[1..].Append(words[0])) : null,
            NameVariation.Typo => words[0].Length > 6 && words[0][3] != words[0][4]
                ? string.Join(' ', words[1..].Prepend(SwapLetters(words[0])))
                : null,
            NameVariation.NoAccents => WithoutAccents(entry.Name) is var plain && plain != entry.Name ? plain : null,
            NameVariation.OtherName => entry.OtherNames.Count > 0 ? entry.OtherNames[0] : null,
            _ => throw new ArgumentOutOfRangeException(nameof(variation)),
        };

        // Not the "de la" of a surname, nor two surnames in one.
        static bool IsPlain(string word) => word.Length > 3 && !word.Contains('-', StringComparison.Ordinal);
    }

#pragma warning disable CA5394 // The point is to repeat: nothing here is a secret.
    private static Random NewRandom(int group) => new(Seed + group);

    private static IEnumerable<Draft> Ordinary(DemoGroup group, int count)
    {
        var random = NewRandom((int)group);
        var names = new InventedNames(random);
        for (var index = 0; index < count; index++)
        {
            var customer = NewCustomer(random, names.Next(), names.NextFamily());
            customer.Group = group;
            customer.IsPoliticallyExposed = group == DemoGroup.DeclaredPep;
            if (group == DemoGroup.InventedCountry)
            {
                var country = index < 2 ? "XV" : "XY";
                if (index % 2 == 0)
                {
                    customer.Nationality = customer.IssuingCountry = country;
                }
                else
                {
                    customer.Residence = country;
                }
            }

            yield return customer;
        }
    }

    private static IEnumerable<Draft> Planted(IReadOnlyList<ScreeningEntryItem> entries)
    {
        var random = NewRandom((int)DemoGroup.PlantedSamePerson);
        var shuffled = entries.ToArray();
        random.Shuffle(shuffled);
        var free = shuffled.ToList();
        foreach (var kind in new[] { ScreeningEntryKind.Sanctions, ScreeningEntryKind.Pep })
        {
            for (var index = 0; index < 12; index++)
            {
                // The variations with fewer candidates are at the end, so they choose first.
                var variation = _variations[^((index % _variations.Length) + 1)];
                var entry = Take(kind, item =>
                    item is { DateOfBirth: not null, Nationalities.Count: > 0 } && Vary(item, variation) is not null);
                var customer = Plant(entry, variation, DemoGroup.PlantedSamePerson, entry.DateOfBirth);
                customer.Nationality = customer.IssuingCountry = entry.Nationalities[0];
                yield return customer;
            }

            for (var index = 0; index < 8; index++)
            {
                var entry = Take(kind, _ => true);
                var customer = Plant(entry, NameVariation.Equal, DemoGroup.PlantedOnlyTheName, null);
                while (customer.DateOfBirth == entry.DateOfBirth)
                {
                    customer.DateOfBirth = NewDateOfBirth(random, customer.Occupation);
                }

                customer.Nationality = customer.IssuingCountry =
                    random.Pick([.. _countries.Except(entry.Nationalities)]);
                yield return customer;
            }
        }

        ScreeningEntryItem Take(ScreeningEntryKind kind, Func<ScreeningEntryItem, bool> fits)
        {
            var entry = free.Find(item => item.Kind == kind.ToString() && fits(item))
                ?? throw new InvalidOperationException($"The screening list has too few {kind} entries for the demo data.");
            free.Remove(entry);
            return entry;
        }

        Draft Plant(ScreeningEntryItem entry, NameVariation variation, DemoGroup group, DateOnly? born)
        {
            var name = Vary(entry, variation)!;
            var split = name.IndexOf(' ', StringComparison.Ordinal);
            var customer = NewCustomer(random, name[..split], name[(split + 1)..], born);
            customer.Group = group;
            customer.PlantedReference = entry.Reference;
            customer.Variation = variation;
            return customer;
        }
    }

    /// <param name="born">Null draws a date that fits the occupation. A given one decides which occupations fit.</param>
    private static Draft NewCustomer(Random random, string givenName, string familyName, DateOnly? born = null)
    {
        var profiles = random.Next(100) switch { < 60 => _low, < 85 => _middle, _ => _high };
        if (born is { } date)
        {
            // Beyond 67 only the retired are left, and they are among the low ones.
            var fitting = Array.FindAll(profiles, item => Fits(item.Occupation, date));
            profiles = fitting.Length > 0 ? fitting : Array.FindAll(_low, item => Fits(item.Occupation, date));
        }

        var profile = random.Pick(profiles);
        var nationality = random.Pick(_countries);
        return new Draft
        {
            GivenName = givenName,
            FamilyName = familyName,
            DateOfBirth = born ?? NewDateOfBirth(random, profile.Occupation),
            Nationality = nationality,
            Residence = random.Next(100) < 20 ? random.Pick(_countries) : null,
            IssuingCountry = nationality,
            DocumentType = random.Pick(Enum.GetValues<DocumentType>()),
            Occupation = profile.Occupation,
            Volume = random.Pick(profile.Volumes),
            Funds = random.Pick(profile.Funds),
        };
    }

    private static DateOnly NewDateOfBirth(Random random, Occupation occupation)
    {
        var (first, last) = BirthDates(occupation);
        return first.AddDays(random.Next(last.DayNumber - first.DayNumber + 1));
    }
#pragma warning restore CA5394

    private static bool Fits(Occupation occupation, DateOnly born)
    {
        var (first, last) = BirthDates(occupation);
        return born >= first && born <= last;
    }

    /// <summary>Whoever is born between them has an age that fits the occupation on every day of 2026.</summary>
    private static (DateOnly First, DateOnly Last) BirthDates(Occupation occupation)
    {
        var (youngest, oldest) = occupation switch
        {
            Occupation.Student => (18, 30),
            Occupation.Retired => (62, 90),
            _ => (22, 67),
        };
        return (new DateOnly(2026 - oldest, 1, 1), new DateOnly(2025 - youngest, 12, 31));
    }

    private static string SwapLetters(string word) => $"{word[..3]}{word[4]}{word[3]}{word[5..]}";

    private static string WithoutAccents(string name) => string.Concat(
        name.Normalize(NormalizationForm.FormD)
            .Where(letter => CharUnicodeInfo.GetUnicodeCategory(letter) != UnicodeCategory.NonSpacingMark))
        .Replace('ø', 'o');

    private sealed record Profile(Occupation Occupation, MonthlyVolume[] Volumes, SourceOfFunds[] Funds);

    /// <summary>A customer without a number yet.</summary>
    private sealed class Draft
    {
        public DemoGroup Group { get; set; }

        public required string GivenName { get; init; }

        public required string FamilyName { get; init; }

        public required DateOnly DateOfBirth { get; set; }

        public required string Nationality { get; set; }

        /// <summary>Null is the country of nationality.</summary>
        public required string? Residence { get; set; }

        public required string IssuingCountry { get; set; }

        public required DocumentType DocumentType { get; init; }

        public required Occupation Occupation { get; init; }

        public required MonthlyVolume Volume { get; init; }

        public required SourceOfFunds Funds { get; init; }

        public bool IsPoliticallyExposed { get; set; }

        public string? PlantedReference { get; set; }

        public NameVariation? Variation { get; set; }

        public DemoCustomer Numbered(int position)
        {
            var number = string.Create(CultureInfo.InvariantCulture, $"{DemoCustomer.Prefix}{position:000000}");
            return new DemoCustomer
            {
                Position = position,
                Group = Group,
                PlantedReference = PlantedReference,
                Variation = Variation,
                Input = new CustomerFileInput
                {
                    GivenName = GivenName,
                    FamilyName = FamilyName,
                    DateOfBirth = DateOfBirth.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    Nationality = Nationality,
                    CountryOfResidence = Residence ?? Nationality,
                    DocumentType = DocumentType.ToString(),
                    DocumentIssuingCountry = IssuingCountry,
                    DocumentNumber = number,
                    Occupation = Occupation.ToString(),
                    ExpectedMonthlyVolumeUsd = Volume.ToString(),
                    SourceOfFunds = Funds.ToString(),
                    IsPoliticallyExposed = IsPoliticallyExposed,
                },
            };
        }
    }
}
