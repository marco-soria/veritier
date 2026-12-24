using System.Reflection;
using VeriTier.Domain;
using VeriTier.Domain.Decisions;

namespace VeriTier.UnitTests.Decisions;

public sealed class DecisionEvidenceTests
{
    // Computed outside .NET. If either changes, evidence that is already stored stops matching: add a format version.
    private const string GoldenHash = "d4d2d42581bff0be8cc47b49dd4c86ba3d8c6ec6da2aa248fec80eef3d1c2a47";

    private const string GoldenText = """
        veritier-decision-evidence-v1
        36:00000000-0000-4000-8000-0000000000d5
        36:00000000-0000-4000-8000-0000000000f1
        36:00000000-0000-4000-8000-0000000000d1
        7:Approve
        -
        4:true
        36:00000000-0000-4000-8000-0000000000a7
        27:2026-12-23T10:00:00.000000Z
        10:2028-12-23

        """;

    private readonly CustomerFileDecision _decision = Known();

    public static TheoryData<string> Fields => [.. typeof(CustomerFileDecision).GetProperties().Select(property => property.Name)];

    [Fact]
    public void Evidence_Known_MatchesTheGoldenVector()
    {
        Assert.Equal(GoldenText.ReplaceLineEndings("\n"), DecisionEvidence.ToCanonicalForm(_decision));
        Assert.Equal(GoldenHash, Convert.ToHexStringLower(DecisionEvidence.ComputeHash(_decision)));
    }

    [Theory]
    [MemberData(nameof(Fields))]
    public void ComputeHash_AnyFieldChanged_IsAnother(string field)
    {
        var before = DecisionEvidence.ComputeHash(_decision);

        Set(_decision, field, typeof(CustomerFileDecision).GetProperty(field)!.GetValue(_decision) switch
        {
            Guid => new Guid("00000000-0000-4000-8000-0000000000ff"),
            DecisionKind => DecisionKind.Reject,
            null => DecisionReason.RiskTooHigh,
            bool value => !value,
            DateTimeOffset time => time.AddMicroseconds(1),
            DateOnly date => date.AddDays(1),
            var value => throw new InvalidOperationException($"No other value for {value.GetType()}."),
        });

        Assert.NotEqual(before, DecisionEvidence.ComputeHash(_decision));
    }

    /// <summary>A real decision, with ids that do not change.</summary>
    private static CustomerFileDecision Known()
    {
        var decision = new DecisionScene().Submit(weak: 1, starter: DecisionScene.Starter)
            .Finish(Domain.Cases.HitFinding.Unclear).Decide(DecisionKind.Approve, statement: true).Value;
        Set(decision, nameof(CustomerFileDecision.Id), new Guid("00000000-0000-4000-8000-0000000000d5"));
        Set(decision, nameof(CustomerFileDecision.RiskAssessmentId), new Guid("00000000-0000-4000-8000-0000000000d1"));
        return decision;
    }

    private static void Set(CustomerFileDecision decision, string field, object value) =>
        typeof(CustomerFileDecision).GetProperty(field, BindingFlags.Public | BindingFlags.Instance)!.SetValue(decision, value);
}
