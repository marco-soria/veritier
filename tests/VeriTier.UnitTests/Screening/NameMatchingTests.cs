using System.Globalization;
using VeriTier.Domain.Screening;

namespace VeriTier.UnitTests.Screening;

/// <summary>Every name is invented.</summary>
public sealed class NameMatchingTests(ITestOutputHelper output)
{
    private const decimal Threshold = 0.88m;

    // One row per pair: the names, whether they are the same person, and whether the rule reaches the threshold. When the
    // two differ, the row is a known error of the rule (ADR-0012).
    public static TheoryData<string, string, bool, bool> LabelledPairs => new()
    {
        // The same person.
        { "Zorvan Quillmar", "Zorvan Quillmar", true, true },
        { "Zorvan Quillmar", "Quillmar, Zorvan", true, true },
        { "Zorvan Quillmar", "ZORVAN QUILLMAR", true, true },
        { "Zorvan Quillmar", "Zórvan Quíllmar", true, true },
        { "Zorvan Quillmar", "Dr. Zorvan Quillmar", true, true },
        { "Zorvan Quillmar", "Zorvan Quillmar Bestrane", true, true },
        { "Zorvan Quillmar", "Zorvan Aldrec Quillmar Bestrane", true, true },
        { "Belmira Tostrevo", "Velmira Tostrevo", true, true },
        { "Anselka Delatrovene", "Anselka de la Trovene", true, true },
        { "Zorvan Quillmar", "Zorvan Quilmar", true, true },
        { "Zorvan Quillmar", "Zorvna Quillmar", true, true },
        { "Belmira Tostrevo", "Belmyra Tostrevo", true, true },
        { "Hadrik Ulvensko", "Hadrick Ulvensco", true, true },
        { "Ondrela O'Vastrin", "Ondrela Ovastrin", true, true },
        { "Mirelda Kast-Brunvik", "Mirelda Kast Brunvik", true, true },
        { "Søltra Grævdal", "Soltra Graevdal", true, true },
        { "Tervald Oskrima Lunde", "Tervald Lunde", true, true },
        { "Zorvan Quillmar Bestrane", "Zorvan Bestrane Quillmar", true, true },
        { "Pelvira Sundrake", "Pelvira Sundraque", true, true },
        { "Belmira Tostrevo", "Mira Tostrevo", true, true },
        { "Zorvan Quillmar", "Z. Quillmar", true, true },
        // Known errors: missed.
        { "Belmira Tostrevo", "B. Tostrevo", true, false },
        { "Hadrik Ulvensko", "Hadrik Brunvik", true, false }, // A changed surname.
        { "Zorvan Quillmar", "Зорван Квиллмар", true, false },
        // Other persons.
        { "Hadrik Ulvensko", "Tervald Ulvensko", false, false },
        { "Mirelda Kast Brunvik", "Mirelda Oskrima Lunde", false, false },
        { "Zorvan Quillmar", "Zorvan Tostrevo", false, false },
        { "Zorvan Quillmar", "Belmira Quillmar", false, false },
        { "Zorvan Quillmar", "Belmira Tostrevo", false, false },
        { "Zorvan Quillmar", "Hadrik Ulvensko", false, false },
        { "Zorvan Quillmar", "Zorvan", false, false },
        { "Zorvan Quillmar Bestrane", "Zorvan Aldrec Tostrevo", false, false },
        { "Zorvan Quillmar", "Zoltrek Quennar", false, false },
        { "Belmira Tostrevo", "Selvira Kostrevan", false, false },
        { "Hadrik Ulvensko", "Hadrik Olmensteyn", false, false },
        { "Mirelda Kast", "Mirelda Brunvik", false, false },
        { "Tervald Lunde", "Tervald Lomarque", false, false },
        { "Ondrela Ovastrin", "Andrik Ovelstra", false, false },
        { "Søltra Grævdal", "Sulvane Grindelko", false, false },
        { "Zorvan de la Trovene", "Belmira de la Tostrevo", false, false },
        // Known errors: a hit for somebody else.
        { "Zorvan Quillmar", "Quillmar", false, true },
        { "Pelvira Sundrake", "Pelvira Standrel", false, true },
        { "Anselka Delatrovene", "Anselka de la Quintrova", false, true },
        { "Belmira Tostrevo", "Belmira Trastova", false, true },
        { "Belmira Tostrevo", "Belmiro Tostrevo", false, true },
        { "Zorvan Quillmar", "Zorvane Quillmor", false, true },
        { "Hadrik Lunde", "Hadrika Lundel", false, true },
        { "Mirelda Kast", "Mirelda Kastor", false, true },
    };

