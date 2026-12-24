using System.Diagnostics;
using VeriTier.Domain;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Screening;

namespace VeriTier.UnitTests.Screening;

/// <summary>Every name is invented.</summary>
public sealed class CustomerScreeningTests(ITestOutputHelper output)
{
    private static readonly DateTimeOffset _now = new(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);

    // "Belmira Tostrevo" against "Velmira Tostrevo" scores 0.9556.
    [Theory]
    [InlineData(0.9555, true)]
    [InlineData(0.9556, true)]
    [InlineData(0.9557, false)]
    public void Screen_ThresholdAroundTheScore_HitsFromTheThresholdOn(double threshold, bool hit)
    {
        var list = List([Entry("A-1", "Velmira Tostrevo")], (decimal)threshold);

        Assert.Equal(hit, CustomerScreening.Screen(Customer("Belmira", "Tostrevo"), list).Count == 1);
    }

    // The same check around 0.88, with names whose scores are next to it.
    [Theory]
    [InlineData("Antrola", "Vobes", "Detos Antro", 0.8799, false)]
    [InlineData("Rave", "Vanmi", "Votra Rave", 0.8800, true)]
    [InlineData("Travantra", "Nevosel", "Vananla Nevotro", 0.8801, true)]
    public void Screen_ScoreAroundTheCurrentThreshold_HitsFromItOn(
        string given, string family, string listed, double score, bool hit)
    {
        var customer = Customer(given, family);
        var compared = NameMatching.Compare(NormalizedName.From($"{given} {family}"), NormalizedName.From(listed));

        Assert.Equal((decimal)score, compared.Value);
        Assert.Equal(hit, CustomerScreening.Screen(customer, List([Entry("A-1", listed)])).Count == 1);
    }

    [Theory]
    [InlineData("1990-02-03", "CL", true, false, HitStrength.Strong)]
    [InlineData("1990-02-04", "CL,PE", false, true, HitStrength.Strong)]
    [InlineData("1990-02-03", "PE", true, true, HitStrength.Strong)]
    [InlineData("1990-02-04", "CL", false, false, HitStrength.Weak)]
    [InlineData(null, "", false, false, HitStrength.Weak)]
    public void Screen_Corroboration_DecidesTheStrength(
        string? dateOfBirth, string nationalities, bool sameDate, bool sameNationality, HitStrength strength)
    {
        var entry = ScreeningEntry.Create("A-1", "Pep", "Zorvan Quillmar", [], dateOfBirth,
            nationalities.Split(',', StringSplitOptions.RemoveEmptyEntries));

        var hit = Assert.Single(CustomerScreening.Screen(Customer("Zorvan", "Quillmar"), List([entry])));

        Assert.Equal((sameDate, sameNationality, strength), (hit.SameDateOfBirth, hit.SameNationality, hit.Strength));
        Assert.Equal(("A-1", ScreeningEntryKind.Pep), (hit.Reference, hit.Kind));
    }

    [Fact]
    public void Screen_CustomerNameWithoutAnythingToCompare_ThrowsInsteadOfFindingNothing() =>
        Assert.Throws<InvalidOperationException>(() => CustomerScreening.Screen(
            Customer("\u02BC", "\u3164"), List([Entry("A-1", "Zorvan Quillmar")])));

    [Theory]
    [InlineData("\u02BC", "\u3164", false)]
    [InlineData("\u02BC", "Quillmar", true)]
    [InlineData("Zorvan", "\u3164", true)]
    public void CanCompare_NamesTogether_NeedOneLetter(string given, string family, bool expected) =>
        Assert.Equal(expected, CustomerScreening.CanCompare(PersonName.FromStored(given), PersonName.FromStored(family)));

    [Fact]
    public void Screen_CountryOfResidence_CorroboratesNothing()
    {
        var hit = Assert.Single(CustomerScreening.Screen(
            Customer("Zorvan", "Quillmar"), List([Entry("A-1", "Zorvan Quillmar", nationalities: ["BR"])])));

        Assert.Equal(HitStrength.Weak, hit.Strength);
    }

