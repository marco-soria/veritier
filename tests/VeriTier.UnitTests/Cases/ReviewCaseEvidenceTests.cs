using System.Reflection;
using VeriTier.Domain;
using VeriTier.Domain.Cases;
using VeriTier.Domain.RiskScoring;
using VeriTier.Domain.Screening;

namespace VeriTier.UnitTests.Cases;

public sealed class ReviewCaseEvidenceTests
{
    // Computed outside .NET. If either changes, evidence that is already stored stops matching: add a format version.
    private const string GoldenHash = "ea428375066af753bae8bf19653e426f5829b71fdb86aa4f4a8574cd1b7c9251";

    private const string GoldenText = """
        veritier-case-evidence-v1
        36:00000000-0000-4000-8000-0000000000e2
        36:00000000-0000-4000-8000-0000000000f1
        36:00000000-0000-4000-8000-0000000000d1
        9:Escalated
        36:00000000-0000-4000-8000-0000000000a1
        27:2026-12-23T11:00:00.000000Z
        36:00000000-0000-4000-8000-0000000000a2
        27:2026-12-23T12:00:00.000000Z
        1:2
        8:STRONG-1
        14:ConfirmedMatch
        -
        6:WEAK-1
        13:FalsePositive
        13:DifferentName

        """;

    private readonly ReviewCase _case;

    public ReviewCaseEvidenceTests()
    {
        var file = SyntheticCustomer.File();
        // The name of the weak one has one more part, so a different name can be the reason.
        var list = ScreeningListVersion.Publish(
            Guid.NewGuid(), 7, "test", new DateOnly(2026, 12, 1),
            [
                .. SyntheticCustomer.List(strong: 1).Entries,
                ScreeningEntry.Create("WEAK-1", "Pep", "Zorvan Quillmar Besomiro", [], null, []),
            ],
            SyntheticCustomer.Now);
        var run = ScreeningRun.Screen(Guid.NewGuid(), file, list, SyntheticCustomer.Now);
        var assessment = RiskAssessment.Assess(
            new Guid("00000000-0000-4000-8000-0000000000d1"), file, run, SyntheticCustomer.Now);
        var reviewer = new Actor(new Guid("00000000-0000-4000-8000-0000000000a2"), [Role.Reviewer]);
        _case = ReviewCase.Open(new Guid("00000000-0000-4000-8000-0000000000e2"), run, assessment, SyntheticCustomer.Now);
        Assert.Null(_case.Start(1, SyntheticCustomer.Analyst, SyntheticCustomer.Now.AddHours(1)));
        // Not in the order of the canonical form.
        ReviewCaseFinding[] findings =
        [
            new() { Reference = "WEAK-1", Finding = HitFinding.FalsePositive, Reason = FalsePositiveReason.DifferentName },
            new() { Reference = "STRONG-1", Finding = HitFinding.ConfirmedMatch, Reason = null },
        ];
        Assert.Null(_case.Finish(
            2, findings, run, assessment, list, reviewer, SyntheticCustomer.Now.AddHours(2)));
    }

    /// <summary>The status and the version move on after the end of the work, and the trail has the time of the opening.</summary>
    public static TheoryData<string, string> Fields =>
        [.. new[] { typeof(ReviewCase), typeof(ReviewCaseFinding) }
            .SelectMany(type => type.GetProperties().Where(property => property.SetMethod is not null)
                .Select(property => (type.Name, property.Name)))
            .Where(item => item.Item2 is not (nameof(ReviewCase.Status) or nameof(ReviewCase.Version) or nameof(ReviewCase.OpenedAt)))];

    [Fact]
    public void Evidence_Known_MatchesTheGoldenVector()
    {
        Assert.Equal(GoldenText.ReplaceLineEndings("\n"), ReviewCaseEvidence.ToCanonicalForm(_case));
        Assert.Equal(GoldenHash, Convert.ToHexStringLower(ReviewCaseEvidence.ComputeHash(_case)));
    }

    [Theory]
    [MemberData(nameof(Fields))]
    public void ComputeHash_AnyFieldChanged_IsAnother(string type, string field)
    {
        var before = ReviewCaseEvidence.ComputeHash(_case);
        object target = type == nameof(ReviewCase) ? _case : _case.Findings.First();
        var property = target.GetType().GetProperty(field)!;

        property.SetValue(target, Another(property.GetValue(target)!));

        Assert.NotEqual(before, ReviewCaseEvidence.ComputeHash(_case));
    }

    [Fact]
    public void ComputeHash_FindingRemoved_IsAnother()
    {
        var before = ReviewCaseEvidence.ComputeHash(_case);

        ((List<ReviewCaseFinding>)typeof(ReviewCase).GetField("_findings", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(_case)!).RemoveAt(0);

        Assert.NotEqual(before, ReviewCaseEvidence.ComputeHash(_case));
    }

    [Fact]
    public void ComputeHash_StatusMovesOn_IsTheSame()
    {
        var before = ReviewCaseEvidence.ComputeHash(_case);

        typeof(ReviewCase).GetProperty(nameof(ReviewCase.Status))!.SetValue(_case, ReviewCaseStatus.Approved);

        Assert.Equal(before, ReviewCaseEvidence.ComputeHash(_case));
    }

    private static object Another(object value) => value switch
    {
        Guid => new Guid("00000000-0000-4000-8000-0000000000ff"),
        string => "OTHER-1",
        DateTimeOffset time => time.AddMicroseconds(1),
        ReviewOutcome => ReviewOutcome.Dismissed,
        HitFinding => HitFinding.Unclear,
        FalsePositiveReason => FalsePositiveReason.DifferentNationality,
        _ => throw new InvalidOperationException($"No other value for {value.GetType()}."),
    };
}