    [Theory]
    [InlineData("martha", "marhta", 0.9611)]
    [InlineData("dwayne", "duane", 0.8400)]
    [InlineData("dixon", "dicksonx", 0.8133)]
    [InlineData("zorvan", "zorvan", 1)]
    [InlineData("a", "a", 1)]
    [InlineData("a", "b", 0)]
    [InlineData("a", "ab", 0.8500)]
    [InlineData("", "", 0)]
    [InlineData("", "zorvan", 0)]
    // Jaro without the prefix: it is not above 0.7.
    [InlineData("abcd", "axyz", 0.5000)]
    // Three letters out of order: half of three is not rounded down.
    [InlineData("abcxyz", "bcaxyz", 0.9167)]
    public void JaroWinkler_ReferencePairs_HaveTheirValueInBothDirections(string one, string other, double expected)
    {
        Assert.Equal(expected, JaroWinkler.Similarity(one, other), 4);
        Assert.Equal(JaroWinkler.Similarity(one, other), JaroWinkler.Similarity(other, one));
    }

    [Theory]
    [InlineData("Zorvan Quillmar", "Zorvan Quillmar Bestrane", 0.7194, 1.0000)]
    [InlineData("Zorvan Quillmar", "Zorvan Aldrec Quillmar Bestrane", 0.5165, 1.0000)]
    [InlineData("Belmira Tostrevo", "Velmira Tostrevo", 0.5417, 0.9556)]
    [InlineData("Anselka Delatrovene", "Anselka de la Trovene", 0.9810, 0)]
    [InlineData("Zorvan Quillmar", "Zorvan Tostrevo", 0.5847, 0)]
    [InlineData("Zorvan Quillmar", "Belmira Quillmar", 0.5727, 0)]
    public void Compare_PairsOfAdr0012_HaveBothScores(string one, string other, double sorted, double alignment) =>
        Assert.Equal(new NameScore((decimal)sorted, (decimal)alignment), Compare(one, other));

    [Theory]
    [MemberData(nameof(LabelledPairs))]
    public void Compare_LabelledPair_IsOnTheExpectedSideOfTheThreshold(string one, string other, bool samePerson, bool hit)
    {
        var score = Compare(one, other);
        var label = (samePerson ? "same" : "other") + (samePerson == hit ? string.Empty : ", known error");
        output.WriteLine($"PAIR | {one} | {other} | {label} | {score.SortedText:F4} | {score.TokenAlignment:F4} | {score.Value:F4} |");

        Assert.Equal(hit, score.Value >= Threshold);
        Assert.Equal(score, Compare(other, one));
    }

    [Fact]
    public void LabelledPairs_All_AreAtLeastFortyAndHalfAreTheSamePerson()
    {
        var same = LabelledPairs.Count(row => row.Data.Item3);

        Assert.True(LabelledPairs.Count >= 40);
        Assert.Equal(LabelledPairs.Count, same * 2);
    }

