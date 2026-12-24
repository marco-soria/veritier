using System.Reflection;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.RiskScoring;
using VeriTier.Domain.Screening;

namespace VeriTier.UnitTests.RiskScoring;

public sealed class AssessmentEvidenceTests
{
    // Computed outside .NET. If either changes, evidence that is already stored stops matching: add a format version.
    private const string GoldenHash = "ed709d79e2b2a73e1f83f8ebafd6f016ff00abdd6eba30f6d047ae1092dec9ea";

    private const string GoldenText = """
        veritier-evidence-v1
        36:00000000-0000-4000-8000-0000000000c1
        36:00000000-0000-4000-8000-0000000000f1
        36:00000000-0000-4000-8000-0000000000b1
        1:7
        1:1
        6:0.8800
        27:2026-12-23T10:00:00.000000Z
        1:2
        8:STRONG-1
        1:1
        6:1.0000
        6:1.0000
        4:true
        5:false
        6:WEAK-1
        1:0
        6:1.0000
        6:1.0000
        5:false
        5:false
        36:00000000-0000-4000-8000-0000000000d1
        36:00000000-0000-4000-8000-0000000000f1
        36:00000000-0000-4000-8000-0000000000c1
        1:1
        2:65
        8:Enhanced
        27:2026-12-23T10:00:00.000000Z
        33:HighRiskCountry,StrongHit,WeakHit
        1:8
        1:0
        10:Occupation
        7:Retired
        0:
        1:0
        1:1
        21:ExpectedMonthlyVolume
        9:Under1000
        0:
        1:0
        1:2
        13:SourceOfFunds
        7:Pension
        0:
        1:0
        1:3
        26:VolumeDoesNotFitOccupation
        2:No
        0:
        1:0
        1:4
        11:CountryRisk
        4:High
        22:DocumentIssuingCountry
        2:30
        1:5
        23:LivesOutsideNationality
        2:No
        0:
        1:0
        1:6
        18:PoliticallyExposed
        2:No
        0:
        1:0
        1:7
        9:Screening
        9:StrongHit
        0:
        2:35

        """;

    private readonly ScreeningRun _run;
    private readonly RiskAssessment _assessment;

    public AssessmentEvidenceTests()
    {
        var file = SyntheticCustomer.File(issuingCountry: "XY");
        _run = SyntheticCustomer.Run(file, strong: 1, weak: 1);
        _assessment = RiskAssessment.Assess(
            new Guid("00000000-0000-4000-8000-0000000000d1"), file, _run, SyntheticCustomer.Now);
    }

    public static TheoryData<string, string> Fields =>
        [.. new[] { typeof(ScreeningRun), typeof(ScreeningRunHit), typeof(RiskAssessment), typeof(RiskContribution) }
            .SelectMany(type => type.GetProperties().Where(property => property.SetMethod is not null)
                .Select(property => (type.Name, property.Name)))];

    [Fact]
    public void Evidence_Known_MatchesTheGoldenVector()
    {
        // The evidence that is stored has the rule version of its run, so the vector keeps the one that it was made with.
        typeof(ScreeningRun).GetProperty(nameof(ScreeningRun.RuleVersion))!.SetValue(_run, 1);

        Assert.Equal(GoldenText.ReplaceLineEndings("\n"), AssessmentEvidence.ToCanonicalForm(_run, _assessment));
        Assert.Equal(GoldenHash, Convert.ToHexStringLower(AssessmentEvidence.ComputeHash(_run, _assessment)));
    }

    [Theory]
    [MemberData(nameof(Fields))]
    public void ComputeHash_AnyStoredFieldChanged_IsAnother(string type, string field)
    {
        var before = AssessmentEvidence.ComputeHash(_run, _assessment);
        object target = type switch
        {
            nameof(ScreeningRun) => _run,
            nameof(ScreeningRunHit) => _run.Hits.First(),
            nameof(RiskAssessment) => _assessment,
            _ => _assessment.Contributions.First(),
        };
        var property = target.GetType().GetProperty(field)!;

        property.SetValue(target, Another(property.GetValue(target)!));

        Assert.NotEqual(before, AssessmentEvidence.ComputeHash(_run, _assessment));
    }

    [Theory]
    [InlineData("_hits")]
    [InlineData("_contributions")]
    public void ComputeHash_RowRemoved_IsAnother(string list)
    {
        var before = AssessmentEvidence.ComputeHash(_run, _assessment);
        object target = list == "_hits" ? _run : _assessment;

        var rows = (System.Collections.IList)target.GetType()
            .GetField(list, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(target)!;
        rows.RemoveAt(rows.Count - 1);

        Assert.NotEqual(before, AssessmentEvidence.ComputeHash(_run, _assessment));
    }

    [Fact]
    public void ToCanonicalForm_FileWithNames_HasNoPersonalValue()
    {
        var text = AssessmentEvidence.ToCanonicalForm(_run, _assessment);

        foreach (var personal in new[] { "Zorvan", "Quillmar", "Hadrik", "1990", "3456", "XY", "PE" })
        {
            Assert.DoesNotContain(personal, text, StringComparison.Ordinal);
        }
    }

    private static object Another(object value) => value switch
    {
        Guid => new Guid("00000000-0000-4000-8000-0000000000ff"),
        int number => number + 1,
        decimal number => number - 0.0001m,
        bool flag => !flag,
        string => "Other",
        DateTimeOffset time => time.AddMicroseconds(1),
        DueDiligenceTier => DueDiligenceTier.Simplified,
        RiskFactor => RiskFactor.Screening,
        IReadOnlyList<TierRule> => new[] { TierRule.WeakHit },
        IReadOnlyList<CountryField> => new[] { CountryField.Nationality },
        _ => throw new InvalidOperationException($"No other value for {value.GetType()}."),
    };
}
