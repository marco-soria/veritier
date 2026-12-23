using System.Globalization;
using VeriTier.Adapters.DemoData;
using VeriTier.Application.Screening;
using VeriTier.Domain.Screening;

namespace VeriTier.UnitTests.DemoData;

/// <summary>
/// The numbers of ADR-0012. Not a check, so a normal run leaves it out:
/// <c>dotnet test --project tests/VeriTier.UnitTests -c Release --explicit only --output Detailed</c>.
/// </summary>
public sealed class MatchingMeasurement(ITestOutputHelper output)
{
    private const int Customers = 5_000;

    private static readonly decimal[] _thresholds = [0.84m, 0.86m, 0.88m, 0.90m, 0.92m, 0.94m, 0.96m];

    [Fact(Explicit = true)]
    public async Task Thresholds_FalseHitsAndLostMatches()
    {
        var entries = (await DemoList.PublishedAsync()).Entries.ToArray();
        var names = entries.Select(entry => entry.OtherNames.Prepend(entry.Name)
            .Select(name => NormalizedName.From(name.Value)).ToArray()).ToArray();
        var countries = entries.SelectMany(entry => entry.Nationalities).Select(country => country.Code).Distinct().Order().ToArray();
        output.WriteLine("threshold: " + string.Join(" | ", _thresholds.Select(value => value.ToString("0.00", CultureInfo.InvariantCulture))));

#pragma warning disable CA5394 // The point is to repeat: nothing here is a secret.
        var random = new Random(5_000);
        var invented = new InventedNames(random);
        MeasureHits("syllables of the demo data", () => $"{invented.Next()} {invented.NextFamily()}");
        // The worst case: every part of the customer's name is a word of some entry.
        var words = entries.SelectMany(entry => entry.Name.Value.Split(' ')).Where(word => word.Length > 3).Distinct().Order(StringComparer.Ordinal).ToArray();
        MeasureHits(
            "words of the list, mixed",
            () => string.Join(' ', Enumerable.Range(0, random.Next(100) < 35 ? 3 : 2).Select(_ => words[random.Next(words.Length)])));

        void MeasureHits(string what, Func<string> next)
        {
            var customers = Enumerable.Range(0, Customers).Select(_ => (
                Name: NormalizedName.From(next()),
                Born: new DateOnly(1945, 1, 1).AddDays(random.Next(20_000)),
                Country: countries[random.Next(countries.Length)])).ToArray();
            var hits = customers.AsParallel().SelectMany(customer => entries.Select((entry, index) => (
                    Score: names[index].Max(name => NameMatching.Compare(customer.Name, name).Value),
                    IsStrong: entry.DateOfBirth == customer.Born || entry.Nationalities.Any(country => country.Code == customer.Country)))
                .Where(hit => hit.Score >= _thresholds[0])).ToArray();
            output.WriteLine($"{Customers} customers, {what}");
            output.WriteLine("  weak hits: " + PerThreshold(value => hits.Count(hit => hit.Score >= value && !hit.IsStrong)));
            output.WriteLine("  strong hits: " + PerThreshold(value => hits.Count(hit => hit.Score >= value && hit.IsStrong)));
            output.WriteLine("  hits per customer: " + PerThreshold(value => (double)hits.Count(hit => hit.Score >= value) / Customers));
        }
#pragma warning restore CA5394

        // Every entry that a variation fits, not only the 24 that are planted.
        var items = (await DemoList.EntriesAsync()).ToDictionary(entry => entry.Reference);
        foreach (var variation in Enum.GetValues<NameVariation>())
        {
            MeasureLost(variation.ToString(), item => DemoCustomers.Vary(item, variation));
        }

        // Harder than what is planted: the planted ones are all found at every threshold here.
        MeasureLost("first letter of one word", item => Replace(item.Name, 0, onlyFirstWord: true));
        MeasureLost("first letter of every word", item => Replace(item.Name, 0, onlyFirstWord: false));
        MeasureLost("fifth letter of every word", item => Replace(item.Name, 4, onlyFirstWord: false));
        MeasureLost("missing surname and a typo", item =>
            DemoCustomers.Vary(item, NameVariation.MissingSurname) is { } name ? Replace(name, 4, onlyFirstWord: true) : null);
        MeasureLost("initial instead of the first name", item => $"{item.Name[0]} {item.Name[(item.Name.IndexOf(' ', StringComparison.Ordinal) + 1)..]}");

        void MeasureLost(string what, Func<ScreeningEntryItem, string?> vary)
        {
            var scores = entries.Select((entry, index) => (Name: vary(items[entry.Reference]), Index: index))
                .Where(planted => planted.Name is not null)
                .Select(planted => names[planted.Index].Max(name => NameMatching.Compare(NormalizedName.From(planted.Name!), name).Value))
                .ToArray();
            output.WriteLine($"lost of {scores.Length}, {what}: " + PerThreshold(value => scores.Count(score => score < value)));
        }

        // An "x" in the place of one letter.
        static string Replace(string name, int position, bool onlyFirstWord) => string.Join(' ', name.Split(' ').Select((word, index) =>
            word.Length > position + 1 && (index == 0 || !onlyFirstWord) ? $"{word[..position]}x{word[(position + 1)..]}" : word));

        static string PerThreshold(Func<decimal, double> measure) =>
            string.Join(" | ", _thresholds.Select(value => measure(value).ToString("0.####", CultureInfo.InvariantCulture)));
    }
}
