using VeriTier.Domain.CustomerFiles;

namespace VeriTier.Domain.RiskScoring;

// Stored and sent by name: renaming a member needs a data migration.

/// <summary>From the lowest to the highest: a rule compares them.</summary>
public enum DueDiligenceTier
{
    Simplified,
    Standard,
    Enhanced,
}

/// <summary>In the order in which a result explains them.</summary>
public enum RiskFactor
{
    Occupation,
    ExpectedMonthlyVolume,
    SourceOfFunds,
    VolumeDoesNotFitOccupation,
    CountryRisk,
    LivesOutsideNationality,
    PoliticallyExposed,
    Screening,
}

/// <summary>From the lowest to the highest.</summary>
public enum CountryRisk
{
    Standard,
    Increased,
    High,
}

public enum ScreeningOutcome
{
    NoHit,
    OnlyWeakHits,
    StrongHit,
}

/// <summary>The value of a factor that is a question.</summary>
public enum YesOrNo
{
    No,
    Yes,
}

/// <summary>What sets a lowest tier, whatever the points.</summary>
public enum TierRule
{
    DeclaredPep,
    HighRiskCountry,
    StrongHit,
    WeakHit,
}

/// <summary>
/// The weights and rules that turn a customer file and its screening into points and a tier (ADR-0013). They are demo
/// values, not legal advice. A change of any of them raises <see cref="Version"/>.
/// </summary>
public static class RiskPolicy
{
    public const int Version = 1;

    /// <summary>Every factor with the points of each of its values, in the order of <see cref="RiskFactor"/>.</summary>
    public static IReadOnlyList<PolicyFactor> Factors { get; } =
    [
        Factor(
            RiskFactor.Occupation,
            (Occupation.Salaried, 0),
            (Occupation.Retired, 0),
            (Occupation.PublicSector, 5),
            (Occupation.Student, 5),
            (Occupation.NotEmployed, 10),
            (Occupation.SelfEmployed, 10),
            (Occupation.BusinessOwner, 15),
            (Occupation.CashIntensiveTrade, 25)),
        Factor(
            RiskFactor.ExpectedMonthlyVolume,
            (MonthlyVolume.Under1000, 0),
            (MonthlyVolume.From1000To4999, 5),
            (MonthlyVolume.From5000To19999, 15),
            (MonthlyVolume.From20000, 30)),
        Factor(
            RiskFactor.SourceOfFunds,
            (SourceOfFunds.Salary, 0),
            (SourceOfFunds.Pension, 0),
            (SourceOfFunds.Savings, 5),
            (SourceOfFunds.BusinessIncome, 10),
            (SourceOfFunds.Investments, 10),
            (SourceOfFunds.FamilySupport, 10),
            (SourceOfFunds.Inheritance, 15),
            (SourceOfFunds.PropertySale, 15)),
        Factor(RiskFactor.VolumeDoesNotFitOccupation, (YesOrNo.No, 0), (YesOrNo.Yes, 15)),
        Factor(RiskFactor.CountryRisk, (CountryRisk.Standard, 0), (CountryRisk.Increased, 15), (CountryRisk.High, 30)),
        Factor(RiskFactor.LivesOutsideNationality, (YesOrNo.No, 0), (YesOrNo.Yes, 5)),
        Factor(RiskFactor.PoliticallyExposed, (YesOrNo.No, 0), (YesOrNo.Yes, 30)),
        Factor(
            RiskFactor.Screening,
            (ScreeningOutcome.NoHit, 0),
            (ScreeningOutcome.OnlyWeakHits, 15),
            (ScreeningOutcome.StrongHit, 35)),
    ];

    /// <summary>From the lowest to the highest. A tier starts at its points and ends where the next one starts.</summary>
    public static IReadOnlyList<PolicyTier> Tiers { get; } =
    [
        new(DueDiligenceTier.Simplified, 0, 36),
        new(DueDiligenceTier.Standard, 30, 24),
        new(DueDiligenceTier.Enhanced, 60, 12),
    ];

    public static IReadOnlyList<PolicyRule> Rules { get; } =
    [
        new(TierRule.DeclaredPep, DueDiligenceTier.Enhanced),
        new(TierRule.HighRiskCountry, DueDiligenceTier.Enhanced),
        new(TierRule.StrongHit, DueDiligenceTier.Enhanced),
        new(TierRule.WeakHit, DueDiligenceTier.Standard),
    ];

    /// <summary>Only the two invented countries. Every real one is standard: ranking them is out of scope.</summary>
    public static IReadOnlyList<PolicyCountry> Countries { get; } =
        [new("XV", CountryRisk.Increased), new("XY", CountryRisk.High)];

    public static CountryRisk RiskOf(Country country)
    {
        ArgumentNullException.ThrowIfNull(country);
        return Countries.FirstOrDefault(ranked => ranked.Code == country.Code)?.Risk ?? CountryRisk.Standard;
    }

    public static bool FitsOccupation(MonthlyVolume volume, Occupation occupation) =>
        occupation is not (Occupation.Student or Occupation.NotEmployed) || volume < MonthlyVolume.From5000To19999;

    public static int PointsFor(RiskFactor factor, string value) =>
        Factors.Single(item => item.Factor == factor).Values.Single(item => item.Value == value).Points;

    public static DueDiligenceTier TierFor(int points) => Tiers.Last(tier => points >= tier.FromPoints).Tier;

    /// <summary>A rule raises the tier of the points and never lowers it.</summary>
    public static DueDiligenceTier TierFor(int points, IEnumerable<TierRule> rules) =>
        rules.Select(rule => Rules.Single(item => item.Rule == rule).LowestTier).Append(TierFor(points)).Max();

    private static PolicyFactor Factor<T>(RiskFactor factor, params (T Value, int Points)[] values)
        where T : struct, Enum => new(factor, [.. values.Select(item => new PolicyValue(item.Value.ToString(), item.Points))]);
}

public sealed record PolicyFactor(RiskFactor Factor, IReadOnlyList<PolicyValue> Values);

public sealed record PolicyValue(string Value, int Points);

public sealed record PolicyTier(DueDiligenceTier Tier, int FromPoints, int ReviewEveryMonths);

public sealed record PolicyRule(TierRule Rule, DueDiligenceTier LowestTier);

public sealed record PolicyCountry(string Code, CountryRisk Risk);