    [Theory]
    // The second token is equal, so only the first pair decides.
    [InlineData("bedcabeabaa", "bededbcbacc", 0.7998, false)]
    [InlineData("ded", "ddd", 0.8000, true)]
    [InlineData("cceeeeecdcedb", "cdcbeebbeececa", 0.8001, true)]
    public void Compare_TokenPairAroundTheMinimum_CountsFromTheMinimumOn(string one, string other, double score, bool counts)
    {
        Assert.Equal(score, JaroWinkler.Similarity(one, other), 4);
        Assert.Equal(counts, Compare($"{one} zorvan", $"{other} zorvan").TokenAlignment > 0);
    }

    [Theory]
    [InlineData("Zórvan", "zorvan")]
    [InlineData("Zo\u0301rvan", "zorvan")]
    [InlineData("Straße STRAẞE", "strasse strasse")]
    [InlineData("Græv GRÆV", "graev graev")]
    [InlineData("Œlvan", "oelvan")]
    [InlineData("Søltra", "soltra")]
    [InlineData("Đorvan", "dorvan")]
    [InlineData("Ðorvan", "dorvan")]
    [InlineData("Łorvan", "lorvan")]
    [InlineData("Þorvan", "thorvan")]
    [InlineData("Zorvın", "zorvin")]
    [InlineData("ZORVİN", "zorvin")]
    [InlineData("ZORVIN", "zorvin")]
    [InlineData("O'Vastrin O\u2019Vastrin O\u02BCVastrin", "ovastrin ovastrin ovastrin")]
    [InlineData("Kast-Brunvik J.Zorvan", "brunvik j kast zorvan")]
    [InlineData("  Zorvan \t Quillmar ", "quillmar zorvan")]
    [InlineData("Зорван", "зорван")]
    [InlineData("'", "")]
    // Full-width, mathematical and ligature letters, and invisible Hangul fillers.
    [InlineData("\uFF3A\uFF4F\uFF52\uFF56\uFF41\uFF4E \uD835\uDC10\uD835\uDC2E\uFB01l", "qufil zorvan")]
    [InlineData("Zor\u3164van Quill\u115F\uFFA0mar", "quillmar zorvan")]
    // Honorifics: only at the start, and only while two tokens remain.
    [InlineData("Dr. Zorvan Quillmar", "quillmar zorvan")]
    [InlineData("Prof. Dr. Zorvan Quillmar", "quillmar zorvan")]
    [InlineData("Doña Belmira Tostrevo", "belmira tostrevo")]
    [InlineData("Zorvan Quillmar Sr", "quillmar sr zorvan")]
    [InlineData("Don Quillmar", "don quillmar")]
    [InlineData("Dr. Don Quillmar", "don quillmar")]
    [InlineData("Don Zorvan Quillmar", "quillmar zorvan")]
    public void Normalize_EachRule_GivesTheSortedText(string name, string expected)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            foreach (var culture in new[] { string.Empty, "tr-TR", "es-PE" })
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
                Assert.Equal(expected, NormalizedName.From(name).SortedText);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Theory]
    [InlineData("mr")]
    [InlineData("mrs")]
    [InlineData("ms")]
    [InlineData("miss")]
    [InlineData("dr")]
    [InlineData("prof")]
    [InlineData("sir")]
    [InlineData("sr")]
    [InlineData("sra")]
    [InlineData("srta")]
    [InlineData("don")]
    [InlineData("dona")]
    [InlineData("ing")]
    [InlineData("lic")]
    public void Normalize_Honorific_IsRemovedAtTheStart(string honorific) =>
        Assert.Equal("quillmar zorvan", NormalizedName.From($"{honorific}. Zorvan Quillmar").SortedText);

    [Fact]
    public void NameTypes_ToString_ShowsNoName() =>
        Assert.DoesNotContain("zorvan", NormalizedName.From("Zorvan Quillmar").ToString(), StringComparison.OrdinalIgnoreCase);

    private static NameScore Compare(string one, string other) =>
        NameMatching.Compare(NormalizedName.From(one), NormalizedName.From(other));
}