    [Fact]
    public void Screen_SeveralNamesReachTheThreshold_GivesOneHitWithTheBest()
    {
        var list = List([Entry("A-1", "Zorvan Quilmar", ["Hadrik Lunde", "Zorvan Quillmar", "Zorvan Quillmer"])]);

        var hit = Assert.Single(CustomerScreening.Screen(Customer("Zorvan", "Quillmar"), list));

        Assert.Equal(("Zorvan Quillmar", 2, false, 1m), (hit.MatchedName.Value, hit.NameIndex, hit.IsMainName, hit.Score.Value));
    }

    [Fact]
    public void Screen_NamesTie_PrefersTheMainName()
    {
        var hit = Assert.Single(CustomerScreening.Screen(
            Customer("Zorvan", "Quillmar"), List([Entry("A-1", "Quillmar Zorvan", ["Zorvan Quillmar"])])));

        Assert.True(hit.IsMainName);
    }

    /// <summary>All of these names score the same. The one with the higher sorted text wins, wherever it stands (VT-R-025).</summary>
    [Theory]
    [InlineData("Zorvan Quillmar Bestrane", "Zorvan Quillmar", "Zorvan Quillmar", 1)]
    [InlineData("Zorvan Aldrec Quillmar Bestrane", "Zorvan Quillmar Bestrane", "Zorvan Quillmar Bestrane", 0.7194)]
    [InlineData("Zorvan Aldrec Quillmar Bestrane", "Quillmar Zorvan", "Quillmar Zorvan", 1)]
    public void Screen_NamesWithOneScore_KeepsTheHigherSortedTextInBothOrders(
        string one, string other, string expected, double sortedText)
    {
        foreach (var (main, second) in new[] { (one, other), (other, one) })
        {
            var hit = Assert.Single(CustomerScreening.Screen(Customer("Zorvan", "Quillmar"), List([Entry("A-1", main, [second])])));

            Assert.Equal((expected, 1m, (decimal)sortedText), (hit.MatchedName.Value, hit.Score.Value, hit.Score.SortedText));
        }
    }

    /// <summary>The version changes which name is kept, and never how high an entry scores.</summary>
    [Fact]
    public void Screen_EveryPairOfNames_ScoresAsTheBestOfThem()
    {
        string[] names =
        [
            "Zorvan Quillmar", "Quillmar Zorvan", "Zorvan Quillmar Bestrane", "Zorvan Aldrec Quillmar Bestrane", "Zorvan Quilmar", "Zorvan Quillmer",
        ];
        var customer = NormalizedName.From("Zorvan Quillmar");
        foreach (var main in names)
        {
            foreach (var second in names)
            {
                var hit = Assert.Single(CustomerScreening.Screen(Customer("Zorvan", "Quillmar"), List([Entry("A-1", main, [second])])));

                Assert.Equal(
                    new[] { main, second }.Max(name => NameMatching.Compare(customer, NormalizedName.From(name)).Value), hit.Score.Value);
            }
        }
    }

    [Fact]
    public void Screen_EntriesShuffled_KeepsHitsAndOrder()
    {
        ScreeningEntry[] entries =
        [
            Entry("B-2", "Zorvan Quillmar"),
            Entry("B-1", "Zorvan Quillmar"),
            Entry("A-9", "Zorvan Quilmar"),
            Entry("Z-1", "Zorvan Quilmar", nationalities: ["PE"]),
            Entry("Z-2", "Zorvan Quillmar", nationalities: ["PE"]),
            Entry("C-1", "Belmira Tostrevo"),
        ];
        var random = new Random(7);
        for (var round = 0; round < 20; round++)
        {
            random.Shuffle(entries);

            var hits = CustomerScreening.Screen(Customer("Zorvan", "Quillmar"), List(entries));

            Assert.Equal(["Z-2", "Z-1", "B-1", "B-2", "A-9"], hits.Select(hit => hit.Reference));
        }
    }

