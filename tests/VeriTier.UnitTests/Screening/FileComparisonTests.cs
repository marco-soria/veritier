using System.Reflection;
using VeriTier.Domain;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Decisions;
using VeriTier.Domain.Screening;
using VeriTier.UnitTests.Decisions;

namespace VeriTier.UnitTests.Screening;

/// <summary>What is new since the approval, and its evidence (ADR-0021). The customer is Zorvan Quillmar, 1990-02-03, PE. Every name is invented.</summary>
public sealed class FileComparisonTests
{
    // Computed outside .NET. If either changes, evidence that is already stored stops matching: add a format version.
    private const string GoldenHash = "315bb516529858045dcf93d5a1ea506452e48b2808d655df3fd446fd2229504b";

    private const string GoldenText = """
        veritier-comparison-evidence-v1
        36:00000000-0000-4000-8000-0000000000e2
        36:00000000-0000-4000-8000-0000000000f1
        36:00000000-0000-4000-8000-0000000000d1
        36:00000000-0000-4000-8000-0000000000b2
        1:8
        1:2
        6:0.8800
        1:1
        36:00000000-0000-4000-8000-0000000000a6
        27:2026-12-23T10:00:00.000000Z
        1:2
        5:NEW-1
        1:1
        6:1.0000
        6:1.0000
        4:true
        5:false
        8:NewEntry
        6:WEAK-1
        1:0
        6:1.0000
        6:1.0000
        5:false
        5:false
        5:Known

        """;

    private static readonly ScreeningEntry _entry = Entry();

    public static TheoryData<string, string> Fields =>
        [.. new[] { typeof(FileComparison), typeof(ComparedHit) }
            .SelectMany(type => type.GetProperties().Where(property => property.SetMethod is not null)
                .Select(property => (type.Name, property.Name)))];

    [Theory]
    [InlineData("the same", true, HitNovelty.Known)]
    [InlineData("the same", false, HitNovelty.UnchangedEntry)]
    [InlineData("other names in another order", true, HitNovelty.Known)]
    [InlineData("nationalities in another order", true, HitNovelty.Known)]
    [InlineData("not there", false, HitNovelty.NewEntry)]
    [InlineData("kind", true, HitNovelty.ChangedEntry)]
    [InlineData("kind", false, HitNovelty.ChangedEntry)]
    [InlineData("name", true, HitNovelty.ChangedEntry)]
    [InlineData("name in capitals", true, HitNovelty.ChangedEntry)]
    [InlineData("other name changed", true, HitNovelty.ChangedEntry)]
    [InlineData("other name added", true, HitNovelty.ChangedEntry)]
    [InlineData("other name removed", true, HitNovelty.ChangedEntry)]
    [InlineData("date of birth changed", true, HitNovelty.ChangedEntry)]
    [InlineData("date of birth removed", true, HitNovelty.ChangedEntry)]
    [InlineData("nationality changed", true, HitNovelty.ChangedEntry)]
    [InlineData("nationality added", true, HitNovelty.ChangedEntry)]
    [InlineData("nationality removed", false, HitNovelty.ChangedEntry)]
    public void NoveltyOf_EachChangeAlone_IsNewUnlessAPersonJudgedTheSameEntry(string change, bool wasHit, HitNovelty expected)
    {
        var before = change switch
        {
            "the same" => Entry(),
            "other names in another order" => Entry(otherNames: ["Hadrik Bestrane", "Hadrik Lunde"]),
            "nationalities in another order" => Entry(nationalities: ["CL", "PE"]),
            "not there" => null,
            "kind" => Entry(kind: "Pep"),
            "name" => Entry(name: "Zorvan Quilmar"),
            "name in capitals" => Entry(name: "ZORVAN QUILLMAR"),
            "other name changed" => Entry(otherNames: ["Hadrik Lunde", "Hadrik Bestrano"]),
            "other name added" => Entry(otherNames: ["Hadrik Lunde"]),
            "other name removed" => Entry(otherNames: ["Hadrik Lunde", "Hadrik Bestrane", "Belmira Tostrevo"]),
            "date of birth changed" => Entry(dateOfBirth: "1980-01-02"),
            "date of birth removed" => Entry(dateOfBirth: null),
            "nationality changed" => Entry(nationalities: ["PE", "AR"]),
            "nationality added" => Entry(nationalities: ["PE"]),
            "nationality removed" => Entry(nationalities: ["PE", "CL", "AR"]),
            _ => throw new ArgumentOutOfRangeException(nameof(change)),
        };

        Assert.Equal(expected, FileComparison.NoveltyOf(before, _entry, wasHit));
    }

    /// <summary>The comparison is with the version of the approval, so what happened in between has no part in it.</summary>
    [Fact]
    public void Compare_EntryRemovedAndBackAgain_IsKnown()
    {
        var approved = Approved(weak: 1);
        var entry = approved.Basis.List!.Entries.Single(item => item.Reference == "WEAK-1");

        var without = Compare(approved, List(8, Unrelated()));
        var back = Compare(approved, List(9, Unrelated(), entry));

        Assert.Equal((0, 0), (without.Hits.Count, without.NewHits));
        Assert.Equal((HitNovelty.Known, 0), (Assert.Single(back.Hits).Novelty, back.NewHits));
    }

