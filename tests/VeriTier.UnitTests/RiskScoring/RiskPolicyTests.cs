using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.RiskScoring;

namespace VeriTier.UnitTests.RiskScoring;

public sealed class RiskPolicyTests
{
    private const string PolicyV1 = """
        Occupation: Salaried 0, Retired 0, PublicSector 5, Student 5, NotEmployed 10, SelfEmployed 10, BusinessOwner 15, CashIntensiveTrade 25
        ExpectedMonthlyVolume: Under1000 0, From1000To4999 5, From5000To19999 15, From20000 30
        SourceOfFunds: Salary 0, Pension 0, Savings 5, BusinessIncome 10, Investments 10, FamilySupport 10, Inheritance 15, PropertySale 15
        VolumeDoesNotFitOccupation: No 0, Yes 15
        CountryRisk: Standard 0, Increased 15, High 30
        LivesOutsideNationality: No 0, Yes 5
        PoliticallyExposed: No 0, Yes 30
        Screening: NoHit 0, OnlyWeakHits 15, StrongHit 35
        Tiers: Simplified from 0 every 36, Standard from 30 every 24, Enhanced from 60 every 12
        Rules: DeclaredPep Enhanced, HighRiskCountry Enhanced, StrongHit Enhanced, WeakHit Standard
        Countries: XV Increased, XY High
        """;

    /// <summary>If this fails, the policy changed: raise its version, because stored assessments name the one they used.</summary>
    [Fact]
    public void Policy_Version1_IsAsReleased()
    {
        var lines = RiskPolicy.Factors
            .Select(factor => $"{factor.Factor}: {string.Join(", ", factor.Values.Select(item => $"{item.Value} {item.Points}"))}")
            .Append($"Tiers: {string.Join(", ", RiskPolicy.Tiers.Select(tier => $"{tier.Tier} from {tier.FromPoints} every {tier.ReviewEveryMonths}"))}")
            .Append($"Rules: {string.Join(", ", RiskPolicy.Rules.Select(rule => $"{rule.Rule} {rule.LowestTier}"))}")
            .Append($"Countries: {string.Join(", ", RiskPolicy.Countries.Select(country => $"{country.Code} {country.Risk}"))}");

        Assert.Equal(1, RiskPolicy.Version);
        Assert.Equal(PolicyV1.ReplaceLineEndings("\n"), string.Join('\n', lines));
    }

    [Fact]
    public void Factors_EveryValueOfEveryList_HasItsPoints()
    {
        var lists = new Dictionary<RiskFactor, string[]>
        {
            [RiskFactor.Occupation] = Enum.GetNames<Occupation>(),
            [RiskFactor.ExpectedMonthlyVolume] = Enum.GetNames<MonthlyVolume>(),
            [RiskFactor.SourceOfFunds] = Enum.GetNames<SourceOfFunds>(),
            [RiskFactor.VolumeDoesNotFitOccupation] = Enum.GetNames<YesOrNo>(),
            [RiskFactor.CountryRisk] = Enum.GetNames<CountryRisk>(),
            [RiskFactor.LivesOutsideNationality] = Enum.GetNames<YesOrNo>(),
            [RiskFactor.PoliticallyExposed] = Enum.GetNames<YesOrNo>(),
            [RiskFactor.Screening] = Enum.GetNames<ScreeningOutcome>(),
        };

        Assert.Equal(Enum.GetValues<RiskFactor>(), RiskPolicy.Factors.Select(factor => factor.Factor));
        Assert.All(RiskPolicy.Factors, factor => Assert.Equal(
            lists[factor.Factor].Order(StringComparer.Ordinal),
            factor.Values.Select(item => item.Value).Order(StringComparer.Ordinal)));
        Assert.Equal(Enum.GetValues<TierRule>(), RiskPolicy.Rules.Select(rule => rule.Rule));
        Assert.Equal(Enum.GetValues<DueDiligenceTier>(), RiskPolicy.Tiers.Select(tier => tier.Tier));
    }

    // Every weight is a multiple of 5, so no file has 29 or 59 points. The bands are tested without one.
    [Theory]
    [InlineData(0, DueDiligenceTier.Simplified)]
    [InlineData(29, DueDiligenceTier.Simplified)]
    [InlineData(30, DueDiligenceTier.Standard)]
    [InlineData(59, DueDiligenceTier.Standard)]
    [InlineData(60, DueDiligenceTier.Enhanced)]
    [InlineData(1000, DueDiligenceTier.Enhanced)]
    public void TierFor_PointsAroundEachBand_StartAtTheBand(int points, DueDiligenceTier tier) =>
        Assert.Equal(tier, RiskPolicy.TierFor(points));

    [Fact]
    public void TierFor_AnyRulesAtAnyPoints_NeverLowerTheTier()
    {
        var rules = Enum.GetValues<TierRule>();
        foreach (var points in new[] { 0, 29, 30, 59, 60 })
        {
            // Every subset of the rules.
            for (var set = 0; set < 1 << rules.Length; set++)
            {
                var applied = rules.Where((_, index) => (set & (1 << index)) != 0).ToArray();

                var tier = RiskPolicy.TierFor(points, applied);

                Assert.True(tier >= RiskPolicy.TierFor(points));
                Assert.All(applied, rule => Assert.True(tier >= RiskPolicy.Rules.Single(item => item.Rule == rule).LowestTier));
            }
        }
    }

    [Fact]
    public void RiskOf_EveryRealCountry_IsStandard()
    {
        var ranked = Country.Codes.Where(code => RiskPolicy.RiskOf(Country.FromStored(code)) != CountryRisk.Standard);

        Assert.Equal(["XV", "XY"], ranked.Order(StringComparer.Ordinal));
    }
}