    [Theory]
    [InlineData("a-1", "Pep", "Zorvan Quillmar", null, "PE")]
    [InlineData("", "Pep", "Zorvan Quillmar", null, "PE")]
    [InlineData("A-1", "pep", "Zorvan Quillmar", null, "PE")]
    [InlineData("A-1", "1", "Zorvan Quillmar", null, "PE")]
    [InlineData("A-1", "Pep", "", null, "PE")]
    [InlineData("A-1", "Pep", "Zorvan 7", null, "PE")]
    // A letter for Unicode, an apostrophe for a name: nothing is left to compare.
    [InlineData("A-1", "Pep", "\u02BC", null, "PE")]
    [InlineData("A-1", "Pep", "Zorvan Quillmar", "03/02/1990", "PE")]
    [InlineData("A-1", "Pep", "Zorvan Quillmar", null, "QQ")]
    public void CreateEntry_BrokenRule_ThrowsWithoutTheValue(
        string reference, string kind, string name, string? dateOfBirth, string nationality)
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => ScreeningEntry.Create(reference, kind, name, [], dateOfBirth, [nationality]));

        Assert.DoesNotContain("Zorvan", exception.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("1990", exception.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => ScreeningEntry.Create("A-1", "Pep", "Zorvan", [""], null, []));
    }

    [Fact]
    public void Publish_RepeatedReferenceOrNoEntries_Throws()
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => List([Entry("A-1", "Zorvan Quillmar"), Entry("A-1", "Belmira Tostrevo")]));

        Assert.Contains("A-1", exception.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Zorvan", exception.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => List([]));
    }

    [Fact]
    public void ToString_TypesWithNames_ShowNone()
    {
        var entry = Entry("A-1", "Zorvan Quillmar", ["Zorvan Quilmar"], ["PE"]);
        var list = List([entry]);
        var hit = CustomerScreening.Screen(Customer("Zorvan", "Quillmar"), list)[0];

        Assert.All(new object[] { entry, list, hit, hit.Score, hit.MatchedName }, carrier =>
            Assert.DoesNotContain("Zorvan", carrier.ToString()!, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The limit is far above what was measured (ADR-0012): it fails when the cost explodes, not on a slow machine.</summary>
    [Fact]
    public void Screen_LongestNameOfOneLetterTokens_StaysCheap()
    {
        // 100 characters each, as the customer and as every name of every entry.
        var letters = string.Join(' ', Enumerable.Range(0, 50).Select(index => (char)('a' + (index % 26))));
        var customer = Customer(letters, letters);
        var list = List(Enumerable.Range(0, 240).Select(index => Entry($"A-{index}", letters)));
        CustomerScreening.Screen(customer, list);

        var watch = Stopwatch.StartNew();
        CustomerScreening.Screen(customer, list);

        output.WriteLine($"TIME worst case {watch.Elapsed.TotalMilliseconds:F1} ms");
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(3), $"Took {watch.Elapsed}.");
    }

    private static PersonalDetails Customer(string given, string family) => new(
        PersonName.FromStored(given), PersonName.FromStored(family), new DateOnly(1990, 2, 3),
        Country.FromStored("PE"), Country.FromStored("BR"));

    private static ScreeningEntry Entry(
        string reference, string name, string[]? otherNames = null, string[]? nationalities = null) =>
        ScreeningEntry.Create(reference, "Sanctions", name, otherNames ?? [], null, nationalities ?? []);

    private static ScreeningListVersion List(
        IEnumerable<ScreeningEntry> entries, decimal threshold = ScreeningListVersion.CurrentThreshold) =>
        ScreeningListVersion.Publish(Guid.NewGuid(), 1, "test", new DateOnly(2026, 12, 1), entries, _now, threshold);
}