    [Fact]
    public void Compare_ApprovedFile_CountsOnlyTheNewHitsAndChangesNothing()
    {
        var approved = Approved(weak: 1);
        var file = approved.File;
        var before = (file.Status, file.Version, file.Tier, file.Points, file.NextReviewOn, file.UpdatedAt, file.Preparers.Count);

        var comparison = Compare(approved, NewList(approved));

        Assert.Equal(["NEW-1:NewEntry", "WEAK-1:Known"], comparison.Hits.Select(hit => $"{hit.Reference}:{hit.Novelty}"));
        Assert.Equal((1, 8, NameMatching.RuleVersion), (comparison.NewHits, comparison.ListNumber, comparison.RuleVersion));
        Assert.Equal(before, (file.Status, file.Version, file.Tier, file.Points, file.NextReviewOn, file.UpdatedAt, file.Preparers.Count));
    }

    [Fact]
    public void Compare_NotApprovedOrNotNewer_Throws()
    {
        var approved = Approved();
        Assert.Throws<InvalidOperationException>(() => Compare(approved, List(7, Unrelated())));

        var submitted = new DecisionScene().Submit();
        Assert.Throws<InvalidOperationException>(() => Compare(submitted, List(8, Unrelated())));
    }

    [Fact]
    public void Evidence_Known_MatchesTheGoldenVector()
    {
        var comparison = Known();

        Assert.Equal(GoldenText.ReplaceLineEndings("\n"), ComparisonEvidence.ToCanonicalForm(comparison));
        Assert.Equal(GoldenHash, Convert.ToHexStringLower(ComparisonEvidence.ComputeHash(comparison)));
    }

    [Theory]
    [MemberData(nameof(Fields))]
    public void ComputeHash_AnyFieldChanged_IsAnother(string type, string field)
    {
        var comparison = Known();
        var before = ComparisonEvidence.ComputeHash(comparison);
        object target = type == nameof(FileComparison) ? comparison : comparison.Hits.First();
        var property = target.GetType().GetProperty(field)!;

        property.SetValue(target, property.GetValue(target) switch
        {
            Guid => new Guid("00000000-0000-4000-8000-0000000000ff"),
            int number => number + 1,
            decimal number => number - 0.0001m,
            bool flag => !flag,
            string => "OTHER",
            HitNovelty => HitNovelty.ChangedEntry,
            DateTimeOffset time => time.AddMicroseconds(1),
            var value => throw new InvalidOperationException($"No other value for {value?.GetType()}."),
        });

        Assert.NotEqual(before, ComparisonEvidence.ComputeHash(comparison));
    }

    [Fact]
    public void ComputeHash_HitRemoved_IsAnother()
    {
        var comparison = Known();
        var before = ComparisonEvidence.ComputeHash(comparison);

        ((List<ComparedHit>)typeof(FileComparison).GetField("_hits", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(comparison)!).RemoveAt(0);

        Assert.NotEqual(before, ComparisonEvidence.ComputeHash(comparison));
    }

    private static DecisionScene Approved(int weak = 0)
    {
        var scene = new DecisionScene().Submit(weak: weak, starter: DecisionScene.Starter);
        if (weak > 0)
        {
            scene.Finish(Domain.Cases.HitFinding.FalsePositive);
        }

        Assert.Null(scene.Decide(DecisionKind.Approve).Failure);
        return scene;
    }

    private static FileComparison Known()
    {
        var approved = Approved(weak: 1);
        typeof(Domain.RiskScoring.RiskAssessment).GetProperty("Id")!.SetValue(approved.Basis.Assessment, new Guid("00000000-0000-4000-8000-0000000000d1"));
        return Compare(approved, NewList(approved));
    }

    /// <summary>The entry of the approval, and a new one with the name of the customer as another name and the same date of birth.</summary>
    private static ScreeningListVersion NewList(DecisionScene approved) => List(
        8, Unrelated(), approved.Basis.List!.Entries.Single(entry => entry.Reference == "WEAK-1"),
        ScreeningEntry.Create("NEW-1", "Sanctions", "Hadrik Lunde", ["Zorvan Quillmar"], "1990-02-03", []));

    private static FileComparison Compare(DecisionScene scene, ScreeningListVersion list) => FileComparison.Compare(
        new Guid("00000000-0000-4000-8000-0000000000e2"), scene.File, (scene.Basis.Run!, scene.Basis.Assessment!, scene.Basis.List!), list,
        DecisionScene.Analyst, DecisionScene.Now);

    private static ScreeningListVersion List(int number, params ScreeningEntry[] entries) => ScreeningListVersion.Publish(
        new Guid("00000000-0000-4000-8000-0000000000b2"), number, "next", new DateOnly(2026, 12, 24), entries, DecisionScene.Now);

    private static ScreeningEntry Unrelated() => ScreeningEntry.Create("NONE-1", "Pep", "Belmira Tostrevo", [], null, []);

    private static ScreeningEntry Entry(
        string kind = "Sanctions", string name = "Zorvan Quillmar", string[]? otherNames = null, string? dateOfBirth = "1980-01-01",
        string[]? nationalities = null) => ScreeningEntry.Create(
            "A-1", kind, name, otherNames ?? ["Hadrik Lunde", "Hadrik Bestrane"], dateOfBirth, nationalities ?? ["PE", "CL"]);
}
